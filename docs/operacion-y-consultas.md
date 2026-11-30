# Operación diaria y consultas a la base

Cómo levantar lo que ya tienes instalado, manejar un torneo por la API y sacar información
de Postgres: últimos 20 campeones, últimos 20 ganadores de partidos, rankings, historial, etc.

Si es la primera vez, sigue antes [levantar-desde-cero.md](levantar-desde-cero.md).

---

## 0. Dónde corre

Todo corre en WSL `FedoraLinux-44` con **Podman** (`podman compose` usa `podman-compose`).
Docker Desktop ya no se usa. Los archivos se siguen llamando `docker-compose.*.yml`, pero se
levantan con Podman.

- Clon del repo en Fedora: `~/tournament_double_elimination`. Los comandos `podman compose`
  se corren desde ahí.
- Contenedores: `tournament_db` (Postgres, puerto 5432) y `tournament_api` (puerto 8081 → 8080),
  en la red `development`. Los datos de la base viven en el volumen `tournament_pgdata`.
- WSL reenvía los puertos a Windows: http://localhost:8081, :3000, :9090 y :8089 abren desde el
  navegador de Windows.

Los bloques `bash` de esta nota van en una terminal de Fedora:

```bash
wsl -d FedoraLinux-44
cd ~/tournament_double_elimination
```

Desde PowerShell o Git Bash en Windows también se puede, anteponiendo `wsl -d FedoraLinux-44 --`:

```powershell
wsl -d FedoraLinux-44 -- podman ps
```

---

## 1. Levantar, revisar y apagar

```bash
podman compose -f docker-compose.yml up -d
```

```bash
podman compose -f docker-compose.yml ps
```

```bash
curl http://localhost:8081/health
```

Ver logs de la API en vivo (Ctrl+C para salir):

```bash
podman logs -f tournament_api
```

> En `appsettings.json` los logs de `Microsoft.EntityFrameworkCore` y `Microsoft.AspNetCore.Diagnostics`
> están en `Critical` para que cada error se loguee una sola vez (lo hace `GlobalExceptionHandler`).
> Para depurar y ver el SQL que manda EF, súbelos a `Information`, por ejemplo con
> `Logging__LogLevel__Microsoft.EntityFrameworkCore=Information` en el `environment` de `tournament_api`.

Si cambiaste código C#, reconstruye solo la API:

```bash
podman compose -f docker-compose.yml up -d --build tournament_api
```

Apagar sin perder datos:

```bash
podman compose -f docker-compose.yml stop
```

Interfaz: http://localhost:8081 · Métricas Prometheus: http://localhost:8081/metrics

---

## 2. Manejar un torneo por la API (PowerShell)

Este bloque se corre en **PowerShell de Windows**: le pega a `localhost:8081`, que WSL reenvía
a la API en Fedora.

Los enums viajan en `SNAKE_CASE_UPPER`: `DOUBLE_ELIMINATION`, `IN_PROGRESS`, `HOME`, etc.
Los errores regresan `application/problem+json` con el motivo en `detail`:
400 datos inválidos, 404 no existe, 422 regla de negocio, 409 choque de concurrencia.

**Regla de 32 equipos.** Un torneo `DOUBLE_ELIMINATION` es siempre de 32 equipos:

- Al crearlo o cambiar su formato, `numberOfGroups × maxTeamsPerGroup` debe dar 32
  (4×8, 2×16, 1×32, 8×4…). Si no, responde **400**.
- `POST /start` exige exactamente 32 equipos inscritos. Si no, responde **422** con cuántos hay.
- Los otros tipos (`ROUND_ROBIN`, `NFL`) no tienen esta regla.

