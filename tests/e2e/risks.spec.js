import { test, expect } from "./browser.js";
import { provision } from "./server.js";

async function checkThresholdLayout(page) {
    const section = page.locator(".risk-settings");
    await expect(section.getByRole("spinbutton")).toHaveCount(3);
    for (const width of [1440,390,320]) {
        await page.setViewportSize({width,height:844});
        const layout = await section.evaluate(panel => {
            const rows = [...panel.querySelectorAll("small,label,button")].map(el => el.getBoundingClientRect());
            const fields = [...panel.querySelectorAll("input")].map(input => {
                const caption = document.createRange();
                caption.selectNodeContents(input.labels[0].firstChild);
                const text = caption.getBoundingClientRect();
                const box = input.getBoundingClientRect();
                return {left:box.left, gap:Math.max(box.left - text.right,box.top - text.bottom)};
            });
            return {
                separateRows:rows.slice(1).every((row,i) => row.top >= rows[i].bottom + 6),
                clearLabels:fields.every(field => field.gap >= 6),
                aligned:fields.every(field => field.left === fields[0].left),
                fits:panel.scrollWidth <= panel.clientWidth
            };
        });
        expect(layout,`Risk settings at ${width}px`).toEqual({
            separateRows:true,clearLabels:true,aligned:true,fits:true
        });
    }
}

