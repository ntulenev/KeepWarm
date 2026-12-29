ALTER TABLE keepwarm_jobs ADD COLUMN IF NOT EXISTS portal text NOT NULL DEFAULT 'Ungrouped';
ALTER TABLE keepwarm_metrics ADD COLUMN IF NOT EXISTS portal text NOT NULL DEFAULT 'Ungrouped';
CREATE TABLE IF NOT EXISTS keepwarm_maintenance (
    portal text PRIMARY KEY, starts timestamptz NOT NULL, ends timestamptz NOT NULL,
    CHECK (starts < ends)
);
CREATE INDEX IF NOT EXISTS keepwarm_portal_time ON keepwarm_metrics(portal,event_time DESC,event_id DESC);