```powershell
$api = "http://localhost:8081"
$json = @{ ContentType = "application/json" }

# 1. Equipos (32)
$ids = 1..32 | ForEach-Object { (Invoke-RestMethod "$api/teams" -Method Post @json -Body (@{ name = "Equipo PS $_" } | ConvertTo-Json)).id }

# 2. Torneo: 4 grupos de 8 = 32 lugares
$t = Invoke-RestMethod "$api/tournaments" -Method Post @json -Body (@{ name = "Copa PowerShell"; format = @{ maxTeamsPerGroup = 8; numberOfGroups = 4; type = "DOUBLE_ELIMINATION" } } | ConvertTo-Json)

# 3. Cuatro grupos con 8 equipos cada uno (el body es un arreglo plano de ids)
foreach ($n in 0..3) {
    $g = Invoke-RestMethod "$api/tournaments/$($t.id)/groups" -Method Post @json -Body (@{ name = "Grupo $([char](65 + $n))" } | ConvertTo-Json)
    Invoke-RestMethod "$api/tournaments/$($t.id)/groups/$($g.id)/teams" -Method Patch @json -Body (ConvertTo-Json @($ids[($n * 8)..($n * 8 + 7)]))
}

# 4. Iniciar: sortea y crea los 16 partidos de la ronda 1
Invoke-RestMethod "$api/tournaments/$($t.id)/start" -Method Post

# 5. Partidos pendientes
$pendientes = (Invoke-RestMethod "$api/tournaments/$($t.id)/matches") | Where-Object { $_.bracketKey -and -not $_.isCompleted }
$pendientes | Select-Object bracketKey, homeTeamId, visitorTeamId

# 6. Reportar un marcador (se usa el id del partido, no el bracketKey)
$m = $pendientes[0]
Invoke-RestMethod "$api/tournaments/$($t.id)/bracket/matches/$($m.id)/score" -Method Patch @json -Body '{"homeTeamScore":3,"visitorTeamScore":1}'

# 7. Campeón (solo cuando el torneo está FINISHED)
Invoke-RestMethod "$api/tournaments/$($t.id)/champion"
```

Endpoints principales:

| Método | Ruta | Qué hace |
|---|---|---|
| GET/POST | `/teams` | Lista / crea equipos |
| PUT/DELETE | `/teams/{id}` | Renombra / borra (borrado lógico) |
| GET/POST | `/tournaments` | Lista / crea torneos |
| GET/PUT/PATCH/DELETE | `/tournaments/{id}` | Detalle con grupos y partidos / cambia / borra |
| POST | `/tournaments/{id}/groups` | Crea un grupo |
| PATCH | `/tournaments/{id}/groups/{groupId}/teams` | Agrega equipos al grupo |
| POST | `/tournaments/{id}/start` | Sortea e inicia el bracket |
| GET | `/tournaments/{id}/matches` | Todos los partidos del torneo |
| PATCH | `/tournaments/{id}/bracket/matches/{matchId}/score` | Captura un marcador del bracket |
| GET | `/tournaments/{id}/champion` | Equipo campeón |

---

## 3. Conectarse a la base

En Fedora:

```bash
podman exec -it tournament_db psql -U postgres -d tournament_db
```

Desde Windows:

```powershell
wsl -d FedoraLinux-44 -- podman exec -it tournament_db psql -U postgres -d tournament_db
```

Dentro de `psql`: `\dt` lista las tablas, `\d matches` describe una tabla y `\q` sale.

Para correr un archivo `.sql` sin entrar a la consola (en Fedora, o en Git Bash anteponiendo
`wsl -d FedoraLinux-44 --` a `podman`):

```bash
podman exec -i tournament_db psql -U postgres -d tournament_db < consulta.sql
```

Desde PowerShell:

```powershell
Get-Content .\consulta.sql | wsl -d FedoraLinux-44 -- podman exec -i tournament_db psql -U postgres -d tournament_db
```

Usa el usuario `postgres` para consultar. La API se conecta como `tournament_svc`.

### Cómo están guardados los datos

| Tabla | Qué guarda | Columnas clave |
|---|---|---|
| `teams` | Equipos | `name`, `deleted_at` |
| `tournaments` | Torneos | `status` (`Created`, `InProgress`, `Finished`), `champion_team_id`, `seeded_team_ids` (orden del sorteo), `format_type` |
| `groups` / `group_teams` | Inscripción por grupos | `tournament_id`, `team_id` |
| `matches` | Partidos | `bracket_key` (`wb-r1-m0`, `lb-r2-m1`, `grand-final`, `grand-final-reset`), `winner` (`Home` / `Visitor`), `is_completed`, `result_order` (orden de captura dentro del torneo), `last_update_date` |

- En la base los valores van en PascalCase (`Finished`, `Home`); en la API, en `SNAKE_CASE_UPPER`.
- **Borrado lógico:** nada se borra de verdad, se llena `deleted_at`. Filtra
  `deleted_at IS NULL` para ver solo lo vigente. En las consultas de historial, los equipos
  borrados se siguen mostrando con su nombre.
- **`last_update_date`** se actualiza en cada `UPDATE` gracias a los triggers `*_set_last_update`.
  En un partido, es el momento en que se capturó su marcador.

