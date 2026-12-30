ALTER TABLE keepwarm_maintenance ADD COLUMN IF NOT EXISTS announce boolean NOT NULL DEFAULT false;

CREATE TABLE IF NOT EXISTS keepwarm_maintenance_series (
    portal text PRIMARY KEY,
    revision bigint NOT NULL CHECK (revision > 0),
    zone text NOT NULL,
    local_start time NOT NULL,
    weekdays int[] NOT NULL CHECK (cardinality(weekdays) BETWEEN 1 AND 7),
    duration_minutes int NOT NULL CHECK (duration_minutes BETWEEN 1 AND 1439),
    enabled boolean NOT NULL,
    announce boolean NOT NULL DEFAULT false,
    skipped timestamptz
);
