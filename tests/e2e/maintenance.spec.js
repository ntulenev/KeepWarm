import { test, expect } from "./browser.js";
import { provision } from "./server.js";

test("Portal calendar previews, skips, authorizes agents and announces only opted-in times", async ({page,browser}) => {
    page.setDefaultTimeout(12000);
    const app = await provision();
    const visitor = await browser.newPage({ignoreHTTPSErrors:true});
    const api = app.url + "/api/";
    const control = api + "settings/dashboard";
    const path = api + "settings/maintenance";
    const headers = {Authorization:"Bearer " + app.key};
    const reader = {Authorization:"Bearer " + app.reader};
    const portal = "Internal billing";
    const draft = {portal,frequency:"daily",zone:"UTC",localTime:"02:30",durationMinutes:45,enabled:true};
    const mcp = async (name,args,auth=headers) => {
        const response = await page.request.post(app.url+"/mcp",{headers:{...auth,
            Accept:"application/json, text/event-stream"},
            data:{jsonrpc:"2.0",id:1,method:"tools/call",params:{name,arguments:args}}});
        expect(response.status()).toBe(200);
        const body = await response.text();
        const result = JSON.parse(body.split(/\r?\n/).find(line => line.startsWith("data:"))?.slice(5) || body);
        return JSON.parse(result.result.content[0].text);
    };
    const load = async () => (await (await page.request.get(path,{headers:reader})).json()).series[0];
    const visible = async () => (await (await visitor.request.get(app.url+"/public/data")).json()).jobs;
    const button = name => page.getByRole("button",{name,exact:true});
    const settings = async () => {
        await button("Settings").click();
        await page.getByText("Portal maintenance",{exact:true}).click();
        await page.getByText(/^Recurring maintenance/).click();
    };
    try {
        const created = await page.request.post(api+"jobs",{headers,data:{
            name:"Private payments",portal,description:"Private",url:"https://fixture.invalid/",
            method:"GET",enabled:false,intervalSeconds:600,timeoutSeconds:10
        }});
        expect(created.status()).toBe(201);
        const {id} = await created.json();
        expect((await visitor.request.get(path)).status()).toBe(401);
        expect((await page.request.put(path+"/series",{headers:reader,data:draft})).status()).toBe(403);
        expect((await page.request.put(path+"/series",{headers,data:{...draft,announce:true}})).status()).toBe(403);
        expect((await page.request.post(path+"/preview",{headers,data:{...draft,zone:"missing"}})).status()).toBe(400);
        expect((await mcp("maintenance_command",{action:"save",draft},reader)).code).toBe("forbidden");
        expect((await mcp("maintenance_command",{action:"preview",draft})).upcoming).toHaveLength(5);
        expect((await mcp("maintenance_command",{action:"save",draft})).accepted).toBe(true);
        expect((await mcp("maintenance",{portal},reader)).series[0]).toMatchObject({revision:1,enabled:true});
        expect((await page.request.put(path+"/series",{headers,data:draft})).status()).toBe(412);
        await page.goto(app.url);
        await page.getByLabel("Login").fill("operator");
        await page.getByLabel("Password",{exact:true}).fill(app.password);
        await button("Open dashboard").click();
        await expect(page.getByText("Scheduler active")).toBeVisible();
        const {csrf} = await (await page.request.get(api+"session")).json();
        const admin = {"X-CSRF":csrf};
        const {version} = await (await page.request.get(control)).json();
        const data = {published:true,version,jobs:[{id,name:"Checkout",portal:"Payments"}]};
        expect((await page.request.put(control,{headers:admin,data})).ok()).toBe(true);
        expect((await visible())[0].maintenance).toBeNull();
        page.on("dialog",dialog => dialog.accept());
        await page.setViewportSize({width:375,height:760});
        await settings();
        await page.getByRole("combobox",{name:"Repeat",exact:true}).selectOption("weekly");
        const weekday = new Intl.DateTimeFormat("en-US",{weekday:"long",timeZone:"UTC"})
            .format(Date.now()+3*86400000);
        await page.getByLabel(weekday,{exact:true}).check();
        await page.getByLabel("IANA time zone").fill("Europe/Berlin");
        await page.getByLabel("Announce recurring windows").check();
        await button("Preview next five").click();
        await expect(page.locator(".occurrences div")).toHaveCount(5);
        await page.getByLabel("Local start").fill("03:45");
        await expect(button("Save schedule")).toBeDisabled();
        await button("Preview next five").click();
        await expect(button("Save schedule")).toBeEnabled();
        expect(await page.locator(".maintenance-panel").evaluate(p => p.scrollWidth <= p.clientWidth)).toBe(true);
        await button("Save schedule").click();
        await expect.poll(async () => (await load()).revision).toBe(2);
        const saved = await load();
        const jobs = await visible();
        expect(jobs).toHaveLength(1);
        expect(jobs[0].maintenance).toEqual(saved.upcoming[0]);
        for (const hidden of [portal,id,"Europe/Berlin","Private","fixture.invalid","weekly","revision"])
            expect(JSON.stringify(jobs)).not.toContain(hidden);
        await visitor.goto(app.url+"/public");
        await expect(visitor.locator(".maintenance-notice")).toContainText("Checkout");
        await settings();
        await button("Skip next").click();
        await expect.poll(async () => (await load()).revision).toBe(3);
        expect((await visible())[0].maintenance).toEqual(saved.upcoming[1]);
        const skip = {portal,revision:2,start:saved.upcoming[0].starts};
        expect((await mcp("maintenance_command",{action:"skip",skip})).code).toBe("stale");
        await button("Settings").click();
        await page.getByText("Portal maintenance",{exact:true}).click();
        await page.getByText("Schedule a one-off window").click();
        const today = new Date();
        const stamp = hours => new Date(+today+hours*3600000).toISOString().slice(0,16);
        await page.getByLabel("Start (UTC)",{exact:true}).fill(stamp(1));
        await page.getByLabel("End (UTC)",{exact:true}).fill(stamp(2));
        await page.getByLabel("Announce one-off window").check();
        await button("Schedule window").click();
        await expect.poll(async () => (await visible())[0].maintenance.starts.slice(0,16)).toBe(stamp(1));
        await app.start();
        const reloaded = await load();
        expect(reloaded.skipped).toBe(saved.upcoming[0].starts);
        expect(reloaded.upcoming[0]).toEqual(saved.upcoming[1]);
        expect((await visible())[0].maintenance.starts.slice(0,16)).toBe(stamp(1));
        expect(app.sql("SELECT count(*) FROM keepwarm_changes WHERE action='maintenance'")).toBe("4");
        expect((await page.request.put(path+"/series",{headers,data:{...draft,revision:3,enabled:false}})).status()).toBe(204);
        expect((await load()).enabled).toBe(false);
    } finally {
        await visitor.close();
        await app.stop();
    }
});

