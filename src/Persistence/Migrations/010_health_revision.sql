-- Earlier releases did not retain previous definitions. Only results of the
-- current revision can safely seed health when upgrading an existing job.
ALTER TABLE keepwarm_jobs ADD COLUMN IF NOT EXISTS health_revision bigint;

CREATE OR REPLACE FUNCTION keepwarm_reset_health() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    DELETE FROM keepwarm_incidents WHERE job_id=NEW.id;
    RETURN NEW;
END $$;

CREATE OR REPLACE TRIGGER keepwarm_reset AFTER UPDATE OF health_revision ON keepwarm_jobs
    FOR EACH ROW WHEN (coalesce(OLD.health_revision, 1) <> NEW.health_revision)
    EXECUTE FUNCTION keepwarm_reset_health();

UPDATE keepwarm_jobs SET health_revision=revision WHERE health_revision IS NULL;
ALTER TABLE keepwarm_jobs ALTER COLUMN health_revision SET DEFAULT 1,
    ALTER COLUMN health_revision SET NOT NULL;

-- Serialize evaluation with edits. An old completion remains in history, but
-- cannot contribute to an incident after the target has changed.
CREATE OR REPLACE FUNCTION keepwarm_current_check(job uuid, version bigint)
RETURNS boolean LANGUAGE plpgsql AS $$
BEGIN
    PERFORM 1 FROM keepwarm_jobs WHERE id=job AND health_revision<=version FOR SHARE;
    RETURN FOUND;
END $$;

CREATE OR REPLACE TRIGGER keepwarm_alert AFTER INSERT ON keepwarm_metrics
    FOR EACH ROW WHEN (NEW.outcome IN ('success','failure')
        AND keepwarm_current_check(NEW.job_id, NEW.revision))
    EXECUTE FUNCTION keepwarm_transition();
