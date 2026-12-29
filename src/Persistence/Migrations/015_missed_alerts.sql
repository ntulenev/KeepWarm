ALTER TABLE keepwarm_settings ADD COLUMN IF NOT EXISTS notify_missed boolean NOT NULL DEFAULT false;
ALTER TABLE keepwarm_jobs ADD COLUMN IF NOT EXISTS missed_through timestamptz;
CREATE TABLE IF NOT EXISTS keepwarm_missed_batches (
    delivery_key text PRIMARY KEY,
    event_time timestamptz NOT NULL,
    portal text NOT NULL,
    job_ids uuid[] NOT NULL
);

-- Only an actual scheduled attempt ends a notified episode.
CREATE OR REPLACE FUNCTION keepwarm_attempted() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    UPDATE keepwarm_jobs SET missed_through=NULL
    WHERE id=NEW.job_id AND missed_through<=NEW.due AND cadence_revision<=NEW.revision;
    RETURN NEW;
END $$;
CREATE OR REPLACE TRIGGER keepwarm_attempt AFTER INSERT ON keepwarm_metrics
    FOR EACH ROW WHEN (NEW.due IS NOT NULL AND NEW.outcome<>'skipped')
    EXECUTE FUNCTION keepwarm_attempted();
