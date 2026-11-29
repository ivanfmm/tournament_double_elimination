-- ------------------------------------------------------------------
-- Diagnóstico del "Resultado 2" (solo lectura: no cambia nada).
-- EXPLAIN (ANALYZE, BUFFERS) de las consultas equivalentes a las que genera EF.
--
-- Docker (Git Bash, por la redirección "<"):
--   docker exec -i tournament_db psql -U postgres -d tournament_db < database/diagnostico/explain_resultado2.sql > loadtest/resultados/r2_explain_antes.txt
-- Podman:
--   podman exec -i tournament_db psql -U postgres -d tournament_db < database/diagnostico/explain_resultado2.sql > loadtest/resultados/r2_explain_antes.txt
-- (después de la migración, guarda la salida en r2_explain_despues.txt)
-- ------------------------------------------------------------------

\pset pager off
\timing off

\echo '=== Conteos de filas (vivas / totales) ==='
SELECT 'teams' AS tabla,
       count(*) FILTER (WHERE deleted_at IS NULL) AS vivas,
       count(*) AS totales
FROM teams
UNION ALL
SELECT 'tournaments',
       count(*) FILTER (WHERE deleted_at IS NULL),
       count(*)
FROM tournaments
UNION ALL
SELECT 'matches',
       count(*) FILTER (WHERE deleted_at IS NULL),
       count(*)
FROM matches;

\echo '=== Índices de teams, tournaments y matches ==='
SELECT tablename, indexname, indexdef
FROM pg_indexes
WHERE schemaname = 'public' AND tablename IN ('teams', 'tournaments', 'matches')
ORDER BY tablename, indexname;

-- Torneo vivo con más partidos vivos (determinista: desempata por id). Se saca con una
-- subconsulta aparte y se guarda en :tid para que el EXPLAIN de (a) mida solo la consulta
-- de EF (EF manda el tournament_id como parámetro, no como subconsulta).
SELECT m.tournament_id AS tid
FROM matches m
JOIN tournaments t ON t.id = m.tournament_id AND t.deleted_at IS NULL
WHERE m.deleted_at IS NULL
GROUP BY m.tournament_id
ORDER BY count(*) DESC, m.tournament_id
LIMIT 1
\gset
\echo 'tournament_id usado en (a):' :tid

\echo ''
\echo '=== (a) Partidos de un torneo (MatchRepository.GetByTournamentAsync) ==='
EXPLAIN (ANALYZE, BUFFERS)
SELECT * FROM matches
WHERE deleted_at IS NULL AND tournament_id = :'tid';

\echo ''
\echo '=== (b) ExistsByName de torneo (TournamentRepository.ExistsByNameAsync) ==='
EXPLAIN (ANALYZE, BUFFERS)
SELECT EXISTS (
    SELECT 1 FROM tournaments
    WHERE deleted_at IS NULL AND lower(name) = 'no-existe'
);

\echo ''
\echo '=== (c) GET /teams actual (sin paginar) ==='
EXPLAIN (ANALYZE, BUFFERS)
SELECT id, name FROM teams WHERE deleted_at IS NULL;

\echo ''
\echo '=== (d) GET /teams paginado (page=1, pageSize=50) ==='
EXPLAIN (ANALYZE, BUFFERS)
SELECT id, name FROM teams
WHERE deleted_at IS NULL
ORDER BY name
LIMIT 50 OFFSET 0;

\echo ''
\echo '=== (e) GET /tournaments actual (sin paginar) ==='
EXPLAIN (ANALYZE, BUFFERS)
SELECT * FROM tournaments WHERE deleted_at IS NULL;

\echo ''
\echo '=== (f) GET /tournaments paginado (page=1, pageSize=50) ==='
EXPLAIN (ANALYZE, BUFFERS)
SELECT * FROM tournaments
WHERE deleted_at IS NULL
ORDER BY name
LIMIT 50 OFFSET 0;
