import { test, expect } from "./browser.js";
import { provision } from "./server.js";

test("Admin transfer, bulk actions, audit entries, observer permissions and token rotation", async ({page}) => {
    const app = await provision();
    const api = app.url + "/api/";
    const errors = [];
    page.on("pageerror",error => errors.push(error.message));
    const login = async loginName => {
        await page.goto(app.url);
        await page.getByLabel("Login").fill(loginName);
        await page.getByLabel("Password",{exact:true}).fill(app.password);
        await page.getByRole("button",{name:"Open dashboard"}).click();
        await expect(page.getByText("Scheduler active")).toBeVisible();
        const {csrf} = await (await page.request.get(api+"session")).json();
        return {"X-CSRF":csrf};
    };
    try {
        const headers = await login("operator");
        await page.getByRole("button",{name:"Close guide"}).click();
        const draft = n => ({name:"Site "+n,description:"Check readiness",portal:"Shop",
            url:"https://fixture.invalid/?private=hidden",intervalSeconds:600,timeoutSeconds:10,
            method:"GET",enabled:true,expectedCode:201,contains:"ready",slowMs:500,retries:1});
        const data = {format:1,jobs:[draft(1),draft(2)]};
        const post = data => page.request.post(api+"configuration",{headers,data});
        expect((await post({format:1,jobs:[draft(1),draft(1)]})).status()).toBe(400);
        const jobs = async () => (await page.request.get(api+"jobs")).json();
        expect(await jobs()).toEqual([]);
        const catalogue = Promise.withResolvers();
        await page.route(/\/api\/catalogue(?:\?|$)/,async route => {
            await catalogue.promise;
            await route.continue();
        },{times:1});
        await page.getByRole("link",{name:"Jobs",exact:true}).click();
        const manage = page.getByRole("button",{name:"Manage jobs"});
        try {
            await expect(manage).toBeDisabled();
            await expect(page.getByRole("button",{name:"Settings"})).toBeDisabled();
            await expect(page.getByRole("button",{name:"Custom"})).toBeDisabled();
        } finally { catalogue.resolve(); }
        await manage.click();
        await page.getByLabel("Schedule file").setInputFiles({
            name:"jobs.json",mimeType:"application/json",buffer:Buffer.from(JSON.stringify(data))
        });
        const prompts = [];
        let cancelResume = true;
        page.on("dialog", dialog => {
            prompts.push(dialog.message());
            if (cancelResume && dialog.message().includes("Resume 2")) {
                cancelResume = false;
                return dialog.dismiss();
            }
            return dialog.accept();
        });
        await page.getByRole("button",{name:"Import paused"}).click();
        await expect(page.getByText(/2 paused jobs imported/)).toBeVisible();
        expect((await jobs()).every(j=>!j.enabled)).toBe(true);
        const [download] = await Promise.all([page.waitForEvent("download"),
            page.getByRole("button",{name:"Export all jobs"}).click()]);
        expect(download.suggestedFilename()).toMatch(/\.json$/);
        const exported = await (await page.request.get(api+"configuration")).json();
        expect(exported.jobs).toHaveLength(2);
        expect(exported.jobs[0]).toMatchObject({expectedCode:201,retries:1,contains:"ready",slowMs:500});
        expect((await post(exported)).status()).toBe(400);
        await page.keyboard.press("Escape");
        await expect(page.getByText("Site 1",{exact:true})).toBeVisible();
        await page.getByRole("button",{name:"Manage jobs"}).click();
        await page.getByText("Select all",{exact:true}).click();
        await page.getByText("Resume selected").click();
        await expect(page.getByText("No changes made.",{exact:true})).toBeVisible();
        expect((await jobs()).every(j=>!j.enabled)).toBe(true);
        await page.getByText("Resume selected").click();
        await expect.poll(async () => (await jobs()).filter(j=>j.enabled).length).toBe(2);
        expect(prompts.at(-1)).toContain("Peak 2 due together");
        expect(prompts.at(-1)).toContain("Resume 2 selected jobs?");
        const windowLength = () => app.sql(
            "SELECT extract(epoch FROM ends-starts)::int FROM keepwarm_maintenance");
        await page.getByLabel("Maintenance minutes").fill("3");
        await page.getByText("Start maintenance",{exact:true}).click();
        await expect.poll(windowLength).toBe("180");
        await expect(page.getByText("1 updated.",{exact:true})).toBeVisible();
        await page.getByText("Pause selected").click();
        await expect.poll(async () => (await jobs()).filter(j=>j.enabled).length).toBe(0);
        await page.getByText("End maintenance",{exact:true}).click();
        await expect(page.getByText("1 updated.",{exact:true})).toBeVisible();
        await page.keyboard.press("Escape");
        await page.getByRole("button",{name:"Settings"}).click();
        await page.getByText("Change log",{exact:true}).click();
        await page.getByRole("button",{name:"Show configuration changes"}).click();
        await expect(page.locator(".change-log")).toContainText("admin:operator");
        await page.getByText("Portal maintenance",{exact:true}).click();
        await page.getByLabel("Minutes from now").fill("1");
        await page.getByText("Start maintenance",{exact:true}).click();
        await expect.poll(windowLength).toBe("60");
        await page.keyboard.press("Escape");
        const change = (route,data) => page.request.put(api+"settings/"+route,{headers,data});
        expect((await change("alerts",{enabled:false,threshold:4})).status()).toBe(204);
        expect((await change("history",{days:8,expected:7,confirmed:true})).status()).toBe(204);
        const {items} = await (await page.request.get(api+"changes")).json();
        expect(items.map(i=>i.action)).toEqual(expect.arrayContaining(["import","pause","resume","maintenance","notifications","retention"]));
        expect(items.every(i=>i.actor==="admin:operator")).toBe(true);
        expect(JSON.stringify(items)).not.toContain("hidden");
        const large = Array.from({length:10},(_,i)=>({...draft(10+i),method:"POST",retries:0,
            body:"a".repeat(60000),contentType:"text/plain",enabled:false}));
        expect((await post({format:1,jobs:large})).status()).toBe(200);
        expect((await jobs()).filter(j=>!j.enabled)).toHaveLength(12);
        await page.context().clearCookies();
        const observer = await login("observer");
        await expect(page.getByText(/Read only/)).toBeVisible();
        await expect(page.locator("footer .account")).toHaveText("Signed in as observer");
        await expect(page.getByText("+ Add job")).toHaveCount(0);
        expect((await page.request.get(api+"configuration")).status()).toBe(403);
        expect((await page.request.get(api+"jobs/"+exported.jobs[0].id)).status()).toBe(403);
        expect((await page.request.post(api+"jobs",{headers:observer,data:draft(3)})).status()).toBe(403);
        expect((await page.request.post(api+"jobs/preview",{headers:observer,data:{draft:draft(3)}}))
            .status()).toBe(403);
        expect((await page.request.get(api+"runs.csv")).status()).toBe(200);
        const rotated = await app.rotate();
        const status = async key => (await page.request.get(api+"jobs",{headers:{Authorization:"Bearer "+key}})).status();
        expect(await status(app.reader)).toBe(401);
        expect(await status(rotated)).toBe(200);
        expect(errors).toEqual([]);
    } finally { await app.stop(); }
});
