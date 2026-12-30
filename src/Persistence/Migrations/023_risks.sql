ALTER TABLE keepwarm_metrics ADD COLUMN IF NOT EXISTS certificate_expires timestamptz;
CREATE INDEX IF NOT EXISTS keepwarm_certificate
    ON keepwarm_metrics(job_id, event_time DESC, event_id DESC)
    WHERE certificate_expires IS NOT NULL;

ALTER TABLE keepwarm_settings
    ADD COLUMN IF NOT EXISTS risk_revision bigint NOT NULL DEFAULT 1 CHECK (risk_revision > 0),
    ADD COLUMN IF NOT EXISTS warning_days int NOT NULL DEFAULT 30 CHECK (warning_days BETWEEN 2 AND 365),
    ADD COLUMN IF NOT EXISTS critical_days int NOT NULL DEFAULT 7 CHECK (critical_days > 0 AND critical_days < warning_days),
    ADD COLUMN IF NOT EXISTS slow_checks int NOT NULL DEFAULT 3 CHECK (slow_checks BETWEEN 2 AND 10);
