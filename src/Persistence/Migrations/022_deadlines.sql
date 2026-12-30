-- The old scheduler could move a cadence on restart. Prefer its last actual
-- scheduled slot over the original estimate on the first upgrade only.
DO $$
BEGIN
    IF NOT EXISTS (SELECT FROM pg_attribute WHERE attrelid='keepwarm_jobs'::regclass
                   AND attname='next_due' AND NOT attisdropped) THEN
        ALTER TABLE keepwarm_jobs ADD COLUMN next_due timestamptz;
        UPDATE keepwarm_jobs j SET next_due=coalesce(
            (SELECT m.due + make_interval(secs => j.interval_seconds)
             FROM keepwarm_metrics m WHERE m.job_id=j.id AND m.due IS NOT NULL
             AND m.revision >= j.cadence_revision ORDER BY m.due DESC LIMIT 1),
            j.first_expected, now() + make_interval(secs => j.interval_seconds))
        WHERE enabled;
    END IF;
END $$;

ALTER TABLE keepwarm_interruptions
    ADD COLUMN IF NOT EXISTS cause text,
    ADD COLUMN IF NOT EXISTS schedules jsonb;
