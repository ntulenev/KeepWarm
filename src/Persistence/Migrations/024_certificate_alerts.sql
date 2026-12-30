ALTER TABLE keepwarm_settings ADD COLUMN IF NOT EXISTS notify_certificates boolean NOT NULL DEFAULT false;

DO $$
BEGIN
    IF NOT EXISTS (SELECT FROM pg_constraint WHERE conrelid='keepwarm_receipts'::regclass
                   AND conname='keepwarm_delivery_kinds' AND pg_get_constraintdef(oid) LIKE '%tls_warning%') THEN
        ALTER TABLE keepwarm_receipts DROP CONSTRAINT IF EXISTS keepwarm_delivery_kinds;
        ALTER TABLE keepwarm_receipts ADD CONSTRAINT keepwarm_delivery_kinds
            CHECK (kind IN ('opened','recovered','daily','weekly','test','missed','resumed','tls_warning','tls_urgent'));
    END IF;
END $$;

-- Deduplication survives the shorter history window. Only the expiry and highest level are needed.
CREATE TABLE IF NOT EXISTS keepwarm_tls_claims (
    job_id uuid NOT NULL REFERENCES keepwarm_jobs(id) ON DELETE CASCADE,
    health_revision bigint NOT NULL,
    expires timestamptz NOT NULL,
    kind text NOT NULL CHECK (kind IN ('tls_warning','tls_urgent')),
    PRIMARY KEY (job_id,health_revision,expires)
);

CREATE TABLE IF NOT EXISTS keepwarm_tls_events (
    delivery_key text PRIMARY KEY,
    kind text NOT NULL CHECK (kind IN ('tls_warning','tls_urgent')),
    event_time timestamptz NOT NULL,
    job_id uuid NOT NULL,
    name text NOT NULL,
    portal text NOT NULL
);
CREATE INDEX IF NOT EXISTS keepwarm_tls_time ON keepwarm_tls_events(event_time DESC);
