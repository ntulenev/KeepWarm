import { readFileSync } from "node:fs";
import { inspectHistory } from "./history.js";
import { test, expect } from "./browser.js";
import { provision } from "./server.js";

async function checkCoilMotion(page, selector) {
    const coil = page.locator(selector);
    await page.emulateMedia({reducedMotion:"no-preference"});
    await expect(coil).toHaveCSS("animation-name","coil-glow");
    await page.emulateMedia({reducedMotion:"reduce"});
    await expect(coil).toHaveCSS("animation-name","none");
}

test("Published console persists jobs across restart with a fresh session", async ({page}) => {
    const app = await provision();
    try {
        const props = readFileSync("src/Directory.Build.props","utf8");
        const release = props.match(/<Version>([^<]+)<\/Version>/)[1];
        const health = await (await page.request.get(app.url + "/health")).json();
        expect(health.version).toBe(release);
        const errors = [];
        page.on("pageerror",error => errors.push(error.message));
        page.on("response",response => {
            if (response.status() >= 400) console.log(response.status(),new URL(response.url()).pathname);
        });
        const desktop = {width:1366,height:768};
        await page.setViewportSize(desktop);
        const login = async () => {
            await page.goto(app.url);
            await expect(page.getByText("Open dashboard")).toBeEnabled();
            await expect(page.getByText("A little heat for your sleeping apps.",{exact:true})).toBeVisible();
            await page.getByLabel("Login").fill("operator");
            await page.getByLabel("Password",{exact:true}).fill(app.password);
            await page.keyboard.press("Enter");
            await expect(page.getByText("Scheduler active")).toBeVisible();
            await expect(page.locator("#release")).toHaveText("KeepWarm v" + release);
            await expect(page.locator("footer .account")).toHaveText("Signed in as operator");
        };
        await login();
        await checkCoilMotion(page,"aside .brand img");
        await page.getByRole("button",{name:"Close guide"}).click();
        await page.reload();
        await expect(page.locator("#login-name")).toHaveText("operator");
        await expect(page.getByText("No scheduled jobs")).toBeVisible();
        await page.getByText("Add your first job").click();
        await page.getByLabel("Name",{exact:true}).fill("Fixture");
        await page.getByLabel("Description").fill("Warm the catalogue");
        await page.getByLabel("Request URL").fill("https://127.0.0.1/test");
        await page.getByText("Save paused").click();
        await expect(page.getByText(/Destination denied/)).toBeVisible();
        await page.getByLabel("Request URL").fill("https://shop.example.test/" + "a".repeat(220) + "?q=hidden");
        await page.getByText("Save paused").click();
        await expect(page.getByText("Fixture",{exact:true})).toBeVisible();
        await page.screenshot({path:"artifacts/desktop.png"});
        await page.setViewportSize({width:2554,height:1268});
        const gaps = await page.locator("#workspace > header").evaluate(header => {
            const sidebar = document.querySelector("aside").getBoundingClientRect();
            const content = header.getBoundingClientRect();
            return {
                left:content.left - sidebar.right,
                right:document.documentElement.clientWidth - content.right
            };
        });
        expect(gaps.left).toBeGreaterThan(0);
        expect(Math.abs(gaps.left - gaps.right)).toBeLessThanOrEqual(1);
        await page.setViewportSize(desktop);
        await inspectHistory(page);
        await app.start();
        await login();
        await page.getByText("Fixture",{exact:true}).click();
        await expect(page.getByText("Warm the catalogue")).toBeVisible();
        await page.setViewportSize({width:390,height:844});
        await expect(page.getByText("Remove job")).toBeEnabled();
        await page.screenshot({path:"artifacts/mobile.png"});
        expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(390);
        await page.getByText("Edit",{exact:true}).click();
        await page.getByLabel("Description").fill("Edited purpose");
        await page.waitForResponse(r => r.url().includes("/api/dashboard?"));
        await expect(page.getByLabel("Description")).toHaveValue("Edited purpose");
        await page.getByText("Save paused").click();
        await expect(page.getByText("Edited purpose")).toBeVisible();
        await page.keyboard.press("Escape");
        await page.getByRole("link",{name:"Run history"}).click();
        await expect(page.getByText("No runs in this range")).toBeVisible();
        await page.context().clearCookies();
        await page.getByLabel("Refresh",{exact:true}).click();
        await expect(page.getByLabel("Login")).toBeVisible();
        await login();
        await page.getByText("Sign out").click();
        await expect(page.getByLabel("Login")).toBeVisible();
        await expect(page.locator("#login-name")).toHaveCount(0);
        await checkCoilMotion(page,"#login .brand img");
        const headers = {Authorization:"Bearer " + app.key};
        const jobs = await page.request.get(app.url + "/api/jobs",{headers});
        expect(jobs.status()).toBe(200);
        const [saved] = await jobs.json();
        expect(saved.description).toBe("Edited purpose");
        expect(saved.url).not.toContain("hidden");
        const changes = await (await page.request.get(app.url + "/api/changes",{headers})).json();
        expect(changes.items[0]).toMatchObject({actor:"admin:operator",action:"edit",revision:2});
        const endpoint = app.url + "/api/jobs/" + saved.id;
        const current = await page.request.get(endpoint,{headers});
        const data = await current.json();
        expect(data.url).toContain("?q=hidden");
        const version = current.headers().etag;
        const remove = await page.request.delete(endpoint,{headers:{...headers,"If-Match":version}});
        expect(remove.status()).toBe(409);
        const approval = (await remove.json()).confirmation.token;
        const removed = await page.request.delete(endpoint,{headers:{
            ...headers,"If-Match":version,"X-Confirmation":approval
        }});
        expect(removed.status()).toBe(204);
        await app.start();
        const empty = await page.request.get(app.url + "/api/jobs",{headers});
        expect(await empty.json()).toEqual([]);
        expect(errors).toEqual([]);
    } finally { await app.stop(); }
});