---

## 4. Consultas

Todas están probadas contra datos reales. Para ver otra cantidad, cambia el `LIMIT`.

### 4.1 Últimos 20 campeones

El momento en que terminó cada torneo es la captura de su último partido: la gran final o el desempate.

```sql
SELECT t.name AS torneo,
       c.name AS campeon,
       (SELECT max(m.last_update_date)
          FROM matches m
         WHERE m.tournament_id = t.id AND m.is_completed) AS termino,
       EXISTS (SELECT 1 FROM matches m
                WHERE m.tournament_id = t.id AND m.bracket_key = 'grand-final-reset') AS hubo_desempate
FROM tournaments t
JOIN teams c ON c.id = t.champion_team_id
WHERE t.status = 'Finished' AND t.deleted_at IS NULL
ORDER BY termino DESC
LIMIT 20;
```

### 4.2 Últimos 20 ganadores de partidos

```sql
SELECT m.last_update_date AS capturado,
       t.name AS torneo,
       m.bracket_key AS partido,
       h.name AS local,
       m.home_team_score || '-' || m.visitor_team_score AS marcador,
       v.name AS visitante,
       CASE m.winner WHEN 'Home' THEN h.name ELSE v.name END AS ganador
FROM matches m
JOIN tournaments t ON t.id = m.tournament_id
JOIN teams h ON h.id = m.home_team_id
JOIN teams v ON v.id = m.visitor_team_id
WHERE m.is_completed AND m.deleted_at IS NULL AND t.deleted_at IS NULL
ORDER BY m.last_update_date DESC, m.result_order DESC
LIMIT 20;
```

### 4.3 Equipos con más títulos

```sql
SELECT c.name AS equipo, count(*) AS titulos
FROM tournaments t
JOIN teams c ON c.id = t.champion_team_id
WHERE t.status = 'Finished' AND t.deleted_at IS NULL
GROUP BY c.name
ORDER BY titulos DESC, equipo
LIMIT 20;
```

### 4.4 Récord de ganados y perdidos por equipo

```sql
WITH r AS (
  SELECT CASE m.winner WHEN 'Home' THEN m.home_team_id ELSE m.visitor_team_id END AS ganador,
         CASE m.winner WHEN 'Home' THEN m.visitor_team_id ELSE m.home_team_id END AS perdedor
  FROM matches m
  JOIN tournaments t ON t.id = m.tournament_id
  WHERE m.is_completed AND m.deleted_at IS NULL AND t.deleted_at IS NULL
)
SELECT tm.name AS equipo,
       count(*) FILTER (WHERE r.ganador = tm.id)  AS ganados,
       count(*) FILTER (WHERE r.perdedor = tm.id) AS perdidos
FROM teams tm
JOIN r ON tm.id IN (r.ganador, r.perdedor)
GROUP BY tm.name
ORDER BY ganados DESC, perdidos
LIMIT 20;
```

### 4.5 Estado y avance de cada torneo

```sql
SELECT t.name AS torneo,
       t.status,
       cardinality(t.seeded_team_ids) AS equipos,
       count(m.id) FILTER (WHERE m.is_completed)     AS jugados,
       count(m.id) FILTER (WHERE NOT m.is_completed) AS pendientes,
       c.name AS campeon,
       t.created_at
FROM tournaments t
LEFT JOIN matches m ON m.tournament_id = t.id AND m.deleted_at IS NULL
LEFT JOIN teams c ON c.id = t.champion_team_id
WHERE t.deleted_at IS NULL
GROUP BY t.id, t.name, t.status, t.seeded_team_ids, c.name, t.created_at
ORDER BY t.created_at DESC;
```

Un torneo de 32 equipos termina con 62 partidos, o 63 si hubo desempate (`2n − 2` / `2n − 1`).
Los torneos creados antes de la regla de 32 pueden tener otro número de equipos.

### 4.6 Partidos pendientes de un torneo

```sql
SELECT m.bracket_key AS partido, h.name AS local, v.name AS visitante, m.id AS match_id
FROM matches m
JOIN tournaments t ON t.id = m.tournament_id
JOIN teams h ON h.id = m.home_team_id
JOIN teams v ON v.id = m.visitor_team_id
WHERE t.name = 'Copa Interfaz'            -- cambia el nombre
  AND NOT m.is_completed AND m.deleted_at IS NULL
ORDER BY m.bracket_key;
```

