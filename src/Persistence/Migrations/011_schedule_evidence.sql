-- Support the current scheduled result, including late arrivals and tied slots.
CREATE INDEX IF NOT EXISTS keepwarm_scheduled_slot
    ON keepwarm_metrics(job_id, due DESC, event_id DESC) WHERE due IS NOT NULL;
