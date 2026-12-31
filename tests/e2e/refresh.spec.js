import { test, expect } from "./browser.js";
import { provision } from "./server.js";

test("Refresh acknowledges a manual request without animating polls or stale responses", async ({page}) => {
    const app = await provision();
    const refresh = page.getByRole("button",{name:"Refresh",exact:true});
    const icon = refresh.locator("svg");
    const status = page.locator("#updated");
    const dashboard = "**/api/dashboard?*";
    const gate = Promise.withResolvers();
    const late = Promise.withResolvers();
    try {
        const now = Date.now();
        await page.clock.install({time:new Date(now)});
        await page.clock.pauseAt(new Date(now+10000));
        await page.goto(app.url);
        await page.getByLabel("Login").fill("operator");
        await page.getByLabel("Password",{exact:true}).fill(app.password);
        await page.getByRole("button",{name:"Open dashboard"}).click();
        await page.getByRole("button",{name:"Close guide"}).click();
        await page.emulateMedia({reducedMotion:"no-preference"});
        const original = await refresh.boundingBox();
        let requests = 0;
        await page.route(dashboard,async route => {
            requests++;
            await gate.promise;
            await route.continue();
        });
        await refresh.focus();
        await Promise.all([page.waitForRequest(dashboard),page.keyboard.press("Enter")]);
        await expect(refresh).toHaveAttribute("aria-busy","true");
        await expect(refresh).toBeDisabled();
        await expect(icon).toHaveCSS("animation-name","refresh-spin");
        await page.keyboard.press("Enter");
        await page.clock.fastForward(1500);
        await expect(status).toHaveText("Refreshing…");
        await expect(status).toHaveAttribute("aria-live","polite");
        await expect(refresh).toBeFocused();
        gate.resolve();
        await expect(refresh.locator(".check")).toBeVisible();
        await expect(status).toHaveText(/^Updated /);
        expect(requests).toBe(1);
        expect(await refresh.boundingBox()).toEqual(original);
        await page.clock.fastForward(2000);
        await expect(refresh.locator(".arrow")).toBeVisible();
        await Promise.all([page.waitForResponse(dashboard),page.clock.fastForward(2000)]);
        await expect(status).toHaveAttribute("aria-live","off");
        await expect(refresh).not.toHaveAttribute("data-state");

        await page.setViewportSize({width:390,height:844});
        await page.emulateMedia({reducedMotion:"reduce"});
        await page.getByRole("link",{name:"Jobs",exact:true}).click();
        await expect(page.getByRole("button",{name:"Manage jobs"})).toBeEnabled();
        await page.route("**/api/catalogue?*",route => route.abort(),{times:1});
        await refresh.click();
        await expect(refresh.locator(".error")).toBeVisible();
        await expect(status).toContainText("Refresh failed");
        await expect(refresh).toBeEnabled();
        await refresh.click();
        await expect(status).toHaveText(/^Updated /);
        await expect(refresh).toBeEnabled();
        await expect(icon).toHaveCSS("animation-name","none");
        await expect(refresh).toHaveAttribute("data-state","loading");
        await page.clock.fastForward(500);
        await expect(refresh.locator(".check")).toBeVisible();
        await expect(refresh.locator(".check")).toHaveCSS("animation-name","none");

        await page.route("**/api/catalogue?*",async route => {
            await late.promise;
            await route.abort();
        },{times:1});
        await Promise.all([page.waitForRequest("**/api/catalogue?*"),refresh.click()]);
        await page.getByRole("link",{name:"Run history"}).click();
        await expect(page.getByRole("button",{name:"Export CSV"})).toBeEnabled();
        const failed = page.waitForEvent("requestfailed",request => request.url().includes("/api/catalogue?"));
        late.resolve();
        await failed;
        await page.clock.fastForward(2000);
        await expect(status).toHaveText(/^Updated /);
        await expect(refresh).not.toHaveAttribute("data-state");
        await expect(refresh).toBeEnabled();
    } finally {
        gate.resolve();
        late.resolve();
        await app.stop();
    }
});