`match_id` es el que va en `PATCH .../bracket/matches/{matchId}/score`.

### 4.7 Historial de un torneo en orden de captura

```sql
SELECT m.result_order AS orden,
       m.bracket_key AS partido,
       h.name AS local,
       m.home_team_score || '-' || m.visitor_team_score AS marcador,
       v.name AS visitante,
       m.last_update_date AS capturado
FROM matches m
JOIN tournaments t ON t.id = m.tournament_id
JOIN teams h ON h.id = m.home_team_id
JOIN teams v ON v.id = m.visitor_team_id
WHERE t.name = 'Copa Interfaz'            -- cambia el nombre
  AND m.is_completed
ORDER BY m.result_order;
```

### 4.8 Camino del campeón

```sql
SELECT m.result_order AS orden,
       m.bracket_key AS partido,
       CASE WHEN m.home_team_id = t.champion_team_id THEN v.name ELSE h.name END AS rival,
       m.home_team_score || '-' || m.visitor_team_score AS marcador,
       CASE WHEN (m.winner = 'Home') = (m.home_team_id = t.champion_team_id)
            THEN 'Ganó' ELSE 'Perdió' END AS resultado
FROM tournaments t
JOIN matches m ON m.tournament_id = t.id
              AND t.champion_team_id IN (m.home_team_id, m.visitor_team_id)
JOIN teams h ON h.id = m.home_team_id
JOIN teams v ON v.id = m.visitor_team_id
WHERE t.name = 'Copa Interfaz'            -- cambia el nombre
  AND m.is_completed
ORDER BY m.result_order;
```

### 4.9 Revisión de salud: torneos atorados

Un torneo en curso sin partidos pendientes no debería existir. Si aparece alguno, falló una
escritura a la mitad de un reporte (ver la auditoría: falta una transacción en `BracketDelegate`).

```sql
SELECT t.id, t.name
FROM tournaments t
WHERE t.status = 'InProgress' AND t.deleted_at IS NULL
  AND NOT EXISTS (SELECT 1 FROM matches m
                   WHERE m.tournament_id = t.id AND NOT m.is_completed AND m.deleted_at IS NULL);
```

---

## 5. Base creada antes de los triggers

Si tu volumen se creó antes de que `db_script.sql` trajera los triggers de `last_update_date`,
las consultas 4.1 y 4.2 van a ordenar por la fecha de alta y no por la de captura. Para
agregarlos sin borrar datos, conéctate como en la sección 3 y ejecuta:

```sql
\connect tournament_db tournament_admin

CREATE OR REPLACE FUNCTION set_last_update_date() RETURNS trigger AS $$
BEGIN
    NEW.last_update_date := CURRENT_TIMESTAMP;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER teams_set_last_update BEFORE UPDATE ON teams
    FOR EACH ROW EXECUTE FUNCTION set_last_update_date();
CREATE TRIGGER tournaments_set_last_update BEFORE UPDATE ON tournaments
    FOR EACH ROW EXECUTE FUNCTION set_last_update_date();
CREATE TRIGGER groups_set_last_update BEFORE UPDATE ON groups
    FOR EACH ROW EXECUTE FUNCTION set_last_update_date();
CREATE TRIGGER matches_set_last_update BEFORE UPDATE ON matches
    FOR EACH ROW EXECUTE FUNCTION set_last_update_date();
```

Los partidos capturados antes de esto conservan su fecha de alta.

---

## 6. Respaldar y restaurar

En Fedora. El respaldo se copia a `C:\Users\chris\backups` (en Fedora es
`/mnt/c/Users/chris/backups`) para que también se vea desde Windows.

Respaldo:

```bash
podman exec tournament_db pg_dump -U postgres -d tournament_db -F c -f /tmp/respaldo.dump
```

```bash
mkdir -p /mnt/c/Users/chris/backups
podman cp tournament_db:/tmp/respaldo.dump /mnt/c/Users/chris/backups/respaldo.dump
```

Revisar que el respaldo se puede leer:

```bash
podman exec tournament_db pg_restore --list /tmp/respaldo.dump | head
```

Restaurar sobre una base existente. **Reemplaza los datos actuales:**

```bash
podman cp /mnt/c/Users/chris/backups/respaldo.dump tournament_db:/tmp/respaldo.dump
```

```bash
podman exec tournament_db pg_restore -U postgres -d tournament_db --clean --if-exists /tmp/respaldo.dump
```

---

