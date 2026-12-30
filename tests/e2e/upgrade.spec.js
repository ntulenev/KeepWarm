import { test, expect } from "@playwright/test";
import { provision } from "./server.js";

test("Upgrade, restore and readiness recover with the database", async ({page}) => {
    test.setTimeout(300000);
    const app = await provision({legacy:true});
    try {
        const ready = async () => (await page.request.get(app.url + "/ready")).status();
        const headers = {Authorization:"Bearer " + app.reader};
        const jobs = async () => (await page.request.get(app.url + "/api/jobs",{headers})).json();
        await expect.poll(ready,{timeout:15000}).toBe(200);
        const upgraded = await jobs();
        expect(upgraded).toHaveLength(2);
        expect(upgraded.map(j=>j.id).sort()).toEqual(app.originalIds);
        expect(upgraded.find(j=>j.name==="Reports")).toMatchObject({revision:9,enabled:true,portal:"Ungrouped"});
        expect(upgraded.find(j=>j.name==="Portal")).toMatchObject({revision:4,enabled:false,portal:"Ungrouped"});
        // Older versions could persist a clock correction during an attempt.
        app.sql(`INSERT INTO keepwarm_metrics(event_id,job_id,revision,event_time,started,finished,
            outcome,code,duration_ms,recovery,name,description,method,safe_url,timeout_seconds,portal)
            SELECT gen_random_uuid(),id,revision,now()-interval '2 seconds',now()-interval '1 second',
            now()-interval '2 seconds','success',200,75,false,name,description,method,
            'https://fixture.invalid/',timeout_seconds,portal FROM keepwarm_jobs WHERE name='Portal'`);
        await app.restore();
        await expect.poll(ready).toBe(200);
        const history = await page.request.get(app.url + "/api/runs",{headers});
        expect(history.status()).toBe(200);
        const [run] = (await history.json()).items;
        expect(run).toMatchObject({name:"Portal",start:null,outcome:"success",durationMs:75});
        expect(run.finish).toBe(run.time);
        expect(app.sql("SELECT count(*) FROM keepwarm_metrics WHERE started>finished")).toBe("1");
        const restored = await jobs();
        for (const j of upgraded) expect(restored.find(r=>r.id===j.id)).toMatchObject({
            name:j.name,enabled:j.enabled,revision:j.revision
        });
        app.pauseDatabase();
        await expect.poll(ready,{timeout:10000}).toBe(503);
        app.resumeDatabase();
        await expect.poll(ready,{timeout:30000}).toBe(200);
    } finally { await app.stop(); }
});
