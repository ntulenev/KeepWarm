CREATE TABLE IF NOT EXISTS keepwarm_jobs (
    id uuid PRIMARY KEY,
    revision bigint NOT NULL CHECK (revision > 0),
    name text NOT NULL,
    description text NOT NULL,
    url text NOT NULL,
    interval_seconds int NOT NULL,
    timeout_seconds int NOT NULL,
    enabled boolean NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS keepwarm_names ON keepwarm_jobs (lower(name));
