import { test, expect } from "./browser.js";
import { provision } from "./server.js";

test("Scheduled misses remain visible to a reader after a successful manual check", async ({page}) => {
    const app = await provision();
    try {
        const headers = {Authorization:"Bearer " + app.key};
        const reader = {Authorization:"Bearer " + app.reader};
        const api = app.url + "/api/";
        const result = await page.request.post(api + "jobs",{headers,data:{
            name:"Storefront",portal:"Shop",description:"Readiness",url:"https://fixture.invalid/?private=hidden",
            method:"GET",intervalSeconds:600,timeoutSeconds:2,enabled:true
        }});
        expect(result.status()).toBe(201);
        const {id} = await result.json();
        app.sql(`INSERT INTO keepwarm_metrics(event_id,job_id,revision,event_time,due,started,finished,
            outcome,code,duration_ms,reason,recovery,name,description,method,safe_url,timeout_seconds,portal)
            SELECT gen_random_uuid(),id,revision,t,t,NULL,NULL,'skipped',NULL,NULL,'capacity',false,
                name,description,method,'https://fixture.invalid/',timeout_seconds,portal
            FROM keepwarm_jobs CROSS JOIN (SELECT now() - (n*600+120)*interval '1 second' AS t
                FROM generate_series(0,3) AS u(n)) d;
            INSERT INTO keepwarm_metrics(event_id,job_id,revision,event_time,started,finished,
            outcome,code,duration_ms,recovery,name,description,method,safe_url,timeout_seconds,portal)
            SELECT gen_random_uuid(),id,revision,now(),now(),now(),'success',200,0,false,
                name,description,method,'https://fixture.invalid/',timeout_seconds,portal FROM keepwarm_jobs`);
        const dashboard = await (await page.request.get(api + "dashboard",{headers:reader})).json();
        expect(dashboard.totals).toMatchObject({rate:100,manual:1,scheduled:0});
        const expected = dashboard.warming;
        expect(expected.slots).toEqual({attempted:0,succeeded:0,eligible:4,missed:4,successRate:0,executionRate:0});
        expect(expected.jobs[0]).toMatchObject({id,attention:true,state:"overdue",reason:"capacity",
            missed:4,lastAttempt:null,lastSuccess:null});
        expect(expected.portals).toEqual([{name:"Shop",attention:1}]);
        await page.goto(app.url);
        await page.getByLabel("Login").fill("observer");
        await page.getByLabel("Password",{exact:true}).fill(app.password);
        const button = name => page.getByRole("button",{name,exact:true});
        await button("Open dashboard").click();
        await expect(page.locator(".warming")).toContainText("Passed 0/4 · 0.0%");
        if (await button("Close guide").isVisible()) await button("Close guide").click();
        await expect(page.locator(".attention-title")).toContainText("Shop · 1");
        await expect(page.locator(".attention-row")).toContainText("Worker pool full · 4 missed");
        await expect(page.locator(".jobrow .signal")).toHaveText("Overdue");
        await page.locator(".marks button").last().click();
        await expect(page.locator("dialog")).toBeVisible();
        await button("Close").click();
        await button("Actions for Storefront").click();
        await expect(page.locator("dialog")).toContainText("No recorded success");
        await page.locator(".trend button").first().click();
        await expect(page.locator("dialog[data-guide=run]")).toBeVisible();
        await page.goBack();
        await expect(page.locator("dialog[data-guide=job]")).toBeVisible();
        await button("Close").click();
        await button("Portal report").click();
        await expect(page.locator("dialog")).toContainText("4 skipped");
        await button("Close").click();
        await page.locator(".plot button[title*='1 skipped']").first().click();
        await expect(page.locator("button.runrow")).toHaveCount(1);
        await page.getByRole("link",{name:"Dashboard",exact:true}).click();
        await expect(page.locator(".attention-row")).toBeVisible();
        await button("Custom").click();
        await button("Apply range").click();
        await expect(page).toHaveURL(/from=/);
        await page.setViewportSize({width:390,height:844});
        await expect.poll(() => page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
        await button("Scheduled runs for Storefront").click();
        await expect(page.locator("button.runrow")).toHaveCount(4);
        await expect(page.getByLabel("Any trigger")).toHaveValue("scheduled");
        await expect(page.getByLabel("All jobs",{exact:true})).toHaveValue(id);
        expect(page.url()).not.toContain("from=");
        await button("Clear filters").click();
        await expect(page.locator("button.runrow")).toHaveCount(5);
    } finally { await app.stop(); }
});
