ALTER TABLE keepwarm_changes ALTER COLUMN job_id DROP NOT NULL;
ALTER TABLE keepwarm_changes ALTER COLUMN revision DROP NOT NULL;
ALTER TABLE keepwarm_changes ADD COLUMN IF NOT EXISTS detail text;
