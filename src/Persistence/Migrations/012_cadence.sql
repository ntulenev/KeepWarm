-- Retain the expected first slot across restarts without fabricating old due times.
ALTER TABLE keepwarm_jobs
    ADD COLUMN IF NOT EXISTS cadence_revision bigint NOT NULL DEFAULT 1,
    ADD COLUMN IF NOT EXISTS first_expected timestamptz;
