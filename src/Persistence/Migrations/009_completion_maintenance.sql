-- Capture suppression at completion. Legacy writers still consult the stored window.
ALTER TABLE keepwarm_metrics ADD COLUMN IF NOT EXISTS in_maintenance boolean;

CREATE OR REPLACE FUNCTION keepwarm_transition() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    threshold int;
    floor_at timestamptz;
    was_open boolean;
    recent timestamptz[];
    transition text;
BEGIN
    SELECT failure_threshold, greatest(history_floor, now() - metrics_retention_days * interval '24 hours')
      INTO threshold, floor_at FROM keepwarm_settings WHERE alerts_enabled;
    IF NOT FOUND OR NEW.event_time < floor_at OR
        COALESCE(NEW.in_maintenance, EXISTS (SELECT FROM keepwarm_maintenance WHERE portal=NEW.portal
            AND starts <= NEW.event_time AND ends > NEW.event_time)) THEN
        RETURN NEW;
    END IF;
    PERFORM 1 FROM keepwarm_jobs WHERE id=NEW.job_id FOR KEY SHARE;
    IF NOT FOUND THEN RETURN NEW; END IF;
    INSERT INTO keepwarm_incidents(job_id) VALUES (NEW.job_id) ON CONFLICT DO NOTHING;
    SELECT opened, ARRAY(SELECT ts FROM unnest(failures) ts WHERE ts>=floor_at)
      INTO was_open, recent FROM keepwarm_incidents WHERE job_id=NEW.job_id FOR UPDATE;
    was_open := was_open AND cardinality(recent)>0;
    IF NEW.outcome='success' THEN
        IF was_open THEN transition := 'recovered'; END IF;
        DELETE FROM keepwarm_incidents WHERE job_id=NEW.job_id;
    ELSE
        recent := (array_prepend(NEW.event_time, recent))[1:100];
        IF NOT was_open AND cardinality(recent)>=threshold THEN
            transition := 'opened';
            was_open := true;
        END IF;
        UPDATE keepwarm_incidents SET failures=recent, opened=was_open WHERE job_id=NEW.job_id;
    END IF;
    IF transition IS NOT NULL THEN
        INSERT INTO keepwarm_notifications(event_id,kind) VALUES (NEW.event_id,transition);
    END IF;
    RETURN NEW;
END $$;
