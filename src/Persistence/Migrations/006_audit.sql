CREATE TABLE IF NOT EXISTS keepwarm_changes (
    sequence bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    changed timestamptz NOT NULL DEFAULT now(),
    actor text NOT NULL,
    action text NOT NULL,
    job_id uuid NOT NULL,
    revision bigint NOT NULL
);
CREATE INDEX IF NOT EXISTS keepwarm_change_time ON keepwarm_changes(changed);
