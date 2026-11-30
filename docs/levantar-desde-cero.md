# Levantar todo desde cero

Guía para pasar de "no tengo nada" a "tengo la API, la interfaz y la base corriendo" con
contenedores. Probada el 2026-11-27 en Windows 11 con Docker Desktop 29.9.

Al final vas a tener:

| Servicio | Contenedor | Dirección |
|---|---|---|
| PostgreSQL 17 | `tournament_db` | `localhost:5432` |
| API + interfaz web | `tournament_api` | http://localhost:8081 |

---

## 1. Requisitos

- **Git**.
- **Un motor de contenedores**, cualquiera de estos dos:
  - Windows: **Docker Desktop** (abierto y con el motor corriendo).
  - Fedora: **Podman** y `podman-compose` (`sudo dnf install -y podman podman-compose`).
- **Puertos libres:** `5432` (Postgres) y `8081` (API).
- *Opcional:* **.NET SDK 10**, solo si quieres correr las pruebas o usar el plan B del paso 4.

Para revisar que los puertos están libres:

```powershell
netstat -ano | findstr ":5432 :8081"
```

Si no imprime nada, están libres. En Fedora: `sudo ss -tlnp | grep -E '5432|8081'`.

---

## 2. Clonar el repositorio

```powershell
git clone https://github.com/ivanfmm/tournament_double_elimination.git
```

```powershell
cd tournament_double_elimination
```

Si vas a trabajar en una rama en particular:

```powershell
git checkout <rama>
```

---

## 3. Levantar base de datos y API

Desde la raíz del repo:

```powershell
docker compose -f docker-compose.yml up -d --build
```

En Fedora con Podman:

```bash
# Primera vez: instalar podman-compose y configurarlo como proveedor de compose
sudo dnf install -y podman-compose

# Añadir la sección [engine] a ~/.config/containers/containers.conf
# (crea el archivo si no existe; la sección [network] puede ya estar)
cat >> ~/.config/containers/containers.conf << 'EOF'

[engine]
compose_providers = ["podman-compose"]
compose_warning_logs = false
EOF

# Verificar que ya no usa el plugin de Docker Desktop:
podman compose version   # debe mostrar "podman-compose version X.Y"

# Levantar:
podman compose -f docker-compose.yml up -d --build
```

Qué pasa la primera vez:

1. Se descarga `postgres:17.6-alpine3.22` y, con el volumen `tournament_pgdata` vacío, Postgres
   ejecuta `database/init/db_script.sql`. Ese script crea los usuarios (`tournament_svc`,
   `tournament_admin`), la base `tournament_db`, las tablas, los índices y los triggers.
2. Se construye la imagen de la API con `Containerfile`. Descarga la imagen del SDK de .NET
   (unos 900 MB), así que **la primera vez puede tardar bastante**. Las siguientes reutilizan la caché.
3. La API arranca hasta que la base pasa su `healthcheck`.

> El script de `database/init/` **solo corre cuando el volumen está vacío**. Si cambias el
> script y quieres que se vuelva a aplicar, tienes que borrar el volumen (ver sección 7), y eso
> borra los datos.

---

## 4. Plan B: la descarga del SDK es muy lenta

Si `--build` se queda horas en `FROM mcr.microsoft.com/dotnet/sdk:10.0`, puedes compilar en tu
máquina y meter solo el resultado en la imagen `aspnet:10.0`, que es mucho más chica. Necesitas
el .NET SDK 10 instalado.

```powershell
docker compose -f docker-compose.yml up -d --no-build tournament_db
```

```powershell
dotnet publish src/TournamentServices.Api -c Release -o .\publish-local\app
```

Crea `publish-local\Dockerfile` con este contenido:

```dockerfile
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY app/ .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "TournamentServices.Api.dll"]
```

```powershell
docker build -t tournament_api:local .\publish-local
```

```powershell
docker run -d --name tournament_api --network development -p 8081:8080 -e "ConnectionStrings__DefaultConnection=Host=tournament_db;Port=5432;Database=tournament_db;Username=tournament_svc;Password=password" tournament_api:local
```

