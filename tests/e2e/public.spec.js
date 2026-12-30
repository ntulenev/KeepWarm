import { test, expect } from "./browser.js";
import { provision } from "./server.js";

test("Publishing shares only scheduled health and disabling revokes the anonymous page", async ({page,browser}) => {
    const app = await provision();
    const visitor = await browser.newPage({ignoreHTTPSErrors:true,viewport:{width:375,height:760}});
    const url = app.url + "/public";
    const control = app.url + "/api/settings/dashboard";
    const login = async loginName => {
        await page.goto(app.url);
        await page.getByLabel("Login").fill(loginName);
        await page.getByLabel("Password",{exact:true}).fill(app.password);
        await page.getByRole("button",{name:"Open dashboard"}).click();
        await expect(page.getByText("Scheduler active")).toBeVisible();
        const {csrf} = await (await page.request.get(app.url+"/api/session")).json();
        return {"X-CSRF":csrf};
    };
    try {
        expect((await visitor.request.get(url)).status()).toBe(404);
        expect((await visitor.request.get(url+"/data")).status()).toBe(404);
        const headers = {Authorization:"Bearer " + app.key};
        const data = {published:true};
        expect((await page.request.put(control,{headers,data})).status()).toBe(403);
        const created = await page.request.post(app.url+"/api/jobs",{headers,data:{
            name:"Checkout <main>",portal:"Storefront",description:"Internal details",
            url:"https://private.example.test/secret?token=redacted",method:"GET",enabled:false,
            intervalSeconds:600,timeoutSeconds:10
        }});
        expect(created.status()).toBe(201);
        const job = await created.json();
        app.sql(`INSERT INTO keepwarm_metrics (event_id,job_id,revision,event_time,due,finished,
            outcome,code,duration_ms,recovery,name,description,method,safe_url,timeout_seconds,portal)
            SELECT gen_random_uuid(),id,revision,t,CASE WHEN n<>4 THEN t END,t,
                CASE WHEN n=1 THEN 'failure' ELSE 'success' END,CASE WHEN n=1 THEN 503 ELSE 200 END,
                50,false,name,description,method,split_part(url,'?',1),timeout_seconds,portal
            FROM keepwarm_jobs CROSS JOIN generate_series(1,4) n
            CROSS JOIN LATERAL (SELECT now()-n*interval '25 minutes' AS t) d`);
        app.sql("UPDATE keepwarm_metrics SET certificate_expires=now()+interval '3 days'");
        expect((await page.request.post(control+"/preview",{headers,data})).status()).toBe(403);
        const observer = await login("observer");
        expect((await page.request.post(control+"/preview",{headers:observer,data})).status()).toBe(403);
        expect((await page.request.put(control,{headers:observer,data})).status()).toBe(403);
        await page.context().clearCookies();
        await login("operator");
        await page.getByRole("button",{name:"Settings"}).click();
        const publish = page.getByLabel("Publish dashboard");
        await expect(publish).not.toBeChecked();
        await publish.click();
        await expect(publish).not.toBeChecked();
        const all = page.getByLabel("Select all in Storefront");
        await expect(all).not.toBeChecked();
        await expect(page.getByRole("button",{name:"Preview dashboard"})).toBeDisabled();
        await all.check();
        await page.getByRole("textbox",{name:"Public name",exact:true}).fill("Card payments");
        await page.getByRole("textbox",{name:"Public portal",exact:true}).fill("Store");
        await page.getByRole("button",{name:"Preview dashboard"}).click();
        const preview = page.getByRole("dialog",{name:"Visitor preview"});
        await expect(preview.getByText("Card payments")).toBeVisible();
        await expect(preview.getByText("Store",{exact:true})).toBeVisible();
        await expect(preview.locator(".hours span")).toHaveCount(24);
        await expect(preview.getByText("66.67%")).toBeVisible();
        expect((await visitor.request.get(url+"/data")).status()).toBe(404);
        await preview.getByRole("button",{name:"Back to selection"}).click();
        await expect(page.locator("dialog.public-preview")).toHaveCount(0);
        await page.setViewportSize({width:375,height:760});
        await publish.click();
        await expect(preview.getByText("66.67%")).toBeVisible();
        expect(await preview.evaluate(d => d.scrollWidth <= d.clientWidth)).toBe(true);
        await preview.getByRole("button",{name:"Publish now"}).click();
        await expect(page.getByRole("link",{name:/Open public dashboard/})).toHaveAttribute("href","/public");

        const added = await page.request.post(app.url+"/api/jobs",{headers,data:{
            name:"New private job",portal:"Storefront",description:"Internal",
            url:"https://other.example.test/",method:"GET",enabled:false,intervalSeconds:600,timeoutSeconds:10
        }});
        expect(added.status()).toBe(201);
        await app.start();
        const response = await visitor.request.get(url+"/data?jobId="+job.id);
        expect(response.status()).toBe(200);
        expect(response.headers()["cache-control"]).toContain("no-store");
        const report = await response.json();
        expect(Object.keys(report).sort()).toEqual(["asOf","incompleteHours","jobs"]);
        expect(report.incompleteHours).toHaveLength(24);
        expect(report.incompleteHours[0]).toBe(true);
        expect(report.jobs).toEqual([{name:"Card payments",portal:"Store",status:"paused",
            uptime:66.67,maintenance:null,chart:[...Array(22).fill(null),100,50]}]);
        for (const hidden of [job.id,"Checkout","Storefront","private job","example.test","token","Internal details","secret","GET","503","certificate","risk","baselineMs"]) {
            expect(JSON.stringify(report.jobs)).not.toContain(hidden);
        }
        for (const route of ["dashboard","jobs","runs","configuration","settings/dashboard","changes"]) {
            expect((await visitor.request.get(app.url+"/api/"+route)).status()).toBe(401);
        }
        expect((await visitor.request.post(app.url+"/mcp",{data:{}})).status()).toBe(401);
        expect((await visitor.request.put(control,{data:{published:false}})).status()).toBe(401);
        await visitor.goto(app.url);
        await visitor.clock.install();
        await visitor.getByRole("link",{name:"View public dashboard"}).click();
        await expect(visitor.getByText("Card payments")).toBeVisible();
        await expect(visitor.getByText("66.67%")).toBeVisible();
        await expect(visitor.locator(".hours span")).toHaveCount(24);
        await expect(visitor.locator("form,input,button,#console")).toHaveCount(0);
        expect(await visitor.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
        await expect(visitor.getByText(/Some history is missing/)).toBeVisible();
        await visitor.route("**/public/data",route => route.fulfill({status:404}),{times:1});
        await visitor.clock.fastForward(31000);
        await expect(visitor.locator(".service")).toHaveCount(0);
        await visitor.clock.fastForward(31000);
        await expect(visitor.getByText("Card payments")).toBeVisible();
        await login("operator");
        await page.getByRole("button",{name:"Settings"}).click();
        await expect(publish).toBeChecked();
        await page.getByText("Choose public jobs · 1 of 2").click();
        await expect(page.getByRole("checkbox",{name:"New private job",exact:true})).not.toBeChecked();
        await page.getByRole("textbox",{name:"Public name",exact:true}).fill("Payments");
        await page.getByRole("button",{name:"Preview dashboard"}).click();
        await preview.getByRole("button",{name:"Save changes"}).click();
        await expect(page.getByText("Choose public jobs · 1 of 2")).toBeVisible();
        await expect.poll(async () => (await (await visitor.request.get(url+"/data")).json()).jobs[0].name)
            .toBe("Payments");
        await publish.click();
        await expect(page.getByRole("link",{name:/Open public dashboard/})).toBeHidden();
        expect((await visitor.request.get(url)).status()).toBe(404);
        expect((await visitor.request.get(url+"/data")).status()).toBe(404);
        await visitor.clock.fastForward(31000);
        await expect(visitor.getByText("This dashboard is private.")).toBeVisible();
        await expect(visitor.locator(".service")).toHaveCount(0);
        expect(app.sql("SELECT count(*) FROM keepwarm_changes WHERE action='publication'")).toBe("3");
    } finally {
        await visitor.close();
        await app.stop();
    }
});
