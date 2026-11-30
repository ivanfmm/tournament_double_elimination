-- SELECT pg_stat_statements_reset();
-- ------------------------------------------------------------------
-- Top 15 consultas por tiempo total (pg_stat_statements). Solo lectura.
-- Descomenta la línea de arriba y córrela sola para limpiar antes de una corrida.
-- Requiere shared_preload_libraries=pg_stat_statements (docker-compose.yml) y
-- CREATE EXTENSION pg_stat_statements (database/migrations/001_resultado2_indices.sql).
--
--   docker exec -i tournament_db psql -U postgres -d tournament_db < database/diagnostico/top_consultas.sql
-- ------------------------------------------------------------------

\pset pager off

SELECT left(regexp_replace(query, '\s+', ' ', 'g'), 120) AS query,
       calls,
       round(total_exec_time::numeric, 2) AS total_exec_time_ms,
       round(mean_exec_time::numeric, 3)  AS mean_exec_time_ms,
       rows
FROM pg_stat_statements
WHERE dbid = (SELECT oid FROM pg_database WHERE datname = current_database())
ORDER BY total_exec_time DESC
LIMIT 15;
