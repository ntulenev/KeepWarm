ALTER TABLE keepwarm_settings
    ADD COLUMN IF NOT EXISTS dropped_total bigint NOT NULL DEFAULT 0 CHECK (dropped_total >= 0),
    ADD COLUMN IF NOT EXISTS writer_recovering boolean NOT NULL DEFAULT false;

CREATE TABLE IF NOT EXISTS keepwarm_history_gaps (
    position int PRIMARY KEY,
    first_event timestamptz NOT NULL,
    last_event timestamptz NOT NULL CHECK (last_event >= first_event)
);
