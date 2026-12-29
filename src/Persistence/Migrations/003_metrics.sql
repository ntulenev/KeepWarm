CREATE TABLE IF NOT EXISTS keepwarm_settings (
    singleton boolean PRIMARY KEY DEFAULT true CHECK (singleton),
    metrics_retention_days int NOT NULL DEFAULT 7 CHECK (metrics_retention_days BETWEEN 1 AND 365),
    coverage_start timestamptz NOT NULL DEFAULT now(),
    history_floor timestamptz NOT NULL DEFAULT 'epoch'
);
INSERT INTO keepwarm_settings (singleton) VALUES (true) ON CONFLICT DO NOTHING;

-- No foreign key to jobs. A removed schedule keeps its redacted evidence until expiry.
CREATE TABLE IF NOT EXISTS keepwarm_metrics (
    event_id uuid PRIMARY KEY,
    job_id uuid NOT NULL,
    revision bigint NOT NULL,
    event_time timestamptz NOT NULL,
    due timestamptz,
    started timestamptz,
    finished timestamptz,
    outcome text NOT NULL CHECK (outcome IN ('success','failure','cancelled','skipped')),
    code int,
    duration_ms bigint,
    reason text,
    recovery boolean NOT NULL,
    name text NOT NULL,
    description text NOT NULL,
    method text NOT NULL,
    safe_url text NOT NULL,
    timeout_seconds int NOT NULL,
    CHECK (event_time = coalesce(finished, due)),
    CHECK (position('?' in safe_url) = 0)
);
CREATE INDEX IF NOT EXISTS keepwarm_event_time ON keepwarm_metrics(event_time, event_id);
CREATE INDEX IF NOT EXISTS keepwarm_job_time ON keepwarm_metrics(job_id, event_time DESC, event_id DESC);
CREATE INDEX IF NOT EXISTS keepwarm_health ON keepwarm_metrics(job_id, outcome, event_time DESC);
