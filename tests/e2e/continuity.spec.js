import { setTimeout as delay } from "node:timers/promises";
import { test, expect } from "./browser.js";
import { provision } from "./server.js";

test("An offline window survives restart without inventing failed requests", async ({page}) => {
    test.setTimeout(150000);
    const app = await provision();
    const api = app.url + "/api/";
    const headers = {Authorization:"Bearer " + app.key};
    const reader = {Authorization:"Bearer " + app.reader};
    try {
        const response = await page.request.post(api + "jobs",{headers,data:{
            name:"Sample",portal:"Shop",description:"Probe",url:"https://fixture.invalid/",
            method:"GET",intervalSeconds:10,timeoutSeconds:2,enabled:true
        }});
        expect(response.status()).toBe(201);
        await app.stopHost();
        const from = new Date().toISOString();
        await delay(21500);
        const to = new Date().toISOString();
        await app.start();

        const scope = {from,to,portal:"Shop"};
        const query = "?" + new URLSearchParams(scope);
        const get = async path => {
            const result = await page.request.get(api + path,{headers:reader});
            expect(result.status()).toBe(200);
            return result.json();
        };
        const warming = await get("warming"+query);
        expect(warming).toMatchObject({partial:true,slots:{eligible:0,succeeded:0,missed:0},
            completeness:{missing:false,monitoring:{percentage:0,gaps:[{estimated:true}]}}});
        const gap = warming.completeness.monitoring.gaps[0];
        expect(gap.cause).toBe("unclean");
        expect(gap.affected).toMatchObject([{name:"Sample",portal:"Shop"}]);
        expect(gap.affected[0].count).toBeGreaterThanOrEqual(2);
        expect(JSON.stringify(gap)).not.toContain("fixture.invalid");
        expect(Date.parse(gap.from)).toBe(Date.parse(from));
        expect(Date.parse(gap.to)).toBe(Date.parse(to));
        const dashboard = await get("dashboard"+query);
        expect(dashboard.completeness).toEqual(warming.completeness);
        expect(dashboard.totals).toMatchObject({success:0,failed:0,skipped:0,cancelled:0,rate:null});
        expect(dashboard.history.dropped).toBe(0);
        const mcp = await page.request.post(app.url+"/mcp",{headers:{...reader,
            Accept:"application/json, text/event-stream"},
            data:{jsonrpc:"2.0",id:1,method:"tools/call",params:{name:"warming_status",arguments:scope}}});
        expect(mcp.status()).toBe(200);
        const body = await mcp.text();
        const result = JSON.parse(body.split(/\r?\n/).find(line => line.startsWith("data:"))?.slice(5) || body);
        const agent = JSON.parse(result.result.content[0].text);
        expect(agent.completeness).toEqual(warming.completeness);
        expect(agent.partial).toBe(true);
        expect(app.sql("SELECT count(*) FROM keepwarm_interruptions")).toBe("1");
        await page.goto(app.url);
        await page.getByLabel("Login").fill("operator");
        await page.getByLabel("Password",{exact:true}).fill(app.password);
        await page.getByRole("button",{name:"Open dashboard"}).click();
        await expect(page.locator(".monitoring")).toContainText("Monitoring coverage");
        await expect(page.locator(".plot .interrupted").first()).toHaveAccessibleName(/Monitoring gap/);
        await page.locator(".monitoring summary").click();
        await expect(page.locator(".gap-key")).toHaveText("Monitoring gap");
        await expect(page.locator(".monitoring details")).toContainText("Estimated");
        await expect(page.locator(".monitoring details")).toContainText("restarted without a recorded shutdown");
        await expect(page.locator(".monitoring details")).toContainText("Shop / Sample");
        await page.setViewportSize({width:390,height:844});
        expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(390);
        await app.start();
        const retained = await get("warming"+query);
        expect(retained.completeness.monitoring).toEqual(warming.completeness.monitoring);
    } finally { await app.stop(); }
});
