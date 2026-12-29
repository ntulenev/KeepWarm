ALTER TABLE keepwarm_jobs
    ADD COLUMN IF NOT EXISTS method text NOT NULL DEFAULT 'GET',
    ADD COLUMN IF NOT EXISTS body text,
    ADD COLUMN IF NOT EXISTS content_type text;
