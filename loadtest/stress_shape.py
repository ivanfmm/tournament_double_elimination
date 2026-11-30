"""
Prueba de estrés por escalones: sube usuarios hasta encontrar dónde truena la API.

Se carga junto con el locustfile normal:

    locust -f loadtest/locustfile.py,loadtest/stress_shape.py --host http://localhost:8081

Cada escalón dura STEP_SECONDS (default 120 s). Los escalones se cambian con
STRESS_STEPS="10,50,100,250,500,1000,2000,3000,4000,5000". Al terminar el último
escalón la prueba se detiene sola.
"""

from __future__ import annotations

import os

from locust import LoadTestShape

STEPS = [int(s) for s in os.getenv("STRESS_STEPS", "10,50,100,250,500,1000,2000,3000,4000,5000").split(",")]
STEP_SECONDS = int(os.getenv("STEP_SECONDS", "120"))
SPAWN_RATE = float(os.getenv("STRESS_SPAWN_RATE", "50"))


class StepStress(LoadTestShape):
    """Escalones fijos de usuarios; regresa None al acabar para detener la prueba."""

    def tick(self):
        step = int(self.get_run_time() // STEP_SECONDS)
        if step >= len(STEPS):
            return None
        return STEPS[step], SPAWN_RATE
