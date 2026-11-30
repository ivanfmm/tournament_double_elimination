-- podman run -d --replace --name=tournament_db --network development -e POSTGRES_PASSWORD=password -p 5432:5432 postgres:17.6-alpine3.22
-- podman exec -i tournament_db psql -U postgres -d postgres < db_script.sql

DO $$
BEGIN
    IF NOT EXISTS (SELECT FROM pg_catalog.pg_roles WHERE rolname = 'tournament_svc') THEN
        CREATE USER tournament_svc WITH PASSWORD 'password';
    END IF;
    IF NOT EXISTS (SELECT FROM pg_catalog.pg_roles WHERE rolname = 'tournament_admin') THEN
        CREATE USER tournament_admin WITH PASSWORD 'password';
    END IF;
END
$$;


-- CREATE USER tournament_svc WITH PASSWORD 'password';
-- CREATE USER tournament_admin WITH PASSWORD 'password';

CREATE DATABASE tournament_db;

\connect tournament_db

grant all privileges on database tournament_db to tournament_admin;
grant all privileges on database tournament_db to tournament_svc;
grant usage on schema public to tournament_admin;
grant usage on schema public to tournament_svc;

GRANT SELECT ON ALL TABLES IN SCHEMA public TO tournament_admin;
GRANT DELETE ON ALL TABLES IN SCHEMA public TO tournament_admin;
GRANT UPDATE ON ALL TABLES IN SCHEMA public TO tournament_admin;
GRANT INSERT ON ALL TABLES IN SCHEMA public TO tournament_admin;
GRANT CREATE ON SCHEMA public TO tournament_admin;

-- Estadísticas por consulta. Necesita superusuario, por eso va antes de cambiar a
-- tournament_admin (y shared_preload_libraries=pg_stat_statements en docker-compose.yml).
CREATE EXTENSION IF NOT EXISTS pg_stat_statements;

\connect tournament_db tournament_admin

CREATE EXTENSION IF NOT EXISTS "uuid-ossp";

CREATE TABLE TEAMS (
    id TEXT PRIMARY KEY,
    name TEXT NOT NULL,
    last_update_date TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    deleted_at TIMESTAMPTZ DEFAULT NULL
);
CREATE UNIQUE INDEX team_unique_name_idx ON teams (name) WHERE deleted_at IS NULL;

CREATE TABLE TOURNAMENTS (
    id TEXT PRIMARY KEY,
    name TEXT NOT NULL,
    format_type TEXT NOT NULL,
    number_of_groups INT NOT NULL DEFAULT 0,
    max_teams_per_group INT NOT NULL DEFAULT 0,
    status TEXT NOT NULL DEFAULT 'Created',
    champion_team_id TEXT NULL REFERENCES teams(id),
    seeded_team_ids TEXT[] NOT NULL DEFAULT '{}',
    last_update_date TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    deleted_at TIMESTAMPTZ DEFAULT NULL
);
CREATE UNIQUE INDEX tournament_unique_name_idx ON TOURNAMENTS (name) WHERE deleted_at IS NULL;
-- ExistsByName compara lower(name); no es único a propósito.
CREATE INDEX tournament_lower_name_live_idx ON TOURNAMENTS (lower(name)) WHERE deleted_at IS NULL;

CREATE TABLE GROUPS (
    id TEXT PRIMARY KEY,
    tournament_id TEXT not null references TOURNAMENTS(id),
    name TEXT NOT NULL,
    last_update_date TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    deleted_at TIMESTAMPTZ DEFAULT NULL
);
CREATE UNIQUE INDEX tournament_group_unique_name_idx ON GROUPS (tournament_id, name) WHERE deleted_at IS NULL;


CREATE TABLE MATCHES (
    id TEXT PRIMARY KEY,
    tournament_id TEXT NOT NULL REFERENCES tournaments(id),
    group_id TEXT NULL REFERENCES groups(id) ON DELETE SET NULL,
    home_team_id TEXT NOT NULL REFERENCES teams(id),
    visitor_team_id TEXT NOT NULL REFERENCES teams(id),
    home_team_score INT NOT NULL DEFAULT 0,
    visitor_team_score INT NOT NULL DEFAULT 0,
    winner TEXT NULL,
    is_completed BOOLEAN NOT NULL DEFAULT FALSE,
    bracket_key TEXT NULL,
    result_order INT NULL,
    last_update_date TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    deleted_at TIMESTAMPTZ DEFAULT NULL,

    CONSTRAINT matches_teams_different_check CHECK (home_team_id <> visitor_team_id),
    CONSTRAINT matches_winner_check CHECK (winner IN ('Home', 'Visitor')),
    CONSTRAINT matches_scores_non_negative_check CHECK (COALESCE(home_team_score, 0) >= 0 AND COALESCE(visitor_team_score, 0) >= 0),
    CONSTRAINT matches_score_both_or_none_check CHECK ((home_team_score IS NULL) = (visitor_team_score IS NULL))
);

CREATE UNIQUE INDEX match_unique_bracket_key_idx ON MATCHES (tournament_id, bracket_key)
    WHERE bracket_key IS NOT NULL AND deleted_at IS NULL;
CREATE UNIQUE INDEX match_unique_result_order_idx ON MATCHES (tournament_id, result_order)
    WHERE result_order IS NOT NULL AND deleted_at IS NULL;
-- Partidos vivos de un torneo (los dos de arriba exigen bracket_key/result_order NOT NULL).
CREATE INDEX match_tournament_live_idx ON MATCHES (tournament_id) WHERE deleted_at IS NULL;

CREATE TABLE GROUP_TEAMS (
    group_id TEXT NOT NULL REFERENCES groups(id),
    team_id  TEXT NOT NULL REFERENCES teams(id),
    PRIMARY KEY (group_id, team_id)
);

-- last_update_date solo tenía DEFAULT (fecha de alta). Con este trigger se actualiza en
-- cada UPDATE, así se sabe cuándo se capturó un marcador o cuándo terminó un torneo.
CREATE OR REPLACE FUNCTION set_last_update_date() RETURNS trigger AS $$
BEGIN
    NEW.last_update_date := CURRENT_TIMESTAMP;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER teams_set_last_update BEFORE UPDATE ON TEAMS
    FOR EACH ROW EXECUTE FUNCTION set_last_update_date();
CREATE TRIGGER tournaments_set_last_update BEFORE UPDATE ON TOURNAMENTS
    FOR EACH ROW EXECUTE FUNCTION set_last_update_date();
CREATE TRIGGER groups_set_last_update BEFORE UPDATE ON GROUPS
    FOR EACH ROW EXECUTE FUNCTION set_last_update_date();
CREATE TRIGGER matches_set_last_update BEFORE UPDATE ON MATCHES
    FOR EACH ROW EXECUTE FUNCTION set_last_update_date();

GRANT SELECT ON ALL TABLES IN SCHEMA public TO tournament_svc;
GRANT DELETE ON ALL TABLES IN SCHEMA public TO tournament_svc;
GRANT UPDATE ON ALL TABLES IN SCHEMA public TO tournament_svc;
GRANT INSERT ON ALL TABLES IN SCHEMA public TO tournament_svc;
