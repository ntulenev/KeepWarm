ALTER TABLE keepwarm_settings
    ADD COLUMN IF NOT EXISTS dashboard_published boolean NOT NULL DEFAULT false;
