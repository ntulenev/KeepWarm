-- Reserve all destinations before any external I/O. Only keep public labels.
CREATE TABLE IF NOT EXISTS keepwarm_receipts (
    delivery_key text NOT NULL,
    kind text NOT NULL CHECK (kind IN ('opened','recovered','daily','weekly','test','missed')),
    event_time timestamptz NOT NULL,
    channel text NOT NULL CHECK (channel IN ('webhook','telegram','smtp')),
    attempted timestamptz NOT NULL DEFAULT now(),
    outcome text NOT NULL DEFAULT 'unknown' CHECK (outcome IN ('unknown','accepted','rejected')),
    completed timestamptz,
    PRIMARY KEY (delivery_key, channel)
);
CREATE INDEX IF NOT EXISTS keepwarm_receipt_time ON keepwarm_receipts(event_time DESC,delivery_key);
