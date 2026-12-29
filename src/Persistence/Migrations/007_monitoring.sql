ALTER TABLE keepwarm_jobs
    ADD COLUMN IF NOT EXISTS expected_code int CHECK (expected_code BETWEEN 100 AND 599),
    ADD COLUMN IF NOT EXISTS contains_text text,
    ADD COLUMN IF NOT EXISTS json_path text,
    ADD COLUMN IF NOT EXISTS json_value text,
    ADD COLUMN IF NOT EXISTS slow_ms int CHECK (slow_ms BETWEEN 1 AND 120000),
    ADD COLUMN IF NOT EXISTS retries int NOT NULL DEFAULT 0 CHECK (retries BETWEEN 0 AND 2);
ALTER TABLE keepwarm_metrics ADD COLUMN IF NOT EXISTS retries int DEFAULT 0;
CREATE TABLE IF NOT EXISTS keepwarm_digests (
    cadence text PRIMARY KEY CHECK (cadence IN ('daily','weekly')),
    last_end timestamptz NOT NULL,
    delivered boolean
);
ALTER TABLE keepwarm_settings
    ADD COLUMN IF NOT EXISTS daily_since timestamptz,
    ADD COLUMN IF NOT EXISTS weekly_since timestamptz;
