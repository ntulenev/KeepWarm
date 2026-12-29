import { test, expect } from "./browser.js";
import { provision } from "./server.js";

test("A skipped slot preserves failures and a changed schedule gets a new deadline", async ({page}) => {
    const app = await provision();
    try {
        const headers = {Authorization:"Bearer " + app.key};
        const api = app.url + "/api/";
        const draft = (name,intervalSeconds=600,enabled=true) => ({name,description:"Synthetic probe",
            portal:name,url:"https://fixture.invalid/ready",method:"GET",intervalSeconds,timeoutSeconds:10,enabled});
        const add = async data => {
            const response = await page.request.post(api + "jobs",{headers,data});
            expect(response.status()).toBe(201);
            return (await response.json()).id;
        };
        const failed = await add(draft("Failed"));
        const slow = await add(draft("Slow",3600));
        const paused = await add(draft("Paused",600,false));
        const abandoned = await add(draft("Abandoned",600,false));
        const seed=(job,offset,outcome,manual=false)=>app.sql(`INSERT INTO keepwarm_metrics(event_id,job_id,revision,event_time,due,started,finished,outcome,code,duration_ms,reason,recovery,name,description,method,safe_url,timeout_seconds,portal)
    SELECT gen_random_uuid(),id,revision,t,${manual?"NULL":"t"},${outcome==="skipped"?"NULL,NULL,'skipped',NULL,NULL,'capacity'":outcome==="success"?"t,t,'success',200,0,NULL":"t,t,'failure',503,0,'http'"},false,name,description,method,url,timeout_seconds,portal
    FROM keepwarm_jobs CROSS JOIN (SELECT now()- interval '${offset} seconds' AS t) d WHERE id='${job}'`);
        for (const n of [1830,1230,630]) seed(failed,n,"failure");
        seed(failed,30,"skipped");
        seed(failed,10,"success",true);
        seed(slow,1800,"success");
        seed(paused,3600,"success");
        const match = {...headers,"If-Match":'"1"'};
        expect((await page.request.put(api+"jobs/"+slow,{headers:match,data:draft("Slow")})).ok()).toBeTruthy();
        expect((await page.request.post(api+"jobs/"+paused+"/resume",{headers:match})).ok()).toBeTruthy();
        await app.start();
        const report = await (await page.request.get(api+"warming",{headers})).json();
        const warming = id => report.jobs.find(j => j.id === id);
        expect(warming(failed)).toMatchObject({attention:true,reason:"capacity",attemptReason:"http",missed:1});
        for (const id of [slow,paused]) {
            expect(warming(id)).toMatchObject({attention:false,reason:"waiting",missed:0});
            expect(warming(id).lastSuccess).toBeTruthy();
        }
        await page.goto(app.url);
        await page.getByLabel("Login").fill("operator");
        await page.getByLabel("Password",{exact:true}).fill(app.password);
        const button = name => page.getByRole("button",{name,exact:true});
        await button("Open dashboard").click();
        await expect(page.locator(".attention-row")).toContainText("Unexpected HTTP status · Worker pool full");
        if (await button("Close guide").isVisible()) await button("Close guide").click();
        await button("Abandoned").click();
        await button("Edit").click();
        const gate = Promise.withResolvers(), pending = Promise.withResolvers();
        await page.route("**/api/jobs/preview",async route => {
            const response = await route.fetch();
            pending.resolve();
            await gate.promise;
            await route.fulfill({response});
        },{times:1});
        await button("Save and enable").click();
        await pending.promise;
        try {
            await page.keyboard.press("Escape");
            await expect(page.locator(".editor")).toHaveCount(0);
        } finally { gate.resolve(); }
        await page.waitForLoadState("networkidle");
        const saved = await (await page.request.get(api+"jobs/"+abandoned,{headers})).json();
        expect(saved).toMatchObject({revision:1,enabled:false});
    } finally { await app.stop(); }
});
