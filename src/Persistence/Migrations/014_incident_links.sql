-- Retained links are resolved against the current history floor when read.
ALTER TABLE keepwarm_incidents ADD COLUMN IF NOT EXISTS opening_id uuid,
    ADD COLUMN IF NOT EXISTS last_failure_id uuid;
ALTER TABLE keepwarm_notifications ADD COLUMN IF NOT EXISTS opening_id uuid,
    ADD COLUMN IF NOT EXISTS last_failure_id uuid, ADD COLUMN IF NOT EXISTS recovery_id uuid;

CREATE OR REPLACE FUNCTION keepwarm_transition() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    threshold int;
    floor_at timestamptz;
    was_open boolean;
    recent timestamptz[];
    transition text;
    opening uuid;
    last_failed uuid;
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
    SELECT opening_id,last_failure_id,opened, ARRAY(SELECT ts FROM unnest(failures) ts WHERE ts>=floor_at)
      INTO opening,last_failed,was_open, recent FROM keepwarm_incidents WHERE job_id=NEW.job_id FOR UPDATE;
    was_open := was_open AND cardinality(recent)>0;
    IF NEW.outcome='success' THEN
        IF was_open THEN
            transition := 'recovered';
            UPDATE keepwarm_notifications SET recovery_id=NEW.event_id WHERE event_id=opening;
        END IF;
        DELETE FROM keepwarm_incidents WHERE job_id=NEW.job_id;
    ELSE
        recent := (array_prepend(NEW.event_time, recent))[1:100];
        IF NOT was_open AND cardinality(recent)>=threshold THEN
            opening := NEW.event_id;
            transition := 'opened';
            was_open := true;
        END IF;
        last_failed := NEW.event_id;
        IF was_open AND opening <> NEW.event_id THEN
            UPDATE keepwarm_notifications SET last_failure_id=last_failed WHERE event_id=opening;
        END IF;
        UPDATE keepwarm_incidents SET failures=recent, opened=was_open,
            last_failure_id=last_failed, opening_id=CASE WHEN was_open THEN opening END
        WHERE job_id=NEW.job_id;
    END IF;
    IF transition IS NOT NULL THEN
        INSERT INTO keepwarm_notifications(event_id,kind,opening_id,last_failure_id,recovery_id)
        VALUES (NEW.event_id,transition,opening,last_failed,
            CASE WHEN transition='recovered' THEN NEW.event_id END);
    END IF;
    RETURN NEW;
END $$;
