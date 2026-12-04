-- ------------------------------------------------------------------
-- Migración 001 (Resultado 2): índices para consultas con soft delete.
-- Idempotente: se puede correr varias veces. No borra ni cambia datos.
-- Correr como postgres (CREATE EXTENSION necesita superusuario):
--   docker exec -i tournament_db psql -U postgres -d tournament_db < database/migrations/001_resultado2_indices.sql
--   podman exec -i tournament_db psql -U postgres -d tournament_db < database/migrations/001_resultado2_indices.sql
-- ------------------------------------------------------------------

\set ON_ERROR_STOP on

-- Estadísticas por consulta (también requiere shared_preload_libraries=pg_stat_statements).
CREATE EXTENSION IF NOT EXISTS pg_stat_statements;

-- Los únicos índices de matches exigen bracket_key/result_order IS NOT NULL, así que
-- "WHERE deleted_at IS NULL AND tournament_id = ?" era Seq Scan de toda la tabla.
CREATE INDEX IF NOT EXISTS match_tournament_live_idx
    ON matches (tournament_id) WHERE deleted_at IS NULL;

-- ExistsByName de torneo compara lower(name). NO es único a propósito.
CREATE INDEX IF NOT EXISTS tournament_lower_name_live_idx
    ON tournaments (lower(name)) WHERE deleted_at IS NULL;

ANALYZE matches;
ANALYZE tournaments;
ANALYZE teams;