`publish-local/` no se sube al repo: bórrala cuando termines o agrégala a tu `.gitignore` local.

---

## 5. Verificar que todo está arriba

```powershell
docker compose -f docker-compose.yml ps
```

Los dos contenedores deben salir como `running` y `tournament_db` como `healthy`.

```powershell
curl.exe http://localhost:8081/health
```

Debe responder `Services running`.

Para revisar que la base tiene sus tablas y triggers:

```powershell
docker exec tournament_db psql -U postgres -d tournament_db -c "\dt" -c "select tgname from pg_trigger where not tgisinternal;"
```

Esperado: 5 tablas (`teams`, `tournaments`, `groups`, `group_teams`, `matches`) y 4 triggers
`*_set_last_update`.

---

## 6. Recorrer el flujo en la interfaz

Abre http://localhost:8081.

1. **Equipos:** deja "32 equipos" y pulsa **Generar equipos de ejemplo**, o créalos uno por uno.
2. **Torneo:** escribe un nombre y pulsa **Crear torneo**. El torneo es **siempre de 32 equipos**
   (4 grupos de 8). Luego **Seleccionar todos** e **Inscribir equipos**.
3. **Iniciar torneo:** solo se habilita con los 32 inscritos. Se sortean los cruces y te lleva
   al bracket (16 partidos en la primera ronda).
4. **Bracket:** haz clic en un partido para capturar el marcador. No se aceptan empates.
   Las casillas futuras dicen de dónde sale cada lado, por ejemplo "Perdedor de W2 P1".
   **Simular ronda** y **Simular todo** capturan marcadores al azar para demos.
5. Al terminar aparece el campeón. Si el que viene de losers gana la gran final, se juega la
   **final de desempate**. Un torneo completo son 62 partidos, o 63 con desempate.

Todo queda guardado en Postgres: puedes reiniciar la API y el torneo sigue donde iba.

---

## 7. Apagar, reiniciar y borrar

Detener sin perder datos:

```powershell
docker compose -f docker-compose.yml stop
```

Volver a arrancar:

```powershell
docker compose -f docker-compose.yml start
```

Quitar contenedores sin perder datos (el volumen se queda):

```powershell
docker compose -f docker-compose.yml down
```

**Borrar todo, datos incluidos.** No se puede deshacer, y es necesario para que el script de
inicio se vuelva a ejecutar:

```powershell
docker compose -f docker-compose.yml down -v
```

Si usaste el plan B, borra también el contenedor de la API:

```powershell
docker rm -f tournament_api
```

---

## 8. Correr las pruebas

Con el .NET SDK 10:

```powershell
dotnet test TournamentServices.slnx
```

Las pruebas de Postgres (`tests/TournamentServices.Api.Tests/Postgres`) se saltan si no existe
la variable `TEST_POSTGRES`. Para correrlas contra el contenedor:

```powershell
$env:TEST_POSTGRES = "Host=localhost;Port=5432;Username=postgres;Password=password"; dotnet test TournamentServices.slnx
```

---

## 9. Problemas comunes

| Síntoma | Causa | Solución |
|---|---|---|
| `failed to connect to the docker API ... dockerDesktopLinuxEngine` | Docker Desktop no está abierto | Ábrelo y espera a que diga "Engine running" |
| `port is already allocated` en 5432 | Hay otro Postgres en tu máquina | Detén ese servicio o cambia el puerto en el compose |
| La API responde 500 y en los logs sale `relation "teams" does not exist` | El volumen ya existía y el script de inicio no corrió | `docker compose down -v` y vuelve a levantar |
| `password authentication failed for user "tournament_svc"` | Mismo caso: el volumen viene de otra versión | `docker compose down -v` |
| Torneos viejos en curso no cargan el bracket | Se crearon con las llaves del losers anteriores (`lb-round-*`, `lb-dropin-*`) | Bórralos desde la interfaz o con `DELETE /tournaments/{id}` |
| En Fedora, `permission denied` al montar `database/init` | SELinux | El compose ya trae `:Z`; revisa que no lo hayas quitado |

Para ver qué está pasando:

```powershell
docker logs -f tournament_api
```

```powershell
docker logs tournament_db
```
