// Run only with the disposable cluster provisioned by this test harness.
import { request } from "@playwright/test";
import { execFileSync } from "node:child_process";
import { setTimeout as delay } from "node:timers/promises";
import { provision } from "./server.js";

const app = await provision();
const client = await request.newContext({ignoreHTTPSErrors:true,baseURL:app.url,timeout:240000,
    extraHTTPHeaders:{Authorization:"Bearer " + app.key}});
try {
    await app.stopHost();
    console.log("Loading 100 fixed-interval schedules and 6,048,000 historical observations");
    app.sql(`SET session_replication_role=replica;
        SET synchronous_commit=off;
        SET work_mem='64MB';
        SET maintenance_work_mem='512MB';
        ALTER TABLE keepwarm_notifications DROP CONSTRAINT keepwarm_notifications_event_id_fkey;
        ALTER TABLE keepwarm_metrics DROP CONSTRAINT keepwarm_metrics_pkey;
        DROP INDEX keepwarm_event_time,keepwarm_job_time,keepwarm_health,keepwarm_portal_time;
        INSERT INTO keepwarm_jobs(id,revision,name,description,url,interval_seconds,
            timeout_seconds,enabled,portal)
        SELECT gen_random_uuid(),1,'Job '||n,'Probe','https://fixture.invalid/',10,2,true,'Lab'
        FROM generate_series(1,100) n;
        INSERT INTO keepwarm_maintenance VALUES ('Lab',now()-interval '1 hour',now()+interval '4 hours');
        UPDATE keepwarm_settings SET coverage_start=now()-interval '8 days';
        INSERT INTO keepwarm_metrics(event_id,job_id,revision,event_time,due,started,finished,
            outcome,code,duration_ms,recovery,name,description,method,safe_url,timeout_seconds,portal)
        SELECT lpad(to_hex(row_number() OVER ()),32,'0')::uuid,id,1,t,t-interval '50 ms',
            t-interval '50 ms',t,'success',200,50,false,name,description,'GET',url,2,portal
        FROM generate_series(now()-interval '7 days'+interval '10 seconds',now(),interval '10 seconds') t
        CROSS JOIN keepwarm_jobs;
        ALTER TABLE keepwarm_metrics ADD PRIMARY KEY (event_id);
        ALTER TABLE keepwarm_notifications ADD FOREIGN KEY (event_id)
            REFERENCES keepwarm_metrics(event_id) ON DELETE CASCADE;
        CREATE INDEX keepwarm_event_time ON keepwarm_metrics(event_time,event_id);
        CREATE INDEX keepwarm_job_time ON keepwarm_metrics(job_id,event_time DESC,event_id DESC);
        CREATE INDEX keepwarm_health ON keepwarm_metrics(job_id,outcome,event_time DESC);
        CREATE INDEX keepwarm_portal_time ON keepwarm_metrics(portal,event_time DESC,event_id DESC);
        ANALYZE keepwarm_metrics`);
    console.log("Seed complete",app.sql("SELECT count(*),pg_total_relation_size('keepwarm_metrics') FROM keepwarm_metrics"));
    // Add an extra cleanup backlog.
    app.sql(`INSERT INTO keepwarm_metrics(event_id,job_id,revision,event_time,due,outcome,reason,
        recovery,name,description,method,safe_url,timeout_seconds,portal)
        SELECT gen_random_uuid(),id,1,now()-interval '8 days',now()-interval '8 days','skipped',
        'maintenance',false,name,description,'GET',url,2,portal
        FROM generate_series(1,3000) n CROSS JOIN keepwarm_jobs;
        CREATE TABLE probe_delays(delay_ms double precision, cleanup_pending boolean);
        CREATE FUNCTION probe_delay() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            INSERT INTO probe_delays SELECT extract(epoch FROM clock_timestamp()-NEW.due)*1000,
                EXISTS (SELECT FROM keepwarm_metrics WHERE event_time<now()-interval '7 days 1 hour');
            RETURN NEW;
        END $$;
        CREATE TRIGGER probe AFTER INSERT ON keepwarm_metrics FOR EACH ROW EXECUTE FUNCTION probe_delay();`);
    const start = Date.now();
    await app.start();
    console.log("Startup ms",Date.now()-start);
    const sample = () => process.platform === "win32" ?
        execFileSync("pwsh",["-NoProfile","-Command","(Get-Process -Id "+app.pid()+").WorkingSet64"],
            {encoding:"utf8",windowsHide:true}).trim() : "use system monitor";
    const query = async path => {
        const begin = Date.now();
        const response = await client.get(path);
        if (!response.ok()) throw new Error(path + " returned " + response.status()+" after " + (Date.now()-begin) + " ms");
        const data = await response.json();
        console.log(path,Date.now()-begin,"ms",JSON.stringify(data.totals ?? {count:data.items.length}));
        return data;
    };
    console.log("Working set bytes",sample());
    await query("/api/dashboard?window=1h");
    await query("/api/dashboard?window=7d").catch(err=>console.log(err.message));
    await query("/api/runs");
    console.log("Working set bytes",sample());
    let latest;
    for (let i=0;i<120;i++) {
        await delay(1000);
        const response = await client.get("/api/dashboard?window=1h");
        if (!response.ok()) continue;
        latest = await response.json();
        if (latest.history.lastCleanup && Date.now()-start>25000) break;
    }
    console.log("Cleanup",latest?.history,"final heartbeat age ms",Date.parse(latest.now)-Date.parse(latest.heartbeat));
    console.log("Slot to insert ms by backlog",app.sql(`SELECT cleanup_pending,count(*),
        round(avg(delay_ms)::numeric),round(max(delay_ms)::numeric) FROM probe_delays GROUP BY cleanup_pending`));
    console.log("Working set bytes",sample());
    await query("/api/dashboard?window=7d");
} finally {
    await client.dispose();
    await app.stop();
}
