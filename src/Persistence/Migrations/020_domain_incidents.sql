-- The host writes domain decisions in the same transaction as the metric.
-- Older writers and direct imports still rely on the original trigger.
CREATE OR REPLACE TRIGGER keepwarm_alert AFTER INSERT ON keepwarm_metrics
    FOR EACH ROW WHEN (current_setting('keepwarm.domain_incidents', true) IS DISTINCT FROM 'on'
        AND NEW.outcome IN ('success','failure')
        AND keepwarm_current_check(NEW.job_id, NEW.revision))
    EXECUTE FUNCTION keepwarm_transition();
