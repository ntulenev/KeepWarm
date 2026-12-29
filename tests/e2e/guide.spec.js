import { test, expect } from "./browser.js";
import { provision } from "./server.js";

test("Pip guides an opt-in paused check, follows the active page and respects permissions", async ({page}) => {
    const app = await provision();
    const errors = [];
    const external = [];
    const writes = [];
    page.on("pageerror",error => errors.push(error.message));
    page.on("request",request => {
        const url = new URL(request.url());
        if (url.origin !== new URL(app.url).origin) external.push(url.origin);
        if (request.method() !== "GET" && url.pathname !== "/api/session") writes.push(url.pathname);
    });
    const panel = page.getByRole("complementary",{name:"Pip’s guide"});
    const launcher = page.getByRole("button",{name:"Open Pip’s guide"});
    const topic = panel.getByLabel("Guide topic");
    const next = panel.getByRole("button",{name:"Next",exact:true});
    const close = panel.getByRole("button",{name:"Close guide",exact:true});
    async function login(name) {
        await page.getByLabel("Login").fill(name);
        await page.getByLabel("Password",{exact:true}).fill(app.password);
        await page.getByRole("button",{name:"Open dashboard"}).click();
        await expect(page.getByText("Scheduler active")).toBeVisible();
    }
    try {
        await page.goto(app.url);
        await expect(page.locator("#pip")).toHaveCount(0);
        await login("operator");
        await expect(panel).toBeVisible();
        await expect(panel).toContainText("A little heat for your sleeping apps.");
        await expect.poll(() => panel.locator("img").evaluate(i=>i.naturalWidth)).toBeGreaterThan(0);
        await expect(page.locator("#add")).toHaveClass(/pip-target/);
        await next.click();
        await expect(page.locator("#status")).toHaveClass(/pip-target/);
        await panel.getByText("Back",{exact:true}).click();
        await panel.getByText("Try GitHub Status").click();
        await expect(page.locator("dialog #pip")).toBeVisible();
        await expect(page.getByLabel("Request URL")).toHaveValue("https://www.githubstatus.com/api/v2/status.json");
        await page.getByLabel("Name",{exact:true}).fill("Trial");
        await next.click();
        await expect(page.locator(".editor > .schedule")).toHaveClass(/pip-target/);
        await next.click();
        await expect(panel).toContainText("status.indicator");
        await expect(page.locator("[name=jsonValue]")).toHaveValue("none");
        await next.click();
        await expect(page.locator(".editor .actions")).toHaveClass(/pip-target/);
        await expect(page.getByLabel("Name",{exact:true})).toHaveValue("Trial");
        expect(writes).toEqual([]);
        await page.getByRole("button",{name:"Preview schedule",exact:true}).click();
        await expect(page.locator("form.editor output")).toContainText("workers free now");
        expect(await (await page.request.get(app.url+"/api/jobs")).json()).toEqual([]);
        await page.getByRole("button",{name:"Save paused",exact:true}).click();
        await expect(page.locator("#run-once")).toHaveClass(/pip-target/);
        const jobs = await (await page.request.get(app.url+"/api/jobs")).json();
        expect(jobs).toHaveLength(1);
        const saved = await (await page.request.get(app.url+"/api/jobs/"+jobs[0].id)).json();
        expect(saved).toMatchObject({name:"Trial",enabled:false,intervalSeconds:600,
            method:"GET",timeoutSeconds:10,expectedCode:200,jsonPath:"status.indicator",jsonValue:"none",retries:0});
        await close.click();
        await page.keyboard.press("Escape");
        await expect(page.locator("dialog")).not.toBeVisible();
        await page.reload();
        await expect(launcher).toBeVisible();
        await expect(panel).toBeHidden();
        await launcher.click();
        await topic.selectOption({label:"Find failures"});
        await expect(page.locator("#workspace h1")).toHaveText("Run history");
        await expect(page.locator("#filters [name=outcome]")).toHaveClass(/pip-target/);
        await page.setViewportSize({width:390,height:844});
        await topic.selectOption({label:"Inspect a run"});
        await expect(page.locator(".empty")).toHaveClass(/pip-target/);
        await expect.poll(async () => page.evaluate(() => {
            const focus = document.querySelector(".pip-target").getBoundingClientRect();
            const top = document.querySelector("#pip-panel").getBoundingClientRect().top;
            return focus.bottom <= top && document.documentElement.scrollWidth <= innerWidth;
        })).toBe(true);
        await next.click();
        await next.click();
        await panel.getByText("Done",{exact:true}).click();
        await expect(page.locator(".pip-target")).toHaveCount(0);
        await page.getByRole("button",{name:"Sign out"}).click();
        await expect(page.locator("#pip")).toHaveCount(0);
        await page.goto(app.url+"#jobs");
        await login("observer");
        await launcher.click();
        await expect(panel).toContainText("Jobs");
        await expect(panel).not.toContainText("GitHub");
        await expect(panel).not.toContainText("multiple jobs");
        await expect(panel).not.toContainText("Configure the service");
        expect(external).toEqual([]);
        expect(writes).toEqual(["/api/jobs/preview","/api/jobs"]);
        expect(errors).toEqual([]);
    } finally { await app.stop(); }
});
