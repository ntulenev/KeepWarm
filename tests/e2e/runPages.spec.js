import { test, expect } from "./browser.js";
import { provision } from "./server.js";

test("History can reach every run after a burst and export the selected retained job", async ({page}) => {
    const app = await provision();
    try {
        const headers = {Authorization:"Bearer " + app.key};
        const jobs = app.url + "/api/jobs";
        async function create(portal) {
            const response = await page.request.post(jobs,{headers,data:{
                name:"Shop probe",portal,description:"Readiness",url:"https://fixture.invalid/",
                method:"GET",intervalSeconds:600,timeoutSeconds:2,enabled:false
            }});
            expect(response.status()).toBe(201);
            return response.json();
        }
        const seed = (start,count) => app.sql(`INSERT INTO keepwarm_metrics
            (event_id,job_id,revision,event_time,due,finished,outcome,code,duration_ms,reason,
             recovery,name,description,method,safe_url,timeout_seconds,portal)
            SELECT gen_random_uuid(),id,revision,t,t,t,'failure',503,45,'http',false,
                name,description,method,'https://fixture.invalid/',timeout_seconds,portal
            FROM keepwarm_jobs CROSS JOIN (SELECT now() - (n+${start})*interval '1 second' AS t
                FROM generate_series(1,${count}) AS u(n)) d`);
        const old = await create("Archived");
        seed(1800,1);
        const url = jobs + "/" + old.id;
        const match = {...headers,"If-Match":'"1"'};
        const approval = (await (await page.request.delete(url,{headers:match})).json()).confirmation.token;
        expect((await page.request.delete(url,{headers:{...match,"X-Confirmation":approval}})).status()).toBe(204);
        await create("Live");
        seed(900,199);
        await page.goto(app.url);
        await page.getByLabel("Login").fill("operator");
        await page.getByLabel("Password",{exact:true}).fill(app.password);
        const button = name => page.getByRole("button",{name,exact:true});
        await button("Open dashboard").click();
        await button("Close guide").click();
        await page.goto(app.url + "/#history?window=1h");
        const rows = page.locator("button.runrow");
        await expect(rows).toHaveCount(100);
        const select = page.getByLabel("All jobs",{exact:true});
        await expect(select.locator("option",{hasText:"(removed)"})).toHaveText("Shop probe (removed)");
        const csv = button("Export CSV");
        const gate = Promise.withResolvers();
        await page.route("**/api/runs?*window=7d*",async route => {
            await gate.promise;
            await route.continue();
        },{times:1});
        try {
            await Promise.all([page.waitForRequest("**/api/runs?*window=7d*"),button("7d").click()]);
            await expect(csv).toBeDisabled();
        } finally { gate.resolve(); }
        await expect(csv).toBeEnabled();
        const older = button("Load older runs");
        await older.click();
        await expect(rows).toHaveCount(200);
        await expect(page.getByText(/Browsing older runs/)).toBeVisible();
        await rows.last().click();
        await expect(page.locator("dialog")).toBeVisible();
        await page.goBack();
        await expect(page.locator("dialog")).toBeHidden();
        await expect(rows).toHaveCount(200);
        // Insert a delayed observation into the older page without moving the first.
        seed(1080,1);
        await button("Refresh").click();
        await expect(page.getByText(/201 scheduled/).first()).toBeVisible();
        await expect(rows).toHaveCount(100);
        for (const count of [200,201]) {
            await older.click();
            await expect(rows).toHaveCount(count);
        }
        seed(0,120);
        await button("Refresh").click();
        await expect(page.getByText(/321 scheduled/).first()).toBeVisible();
        await expect(rows).toHaveCount(100);
        for (const count of [200,300,321]) {
            await older.click();
            await expect(rows).toHaveCount(count);
        }
        await expect(older).toHaveCount(0);
        const ids = await rows.evaluateAll(items => items.map(r => r.dataset.focus));
        expect(new Set(ids).size).toBe(321);
        await page.getByLabel("Portal filter",{exact:true}).selectOption("Archived");
        await expect(rows).toHaveCount(1);
        await select.selectOption(old.id);
        const [download] = await Promise.all([page.waitForEvent("download"),csv.click()]);
        const query = new URL(download.url()).searchParams;
        expect(query.get("portal")).toBe("Archived");
        expect(query.get("jobId")).toBe(old.id);
        expect(Date.parse(query.get("to")) - Date.parse(query.get("from"))).toBe(7*86400000);
        const stream = await download.createReadStream();
        let data = "";
        for await (const chunk of stream) data += chunk;
        expect(data.trim().split(/\r?\n/)).toHaveLength(2);
        await button("Settings").click();
        await page.getByText("Portal maintenance",{exact:true}).click();
        await expect(page.getByLabel("Maintenance portal").locator("option")).toHaveText(["Live"]);
    } finally { await app.stop(); }
});