## 7. Monitoreo (Prometheus + Grafana) y pruebas de carga (Locust)

`docker-compose.monitoring.yml` agrega cuatro contenedores sobre la red `development` del
compose principal. Por eso se levanta **después** de la API y la base:

```bash
podman compose -f docker-compose.yml up -d
```

```bash
podman compose -f docker-compose.monitoring.yml up -d
```

| Herramienta | Dirección | Qué hay |
|---|---|---|
| Grafana | http://localhost:3000 | Dashboard **Tournament API**: peticiones/s, latencia p50/p95/p99, errores 5xx, códigos HTTP, CPU y memoria de la API, conexiones y transacciones de Postgres. Entra sin sesión como lector; para editar, `admin` / `admin` |
| Prometheus | http://localhost:9090 | `Status → Targets` debe mostrar `tournaments-api`, `postgres` y `prometheus` en **UP** |
| Locust | http://localhost:8089 | Pruebas de carga con `loadtest/locustfile.py` contra `http://tournament_api:8080` |

Los archivos de configuración están en `monitoring/`:

- `prometheus.yml`: qué se raspa y cada cuánto (5 s).
- `grafana/provisioning/`: datasource y carpeta de dashboards.
- `grafana/dashboards/tournament-api.json`: el dashboard. Si lo cambias desde la UI de Grafana,
  expórtalo y reemplaza este archivo para no perder los cambios.

### Correr una prueba de carga

1. Abre http://localhost:8089.
2. Escribe el número de usuarios (por ejemplo 5) y la tasa de arranque (1 por segundo). El host
   ya viene puesto como `http://tournament_api:8080`; no lo cambies a `localhost`, porque
   Locust corre en un contenedor de Podman, en la red `development`.
3. Pulsa **Start** y abre Grafana para verlo en vivo.

Cada usuario repite un ciclo completo: crea 32 equipos, crea un torneo de 4 grupos de 8, inscribe,
inicia, juega los 62 o 63 partidos, consulta el campeón y borra lo que creó. Con 5 usuarios en una
laptop salen alrededor de 600 peticiones/s, con p95 de unos 12 ms y 0 % de fallas. Para cambiar
los grupos, edita `GROUPS_PER_TOURNAMENT` en el compose (debe dividir a 32).

Al terminar, pulsa **Stop**. En la pestaña **Download Data** de Locust puedes bajar el reporte
HTML y los CSV de la corrida.

También se puede arrancar y detener la prueba desde la terminal:

```bash
curl -X POST http://localhost:8089/swarm -F user_count=5 -F spawn_rate=1 -F host=http://tournament_api:8080
```

```bash
curl -X POST http://localhost:8089/stop
```

> Los datos de la prueba de carga se guardan en la misma base. Locust borra lo que crea, pero
> como el borrado es lógico las filas se quedan con `deleted_at`. Las consultas de la sección 4
> ya filtran `deleted_at IS NULL`.

### Varias réplicas de la API (Resultado 3)

`docker-compose.scale.yml` levanta 3 réplicas de la API (0.1 núcleos cada una) detrás de Traefik,
en http://localhost:8082. Prometheus encuentra cada réplica por DNS.

Configura primero `~/.config/containers/containers.conf` (ver
[levantar-desde-cero.md](levantar-desde-cero.md) sección 3). Traefik lee el socket de Podman
(`podman.socket` debe estar activo: `systemctl --user is-active podman.socket`). Después se
detiene la API de una sola instancia:

```bash
# podman update solo acepta un contenedor por llamada:
podman update --cpus 0.1 tournament_api
podman update --cpus 0.1 tournament_db

podman stop tournament_api
DOCKER_SOCK=/run/user/$(id -u)/podman/podman.sock \
  podman compose -f docker-compose.scale.yml up -d --build
```

Para que Locust le pegue a Traefik en lugar de a `tournament_api`:

```bash
API_HOST=http://traefik:8080 STRESS_CSV=r3b/stress \
  podman compose -f docker-compose.monitoring.yml -f docker-compose.stress.yml up -d --force-recreate locust locust-worker
```

Para volver a una sola instancia:

```bash
podman compose -f docker-compose.scale.yml down
podman start tournament_api
```

### Apagar el monitoreo

```bash
podman compose -f docker-compose.monitoring.yml stop
```

Para quitarlo y borrar su historial de métricas y la configuración de Grafana (no toca la base del torneo):

```bash
podman compose -f docker-compose.monitoring.yml down -v
```