test("Empty portals keep manageable calendars and warn the next job", async ({page}) => {
    const app = await provision();
    const headers = {Authorization:"Bearer " + app.key};
    const api = app.url + "/api/";
    const calendar = api + "settings/maintenance";
    const portal = "Shop";
    const button = name => page.getByRole("button",{name,exact:true});
    const read = async () => (await page.request.get(calendar,{headers})).json();
    try {
        const job = {name:"Original",portal,description:"Sample",method:"GET",enabled:false,
            url:"https://fixture.invalid/",intervalSeconds:600,timeoutSeconds:10};
        const {id} = await (await page.request.post(api+"jobs",{headers,data:job})).json();
        const rule = {portal,enabled:true,frequency:"daily",zone:"UTC",localTime:"12:00",durationMinutes:60};
        expect((await page.request.put(calendar+"/series",{headers,data:rule})).status()).toBe(204);
        await page.goto(app.url);
        await page.getByLabel("Login").fill("operator");
        await page.getByLabel("Password",{exact:true}).fill(app.password);
        await button("Open dashboard").click();
        await expect(page.getByText("Scheduler active")).toBeVisible();
        const {csrf} = await (await page.request.get(api+"session")).json();
        expect((await page.request.put(calendar,{headers:{"X-CSRF":csrf},data:{portal,durationMinutes:30}}))
            .status()).toBe(204);
        const path = api+"jobs/"+id;
        const revision = {...headers,"If-Match":'"1"'};
        const {confirmation} = await (await page.request.delete(path,{headers:revision})).json();
        expect((await page.request.delete(path,{headers:{...revision,"X-Confirmation":confirmation.token}}))
            .status()).toBe(204);
        await app.start();
        await page.goto(app.url);
        await page.getByLabel("Login").fill("operator");
        await page.getByLabel("Password",{exact:true}).fill(app.password);
        await button("Open dashboard").click();
        if (await button("Close guide").isVisible()) await button("Close guide").click();
        await page.getByText("Add your first job").click();
        await page.getByLabel("Name",{exact:true}).fill("Replacement");
        await page.locator("form.editor input[name=portal]").fill(portal);
        await page.getByLabel("Description").fill(job.description);
        await page.getByLabel("Request URL").fill(job.url);
        await button("Preview schedule").click();
        await expect(page.locator("form.editor output")).toContainText("inherits maintenance from Shop");
        const warning = page.waitForEvent("dialog");
        const save = button("Save paused").click();
        const prompt = await warning;
        expect(prompt.message()).toContain("inherits maintenance from Shop");
        await prompt.dismiss();
        await save;
        await page.keyboard.press("Escape");
        page.on("dialog",dialog => dialog.accept());
        await button("Settings").click();
        await page.getByText("Portal maintenance",{exact:true}).click();
        await expect(page.getByLabel("Maintenance portal")).toContainText("Shop · No jobs");
        await button("Disable schedule").click();
        await expect.poll(async () => (await read()).series[0].enabled).toBe(false);
        await button("Settings").click();
        await page.getByText("Portal maintenance",{exact:true}).click();
        await button("End maintenance").click();
        await expect.poll(async () => (await read()).windows).toHaveLength(0);
        expect(await (await page.request.get(api+"jobs",{headers})).json()).toEqual([]);
    } finally { await app.stop(); }
});
