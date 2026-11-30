"""
Compara dos corridas de la prueba de estrés por escalón (loadtest/stress_shape.py).

Lee el stress_stats_history.csv de cada corrida (Locust --csv-full-history), parte la
corrida en escalones de STEP_SECONDS a partir del primer registro y, por escalón, calcula
peticiones totales, fallas, peticiones exitosas por segundo y la mediana del p95.
Además consulta en Prometheus qué porcentaje de los scrapes del job tournaments-api
salieron "up" en cada escalón.

    python loadtest/comparar_corridas.py loadtest/resultados loadtest/resultados/r2 \
        --nombres "Línea base" "R2" --salida loadtest/resultados/r2

Genera en --salida: comparacion_por_escalon.csv, comparacion_por_escalon.md y
comparacion_por_escalon.png.
"""

from __future__ import annotations

import argparse
import csv
import json
import os
import statistics
import urllib.parse
import urllib.request

STEPS = [int(s) for s in os.getenv("STRESS_STEPS", "10,50,100,250,500,1000,2000,3000,4000,5000").split(",")]
STEP_SECONDS = int(os.getenv("STEP_SECONDS", "120"))
PROMETHEUS = os.getenv("PROMETHEUS_URL", "http://localhost:9090")


def leer_escalones(carpeta: str) -> tuple[int, list[dict]]:
    """Regresa (timestamp de inicio, lista de métricas por escalón)."""
    filas = []
    with open(os.path.join(carpeta, "stress_stats_history.csv"), newline="", encoding="utf-8") as f:
        for r in csv.DictReader(f):
            if r["Name"] == "Aggregated":
                filas.append(r)

    t0 = int(filas[0]["Timestamp"])
    por_escalon: dict[int, list[dict]] = {}
    for r in filas:
        paso = (int(r["Timestamp"]) - t0) // STEP_SECONDS
        if paso < len(STEPS):
            por_escalon.setdefault(paso, []).append(r)

    resultado = []
    peticiones_previas = fallas_previas = 0
    for paso in range(len(STEPS)):
        rs = por_escalon.get(paso, [])
        if not rs:
            continue
        peticiones = int(rs[-1]["Total Request Count"]) - peticiones_previas
        fallas = int(rs[-1]["Total Failure Count"]) - fallas_previas
        peticiones_previas += peticiones
        fallas_previas += fallas
        p95 = [float(r["95%"]) for r in rs if r["95%"] not in ("N/A", "")]
        p50 = [float(r["50%"]) for r in rs if r["50%"] not in ("N/A", "")]
        resultado.append({
            "usuarios": STEPS[paso],
            "peticiones": peticiones,
            "fallas": fallas,
            "pct_fallas": 100 * fallas / peticiones if peticiones else 0.0,
            "exitosas_s": (peticiones - fallas) / STEP_SECONDS,
            "p50_ms": statistics.median(p50) if p50 else None,
            "p95_ms": statistics.median(p95) if p95 else None,
            "inicio": t0 + paso * STEP_SECONDS,
        })
    return t0, resultado


def pct_up(inicio: int) -> float | None:
    """Porcentaje de scrapes 'up' del job tournaments-api en [inicio, inicio + STEP_SECONDS)."""
    params = urllib.parse.urlencode({
        "query": 'up{job="tournaments-api"}',
        "start": inicio, "end": inicio + STEP_SECONDS - 1, "step": "5s",
    })
    try:
        with urllib.request.urlopen(f"{PROMETHEUS}/api/v1/query_range?{params}", timeout=10) as resp:
            data = json.load(resp)["data"]["result"]
    except Exception:
        return None
    valores = [float(v) for serie in data for _, v in serie["values"]]
    return 100 * sum(valores) / len(valores) if valores else None


def fmt(v, dec=1):
    return "—" if v is None else f"{v:,.{dec}f}"


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("antes")
    ap.add_argument("despues")
    ap.add_argument("--nombres", nargs=2, default=["Antes", "Después"])
    ap.add_argument("--salida", required=True)
    args = ap.parse_args()

    corridas = []
    for carpeta in (args.antes, args.despues):
        _, escalones = leer_escalones(carpeta)
        for e in escalones:
            e["pct_up"] = pct_up(e["inicio"])
        corridas.append({e["usuarios"]: e for e in escalones})

    a, b = args.nombres
    campos = ["exitosas_s", "pct_fallas", "p50_ms", "p95_ms", "pct_up", "peticiones", "fallas"]
    os.makedirs(args.salida, exist_ok=True)

    with open(os.path.join(args.salida, "comparacion_por_escalon.csv"), "w", newline="", encoding="utf-8") as f:
        w = csv.writer(f)
        w.writerow(["usuarios"] + [f"{c}_{n}" for c in campos for n in (a, b)])
        for u in STEPS:
            fila = [u]
            for c in campos:
                for corrida in corridas:
                    v = corrida.get(u, {}).get(c)
                    fila.append("" if v is None else round(v, 3) if isinstance(v, float) else v)
            w.writerow(fila)

    lineas = [
        f"| Usuarios | Exitosas/s {a} | Exitosas/s {b} | % fallas {a} | % fallas {b} "
        f"| p95 {a} (ms) | p95 {b} (ms) | % scrapes up {a} | % scrapes up {b} |",
        "|---:|---:|---:|---:|---:|---:|---:|---:|---:|",
    ]
    for u in STEPS:
        x, y = corridas[0].get(u, {}), corridas[1].get(u, {})
        lineas.append(
            f"| {u:,} | {fmt(x.get('exitosas_s'))} | {fmt(y.get('exitosas_s'))} "
            f"| {fmt(x.get('pct_fallas'))} | {fmt(y.get('pct_fallas'))} "
            f"| {fmt(x.get('p95_ms'), 0)} | {fmt(y.get('p95_ms'), 0)} "
            f"| {fmt(x.get('pct_up'), 0)} | {fmt(y.get('pct_up'), 0)} |")
    tabla = "\n".join(lineas)
    with open(os.path.join(args.salida, "comparacion_por_escalon.md"), "w", encoding="utf-8") as f:
        f.write(tabla + "\n")
    print(tabla)

    try:
        import matplotlib
        matplotlib.use("Agg")
        import matplotlib.pyplot as plt
    except ImportError:
        return

    etiquetas = [f"{u:,}" for u in STEPS]
    xs = range(len(STEPS))
    fig, ejes = plt.subplots(1, 3, figsize=(16, 4.8))
    for ax, campo, titulo in zip(
            ejes, ["exitosas_s", "pct_fallas", "p95_ms"],
            ["Peticiones exitosas por segundo", "% de peticiones fallidas", "Latencia p95 (ms)"]):
        for corrida, nombre, color in zip(corridas, args.nombres, ["#9aa0a6", "#1a73e8"]):
            ys = [corrida.get(u, {}).get(campo) for u in STEPS]
            ax.plot(xs, [float("nan") if v is None else v for v in ys], marker="o", label=nombre, color=color)
        ax.set_title(titulo)
        ax.set_xticks(list(xs), etiquetas, rotation=45)
        ax.set_xlabel("Usuarios del escalón")
        ax.grid(alpha=0.3)
        ax.legend()
    fig.tight_layout()
    fig.savefig(os.path.join(args.salida, "comparacion_por_escalon.png"), dpi=110)


if __name__ == "__main__":
    main()
