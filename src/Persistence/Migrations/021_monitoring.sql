CREATE TABLE IF NOT EXISTS keepwarm_checkpoint (
    singleton boolean PRIMARY KEY DEFAULT true CHECK (singleton),
    since timestamptz NOT NULL,
    observed timestamptz NOT NULL CHECK (observed >= since),
    stopped boolean NOT NULL
);

CREATE TABLE IF NOT EXISTS keepwarm_interruptions (
    started timestamptz NOT NULL,
    resumed timestamptz PRIMARY KEY CHECK (resumed > started),
    estimated boolean NOT NULL
);

ALTER TABLE keepwarm_settings ADD COLUMN IF NOT EXISTS notify_resumed boolean NOT NULL DEFAULT false;
DO $$
BEGIN
    IF NOT EXISTS (SELECT FROM pg_constraint WHERE conrelid='keepwarm_receipts'::regclass
                   AND conname='keepwarm_delivery_kinds') THEN
        ALTER TABLE keepwarm_receipts DROP CONSTRAINT IF EXISTS keepwarm_receipts_kind_check;
        ALTER TABLE keepwarm_receipts ADD CONSTRAINT keepwarm_delivery_kinds
            CHECK (kind IN ('opened','recovered','daily','weekly','test','missed','resumed'));
    END IF;
END $$;