test("Private risk warnings use retained history and audited settings across restarts", async ({page}) => {
    const app = await provision();
    const api = app.url + "/api/";
    const control = api + "settings/risks";
    const button = name => page.getByRole("button",{name,exact:true});
    const headers = {Authorization:"Bearer " + app.key};
    const reader = {Authorization:"Bearer " + app.reader};
    const login = async name => {
        await page.goto(app.url);
        await page.getByLabel("Login").fill(name);
        await page.getByLabel("Password",{exact:true}).fill(app.password);
        await button("Open dashboard").click();
        await expect(page.locator(".risks")).toBeVisible();
        if (await button("Close guide").isVisible()) await button("Close guide").click();
        return {"X-CSRF":(await (await page.request.get(api + "session")).json()).csrf};
    };
    try {
        expect((await page.request.get(control,{headers:reader})).status()).toBe(403);
        const created = await page.request.post(api + "jobs",{headers,data:{
            name:"Storefront",portal:"Shop",description:"Readiness",url:"https://fixture.invalid/?private=hidden",
            method:"GET",intervalSeconds:600,timeoutSeconds:4,enabled:true
        }});
        expect(created.status()).toBe(201);
        app.sql(`INSERT INTO keepwarm_metrics(event_id,job_id,revision,event_time,due,started,finished,
            outcome,code,duration_ms,recovery,name,description,method,safe_url,timeout_seconds,portal,certificate_expires)
            SELECT gen_random_uuid(),id,revision,t,t,t,t,'success',200,CASE WHEN n <= 2 THEN 700 ELSE 100 END,
                false,name,description,method,'https://fixture.invalid/',timeout_seconds,portal,now()+interval '8 days'
            FROM keepwarm_jobs CROSS JOIN (SELECT now() - n*interval '10 minutes' AS t,n
                FROM generate_series(1,12) AS u(n)) d`);
        const csrf = await login("operator");
        const policy = await (await page.request.get(control)).json();
        expect(policy).toEqual({revision:1,warningDays:30,criticalDays:7,slowChecks:3});
        expect((await page.request.put(control,{headers,data:policy})).status()).toBe(403);
        expect((await page.request.put(control,{headers:csrf,data:{...policy,warningDays:4}})).status()).toBe(400);
        const row = page.locator(".risk-row");
        await expect(row).toContainText("TLS certificate expires in 8 days");
        await expect(row).not.toContainText("Slower than usual");
        await row.getByRole("button").click();
        await expect(page.locator("dialog")).toContainText("TLS expiry UTC");
        await expect(page.locator("dialog")).toContainText("Earlier median");
        await button("Close").click();
        await page.route("**/api/settings/alerts",async route => {
            const response = await route.fetch();
            const rules = await response.json();
            expect(rules.intervals).toEqual([600]);
            expect(rules.certificates).toBe(false);
            await route.fulfill({response,json:{...rules,intervals:[600,900],weekly:true,configured:true}});
        },{times:1});
        await button("Settings").click();
        const retention = page.getByLabel("Retention in days");
        await expect(page.locator("p.retention-note")).toBeVisible();
        await retention.fill("8");
        await expect(page.locator("p.retention-note")).toBeHidden();
        const alerts = page.getByText("Failure and recovery alerts",{exact:true});
        await alerts.click();
        const tls = page.getByLabel("Notify when TLS certificates approach expiry");
        await expect(tls).not.toBeChecked();
        await tls.check();
        await page.setViewportSize({width:320,height:844});
        await page.getByLabel("Preview job interval").selectOption("900");
        await expect(page.locator(".alert-timing")).toContainText("30 min to 45 min");
        expect(await page.locator(".alert-rule").evaluate(el => el.scrollWidth <= el.clientWidth)).toBe(true);
        await page.setViewportSize({width:1440,height:900});
        await expect(page.locator(".alert-rule .retention-note")).toContainText("8 days");
        await page.getByLabel("Weekly summary",{exact:false}).uncheck();
        await expect(page.locator(".alert-rule .retention-note")).toBeHidden();
        const saved = page.waitForRequest(req => req.method()==="PUT" && req.url()===api+"settings/alerts");
        await button("Save alerts").click();
        expect((await saved).postDataJSON().certificates).toBe(true);
        // Only the UI fixture has a channel. The actual host must refuse this change.
        await expect(page.locator(".alert-rule p")).not.toContainText("queued");
        expect((await (await page.request.get(api+"settings/alerts")).json()).certificates).toBe(false);
        await alerts.click();
        await page.getByText("Upcoming risks",{exact:true}).click();
        await checkThresholdLayout(page);
        const urgent = page.getByLabel("TLS urgent (days)");
        await urgent.fill("30");
        await button("Save risk thresholds").click();
        await expect(page.locator(".risk-settings [role=alert]")).toHaveText(
            "Set the urgent window below the warning window.");
        await urgent.fill("9");
        await page.getByLabel("Consecutive slow checks").fill("2");
        await button("Save risk thresholds").click();
        await expect(page.locator("dialog")).not.toBeVisible();
        expect((await page.request.put(control,{headers:csrf,data:policy})).status()).toBe(412);
        expect(app.sql("SELECT count(*) FROM keepwarm_changes WHERE action='risks'")).toBe("1");
        app.sql(`INSERT INTO keepwarm_tls_events(delivery_key,kind,event_time,job_id,name,portal)
            SELECT 'ticket','tls_urgent',now(),id,name,portal FROM keepwarm_jobs;
            INSERT INTO keepwarm_receipts(delivery_key,kind,event_time,channel,outcome)
            VALUES ('ticket','tls_urgent',now(),'webhook','accepted');`);
        await app.start();
        const observer = await login("observer");
        expect((await page.request.put(control,{headers:observer,data:policy})).status()).toBe(403);
        await button("Incidents").click();
        await expect(page.locator(".incidents")).toContainText("Urgent TLS expiry · Shop / Storefront");
        await expect(page.locator(".incidents .provider")).toContainText("accepted");
        await expect(button("View run")).toHaveCount(0);
        await button("View certificate").click();
        await expect(page.locator("dialog[data-guide=job]")).toContainText("TLS expiry UTC");
        await button("Close").click();
        await expect(row).toContainText("Urgent");
        await expect(row).toContainText("Slower than usual · 2 consecutive checks");
        await page.setViewportSize({width:390,height:844});
        expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(390);
        app.sql(`UPDATE keepwarm_metrics SET duration_ms=CASE WHEN due=(SELECT max(due) FROM keepwarm_metrics)
            THEN 1500 ELSE 100 END, certificate_expires=now()+interval '80 days'`);
        await button("Refresh").click();
        await expect(row).toContainText("Possible cold start");
        await expect(row).not.toContainText("certificate expires");
        const report = await (await page.request.get(api+"warming",{headers:reader})).json();
        expect(report.jobs[0].risk).toMatchObject({possibleColdStart:true,degraded:false,baselineMs:100});
        expect(JSON.stringify(report)).not.toContain("fixture.invalid");
        expect(report.slots.successRate).toBe(100);
        const mcp = await page.request.post(app.url+"/mcp",{headers:{...reader,
            Accept:"application/json, text/event-stream"},
            data:{jsonrpc:"2.0",id:1,method:"tools/call",params:{name:"warming_status",arguments:{}}}});
        expect(mcp.status()).toBe(200);
        const body = await mcp.text();
        const result = JSON.parse(body.split(/\r?\n/).find(line => line.startsWith("data:"))?.slice(5) || body);
        expect(JSON.parse(result.result.content[0].text).jobs[0].risk).toEqual(report.jobs[0].risk);
    } finally { await app.stop(); }
});
