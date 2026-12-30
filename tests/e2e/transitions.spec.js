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
        const changed = await add(draft("Changed"));
        const older = await add(draft("Older"));
        const seed = (job,offset,outcome,manual=false) => {
            const result = {
                skipped:"NULL,NULL,'skipped',NULL,NULL,'capacity'",
                success:"t,t,'success',200,0,NULL",
                failure:"t,t,'failure',503,0,'http'"
            };
            app.sql(`INSERT INTO keepwarm_metrics(event_id,job_id,revision,event_time,due,started,finished,
                outcome,code,duration_ms,reason,recovery,name,description,method,safe_url,timeout_seconds,portal)
                SELECT gen_random_uuid(),id,revision,t,${manual?"NULL":"t"},${result[outcome]},false,
                    name,description,method,url,timeout_seconds,portal
                FROM keepwarm_jobs CROSS JOIN (SELECT now()- interval '${offset} seconds' AS t) d
                WHERE id='${job}'`);
        };
        for (const n of [1830,1230,630]) seed(failed,n,"failure");
        seed(failed,30,"skipped");
        seed(failed,10,"success",true);
        seed(slow,1800,"success");
        seed(paused,3600,"success");
        app.sql("UPDATE keepwarm_settings SET metrics_retention_days=30,coverage_start=now()-interval '31 days'");
        // Open the incident before the selected seven-day window.
        app.sql("UPDATE keepwarm_settings SET alerts_enabled=true,failure_threshold=1");
        seed(older,8*86400,"failure");
        seed(changed,300,"failure");
        const match = {...headers,"If-Match":'"1"'};
        expect((await page.request.put(api+"jobs/"+slow,{headers:match,data:draft("Slow")})).ok()).toBeTruthy();
        expect((await page.request.post(api+"jobs/"+paused+"/resume",{headers:match})).ok()).toBeTruthy();
        const replacement = {...draft("Changed"),url:"https://replacement.invalid/ready"};
        expect((await page.request.put(api+"jobs/"+changed,{headers:match,data:replacement})).ok()).toBeTruthy();
        await app.start();
        const summary = async query => (await page.request.get(api+"dashboard?jobId="+changed+query,{headers})).json();
        expect((await summary("")).totals.failed).toBe(1);
        expect((await summary("&comparable=true")).totals.failed).toBe(0);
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
        await expect(page.locator(".attention-row").filter({hasText:"Failed"})).toContainText("Unexpected HTTP status · Worker pool full");
        if (await button("Close guide").isVisible()) await button("Close guide").click();
        const {csrf} = await (await page.request.get(api+"session")).json();
        const duplicate = await page.request.post(api+"jobs/preview",{
            headers:{"X-CSRF":csrf},data:{ids:[],draft:replacement}
        });
        expect(duplicate.status()).toBe(400);
        await page.route("**/api/settings/alerts",async route => {
            const response = await route.fetch();
            const rules = await response.json();
            expect(rules.missed).toBe(false);
            await route.fulfill({response,json:{...rules,configured:true,channels:["webhook","smtp"]}});
        },{times:1});
        const sends = [];
        await page.route("**/api/settings/notifications/test",async route => {
            sends.push(route.request().postDataJSON());
            await route.fulfill({json:{channel:"smtp",outcome:"unknown"}});
        });
        await button("Settings").click();
        const alerts = page.getByText("Failure and recovery alerts",{exact:true});
        await expect(button("Send test")).toBeHidden();
        await alerts.click();
        await expect(page.locator(".alert-timing")).toContainText("0 to 10 min");
        const failures = page.getByLabel("Consecutive failures",{exact:true});
        await failures.fill("3");
        await expect(page.locator(".alert-timing")).toContainText("20 min to 30 min");
        await alerts.click();
        await alerts.press("Enter");
        await expect(failures).toHaveValue("3");
        await page.getByLabel("Weekly summary",{exact:false}).check();
        await expect(page.locator(".alert-rule .retention-note")).toBeHidden();
        await expect(button("Send test")).toBeDisabled();
        await page.getByLabel("Notification channel").selectOption("smtp");
        page.once("dialog", dialog => dialog.dismiss());
        await button("Send test").click();
        expect(sends).toHaveLength(0);
        page.once("dialog", dialog => dialog.accept());
        await button("Send test").click();
        await expect(page.locator("dialog")).toContainText("SMTP · unknown");
        expect(sends).toEqual([{channel:"smtp",confirmed:true}]);
        await button("Close").click();
        await button("Incidents").click();
        await expect(page.locator("dialog")).toContainText("Superseded · Target or check criteria changed");
        await expect(page.locator(".active-incidents")).toContainText("Older / Older");
        await expect(page.locator(".active-incidents")).toContainText("Awaiting recovery");
        await button("Opening run").click();
        await expect(page.locator("dialog[data-guide=run]")).toBeVisible();
        await button("Close").click();
        await expect(page.locator("dialog")).toBeHidden();
        await button("Abandoned").click();
        let prompt;
        page.once("dialog", async dialog => {
            prompt = dialog.message();
            await dialog.dismiss();
        });
        await button("Resume").click();
        await expect.poll(() => prompt).toContain("workers free now");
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
        const preview = page.waitForResponse("**/api/jobs/preview");
        try {
            await page.keyboard.press("Escape");
            await expect(page.locator(".editor")).toHaveCount(0);
        } finally { gate.resolve(); }
        await (await preview).finished();
        await page.waitForLoadState("networkidle");
        const saved = await (await page.request.get(api+"jobs/"+abandoned,{headers})).json();
        expect(saved).toMatchObject({revision:1,enabled:false});
        await page.goto(app.url + "/#dashboard?window=7d");
        await button("Scheduled runs for Older").click();
        await expect(page.locator("button.runrow")).toHaveCount(1);
        await expect(page.getByLabel("All jobs",{exact:true})).toHaveValue(older);
    } finally { await app.stop(); }
});
