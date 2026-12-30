ALTER TABLE keepwarm_settings ADD COLUMN IF NOT EXISTS publication_version bigint;
CREATE TABLE IF NOT EXISTS keepwarm_dashboard_jobs (
    job_id uuid PRIMARY KEY REFERENCES keepwarm_jobs(id) ON DELETE CASCADE,
    public_name text NOT NULL,
    public_portal text NOT NULL
);

-- A null version identifies the first upgrade, even when the approved selection is empty.
DO $$
DECLARE
    item record;
    label text;
    suffix integer;
BEGIN
    IF EXISTS (SELECT FROM keepwarm_settings WHERE publication_version IS NULL AND dashboard_published) THEN
        FOR item IN
            SELECT id,
                CASE WHEN name ~* '://|www[.]|[[:cntrl:]]' THEN 'Private job' ELSE name END AS title,
                CASE WHEN portal ~* '://|www[.]|[[:cntrl:]]' THEN 'Private portal' ELSE portal END AS group_name
            FROM keepwarm_jobs ORDER BY id
        LOOP
            label := item.title;
            suffix := 1;
            WHILE EXISTS (SELECT FROM keepwarm_dashboard_jobs WHERE lower(public_name)=lower(label)
                AND lower(public_portal)=lower(item.group_name)) LOOP
                suffix := suffix + 1;
                label := 'Private job ' || suffix;
            END LOOP;
            INSERT INTO keepwarm_dashboard_jobs VALUES (item.id,label,item.group_name);
        END LOOP;
    END IF;
    UPDATE keepwarm_settings SET publication_version=1 WHERE publication_version IS NULL;
END $$;

ALTER TABLE keepwarm_settings ALTER COLUMN publication_version SET DEFAULT 1,
    ALTER COLUMN publication_version SET NOT NULL;
