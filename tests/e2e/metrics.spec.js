import { test, expect } from "./browser.js";
import { provision } from "./server.js";

test("Durable metrics survive restart and follow shared retention", async ({page}) => {
    const app = await provision();
    try {
        const headers = {Authorization:"Bearer " + app.key};
        const api = app.url + "/api/";
        const get = async path => {
            const response = await page.request.get(api + path,{headers});
            expect(response.status()).toBe(200);
            return response.json();
        };
        for (const invalid of ["outcome=typo","code=600","trigger=unknown","cursor=invalid",
            "to=0001-01-01T00:00:00Z"]) {
            const response = await page.request.get(api + "runs?" + invalid,{headers});
            expect(response.status()).toBe(400);
            expect((await response.json()).code).toBe("invalid_field");
        }
        const job = await page.request.post(api + "jobs",{headers,data:{
            name:"Catalogue",portal:"Shop",description:"Readiness check",url:"https://fixture.invalid/?secret=hidden",
            method:"GET",intervalSeconds:10,timeoutSeconds:2,enabled:false
        }});
        expect(job.status()).toBe(201);
        const saved = await job.json();
        const run = await page.request.post(api + "jobs/" + saved.id + "/run",{headers:{
            ...headers,"If-Match":'"1"',"Idempotency-Key":crypto.randomUUID()
        }});
        expect(run.status()).toBe(202);
        const {id} = await run.json();
        await expect.poll(async () => (await get("dashboard")).totals.failed,{timeout:15000}).toBe(1);
        expect(app.sql("SELECT safe_url FROM keepwarm_metrics")).not.toContain("hidden");
        app.sql(`INSERT INTO keepwarm_metrics (event_id,job_id,revision,event_time,due,finished,
            outcome,code,duration_ms,recovery,name,description,method,safe_url,timeout_seconds,portal)
            SELECT gen_random_uuid(),job_id,revision,t,t,t,'success',200,45,false,name,
                description,method,safe_url,timeout_seconds,portal FROM keepwarm_metrics
            CROSS JOIN (SELECT now() - interval '3 days' AS t) d`);
        const old = app.sql("SELECT event_id FROM keepwarm_metrics WHERE code=200");
        await app.start();
        const summary = await get("dashboard?window=7d");
        expect(summary.totals).toMatchObject({manual:1,scheduled:1,rate:50});
        expect(summary.portals[0]).toMatchObject({name:"Shop",failing:1});
        expect((await get("dashboard?portal=Shop")).totals.failed).toBe(1);
        expect((await get("dashboard?portal=Other")).totals.failed).toBe(0);
        expect(summary.jobs[0].streak).toBe(1);
        expect(summary.history.days).toBe(7);
        const catalogue = await get("catalogue?window=7d");
        expect(catalogue.jobs).toEqual(summary.jobs);
        expect(catalogue.chart).toEqual([]);
        expect(catalogue.totals).toBeNull();
        const history = await get("runs?window=7d&includeSummary=true&outcome=success");
        expect(history.items.map(row => row.id)).toEqual([old]);
        expect(history.summary.totals).toEqual({manual:1,scheduled:1});
        expect(history.summary.oldest).toEqual(summary.oldest);
        expect(history.summary.jobs[0].marks).toEqual([]);
        expect(history.summary.from).toEqual(history.from);
        expect(history.summary.to).toEqual(history.to);
        expect(await get("runs?window=7d")).not.toHaveProperty("summary");
        expect(JSON.stringify([catalogue,history])).not.toContain("hidden");
        const reader = {Authorization:"Bearer " + app.reader};
        const runner = {Authorization:"Bearer " + app.runner};
        const endpoint = api + "jobs/" + saved.id;
        for (const identity of [reader,runner]) {
            expect((await page.request.get(endpoint,{headers:identity})).status()).toBe(403);
            expect((await page.request.post(api + "jobs",{headers:identity,data:{}})).status()).toBe(403);
            expect((await page.request.post(api + "jobs/preview",{headers:identity,data:{}})).status()).toBe(403);
            expect((await page.request.put(api + "settings/history",{headers:identity,data:{}})).status()).toBe(403);
        }
        expect((await page.request.post(endpoint+"/run",{headers:reader})).status()).toBe(403);
        expect((await page.request.post(endpoint+"/run",{headers:runner})).status()).toBe(428);
        const mcp = async (name,args={}) => {
            const response = await page.request.post(app.url+"/mcp",{headers:{...reader,
                Accept:"application/json, text/event-stream"},
                data:{jsonrpc:"2.0",id:1,method:"tools/call",params:{name,arguments:args}}});
            expect(response.status()).toBe(200);
            const body = await response.text();
            const result = JSON.parse(body.split(/\r?\n/).find(line => line.startsWith("data:"))?.slice(5) || body);
            return JSON.parse(result.result.content[0].text);
        };
        const scope = {jobId:saved.id,portal:"Shop",window:"7d"};
        const warming = await mcp("warming_status",scope);
        const rest = await (await page.request.get(api + "warming?" + new URLSearchParams(scope),
            {headers:reader})).json();
        expect(warming.jobs).toEqual(rest.jobs);
        expect(warming.slots).toEqual(rest.slots);
        expect(warming.jobs[0]).toMatchObject({id:saved.id,state:"paused",attention:false});
        expect(warming.slots).toMatchObject({eligible:1,attempted:1,succeeded:1,missed:0});
        expect(JSON.stringify(warming)).not.toContain("hidden");
        expect(JSON.stringify(warming)).not.toContain("fixture.invalid");
        expect((await mcp("warming_status",{portal:"Unused"})).jobs).toEqual([]);
        expect((await mcp("weekly_summary")).totals).toMatchObject({rate:50,manual:1,scheduled:1});
        expect((await mcp("history",{runId:id})).items[0].outcome).toBe("failure");
        const diagnosis = await mcp("diagnose_failures",{jobId:saved.id});
        expect(diagnosis.groups[0]).toMatchObject({jobId:saved.id,count:1,latestFailedRun:id});
        expect(JSON.stringify(diagnosis)).not.toContain("hidden");
        expect(await mcp("incident_summary")).toMatchObject({affectedJobs:1,failures:1,alertsOpened:0});
        expect((await mcp("jobs",{jobId:saved.id})).code).toBe("forbidden");
        expect((await mcp("command",{id:saved.id,action:"run",revision:1})).code).toBe("forbidden");
        const changes = await mcp("changes");
        expect(changes.items[0]).toMatchObject({actor:"agent:robot",action:"create",jobId:saved.id});
        expect(JSON.stringify(changes)).not.toContain("hidden");
        expect((await get("runs/" + id)).outcome).toBe("failure");
        expect((await get("runs/" + old)).code).toBe(200);
        expect((await page.request.get(api+"settings/history",{headers})).status()).toBe(403);
        await page.goto(app.url);
        await page.getByLabel("Login").fill("operator");
        await page.getByLabel("Password",{exact:true}).fill(app.password);
        await page.getByRole("button",{name:"Open dashboard"}).click();
        await page.getByText("Scheduler active").waitFor();
        await page.getByRole("button",{name:"Close guide"}).click();
        const reports = [];
        page.on("request",request => {
            const url = new URL(request.url());
            if (["/api/catalogue","/api/dashboard","/api/runs"].includes(url.pathname))
                reports.push(url.pathname);
        });
        await Promise.all([page.waitForResponse(r => r.url().includes("/api/catalogue?")),
            page.getByRole("link",{name:"Jobs",exact:true}).click()]);
        await expect(page.getByText("Catalogue",{exact:true})).toBeVisible();
        await page.getByRole("link",{name:"Run history"}).click();
        await expect(page.locator("button.runrow")).toHaveCount(1);
        await page.getByRole("button",{name:"7d",exact:true}).click();
        await expect(page.locator("button.runrow")).toHaveCount(2);
        await page.getByLabel("Any outcome").selectOption("success");
        await expect(page.locator("button.runrow")).toHaveCount(1);
        await expect(page.getByText(/1 manual · 1 scheduled/)).toBeVisible();
        expect(reports).toContain("/api/runs");
        expect(reports).toContain("/api/catalogue");
        expect(reports).not.toContain("/api/dashboard");
        await page.getByRole("link",{name:"Dashboard",exact:true}).click();
        await expect(page.getByText("0.0%",{exact:true})).toBeVisible();
        await page.getByRole("button",{name:"7d",exact:true}).click();
        await expect(page.getByText("50.0%")).toBeVisible();
        await expect(page.getByText(/1 manual · 1 scheduled/)).toBeVisible();
        await page.getByRole("button",{name:"Custom",exact:true}).click();
        await page.getByRole("button",{name:"Apply range"}).click();
        await expect(page.locator("dialog")).toBeHidden();
        const selection = () => new URLSearchParams(new URL(page.url()).hash.split("?")[1]);
        const original = selection();
        expect(original.has("from")).toBe(true);
        await page.getByRole("button",{name:"Catalogue",exact:true}).click();
        await page.getByRole("button",{name:"View run history"}).click();
        await page.waitForURL(/#history\?/);
        for (const key of ["from","to"]) expect(selection().get(key)).toBe(original.get(key));
        expect(selection().get("jobId")).toBe(saved.id);
        await page.goBack();
        await expect(page.getByRole("button",{name:"View run history"})).toBeVisible();
        await page.getByRole("button",{name:"Close",exact:true}).click();
        await expect(page.locator("dialog")).toBeHidden();
        await page.getByText("Settings",{exact:true}).click();
        await page.getByLabel("Retention in days").fill("2");
        page.once("dialog", async d => { expect(d.message()).toContain("About 1 older"); await d.accept(); });
        await page.getByText("Review change").click();
        await expect(page.locator("dialog")).toBeHidden();
        expect((await page.request.get(api+"runs/"+old,{headers})).status()).toBe(404);
        expect((await get("dashboard?window=7d")).totals.success).toBe(0);
        await app.start();
        await expect.poll(() => app.sql("SELECT count(*) FROM keepwarm_metrics")).toBe("1");
        expect((await get("dashboard")).history.days).toBe(2);
        // No endpoint is configured on the disposable host. Verify committed transitions.
        app.sql("UPDATE keepwarm_settings SET alerts_enabled=true");
        const record = (outcome,count) => app.sql(`INSERT INTO keepwarm_metrics
            (event_id,job_id,revision,event_time,finished,outcome,code,duration_ms,recovery,
            name,description,method,safe_url,timeout_seconds,portal)
            SELECT gen_random_uuid(),job_id,revision,now(),now(),'${outcome}',${outcome==="success"?200:503},
            75,false,name,description,method,safe_url,timeout_seconds,portal
            FROM keepwarm_metrics CROSS JOIN generate_series(1,${count}) WHERE event_id='${id}'`);
        const alerts = () => app.sql("SELECT kind FROM keepwarm_notifications ORDER BY sequence").split(/\s+/);
        app.sql("INSERT INTO keepwarm_maintenance VALUES ('Shop',now(),now()+interval '1 hour')");
        record("failure",3);
        expect(app.sql("SELECT count(*) FROM keepwarm_notifications")).toBe("0");
        app.sql("DELETE FROM keepwarm_maintenance");
        record("failure",2);
        expect(app.sql("SELECT count(*) FROM keepwarm_notifications")).toBe("0");
        record("failure",2);
        expect(alerts()).toEqual(["opened"]);
        await app.start();
        // The imported failures above have no reason. Preserve their outcome on reload.
        expect((await get("runs?outcome=failure")).items[0]).toMatchObject({
            outcome:"failure",error:"unspecified"
        });
        expect((await get("dashboard")).jobs[0].streak).toBe(8);
        const open = await get("incidents?portal=Shop&window=1h");
        expect(Date.parse(open.to)-Date.parse(open.from)).toBe(3600000);
        const hour = await mcp("incident_timeline",{portal:"Shop",window:"1h"});
        expect(Date.parse(hour.to)-Date.parse(hour.from)).toBe(3600000);
        expect(open.items[0].state).toBe("open");
        expect(open.items[0].channels[0].outcome).toBe("pending");
        app.sql(`INSERT INTO keepwarm_receipts(delivery_key,kind,event_time,channel,outcome)
            SELECT n.event_id::text,n.kind,m.event_time,c.channel,c.outcome FROM keepwarm_notifications n
            JOIN keepwarm_metrics m USING(event_id)
            CROSS JOIN (VALUES ('webhook','accepted'),('smtp','unknown')) c(channel,outcome)`);
        record("failure",1);
        record("success",2);
        const incidentScope = {portal:"Shop",jobId:saved.id,from:new Date(Date.now()-3600000).toISOString(),
            to:new Date(Date.now()+1000).toISOString()};
        const timeline = await (await page.request.get(api+"incidents?"+new URLSearchParams(incidentScope),{headers:reader})).json();
        expect(timeline).toMatchObject({total:2,opened:1,recovered:1,truncated:false});
        const [recovery,opening] = timeline.items;
        expect(opening.channels.map(c => [c.channel,c.outcome])).toEqual([["smtp","unknown"],["webhook","accepted"]]);
        expect(recovery.opening).toBe(opening.key);
        expect(opening.recovery).toBe(recovery.key);
        expect(recovery.failure).not.toBe(opening.key);
        expect((await mcp("incident_timeline",incidentScope)).items).toEqual(timeline.items);
        expect(JSON.stringify(timeline)).not.toContain("fixture.invalid");
        expect((await get("incidents?portal=Unused")).total).toBe(0);
        expect(alerts()).toEqual(["opened","recovered"]);
        record("success",105);
        const first = await get("runs?outcome=success");
        expect(first.items.length).toBe(100);
        const second = await get("runs?" + new URLSearchParams({outcome:"success",
            from:first.from,to:first.to,cursor:first.cursor}));
        const unique = new Set([...first.items,...second.items].map(r=>r.id));
        expect(unique.size).toBe(107);
        const csv = await page.request.get(api+"runs.csv?outcome=success",{headers:reader});
        expect(csv.status()).toBe(200);
        const text = await csv.text();
        expect(text.trim().split(/\r?\n/)).toHaveLength(108);
        expect(text).not.toContain("hidden");
        const portals = await get("portals");
        expect(portals.reduce((count,row) => count + row.success,0)).toBe(107);

        app.sql(`INSERT INTO keepwarm_metrics(event_id,job_id,revision,event_time,started,finished,
            outcome,reason,duration_ms,recovery,name,description,method,safe_url,timeout_seconds,portal)
            SELECT gen_random_uuid(),id,revision,now(),now(),now(),'cancelled','cancelled',0,false,
                name,description,method,'https://fixture.invalid/',timeout_seconds,'Cancelled only'
            FROM keepwarm_jobs WHERE id='${saved.id}'`);
        const portal = "Cancelled only";
        const query = "?" + new URLSearchParams({portal,window:"7d"});
        const counts = {success:0,failed:0,skipped:0,cancelled:1,rate:null,average:null,p95:null};
        expect(await get("portals"+query)).toEqual([{portal,...counts}]);
        expect((await get("dashboard"+query)).totals).toMatchObject(counts);
        expect((await mcp("weekly_summary",{portal})).totals).toMatchObject(counts);
    } finally { await app.stop(); }
});
