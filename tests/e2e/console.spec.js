import { inspectHistory } from "./history.js";
import { test, expect } from "@playwright/test";
import { provision } from "./server.js";

test("Published console persists jobs across restart with a fresh session", async ({page}) => {
    const app = await provision();
    try {
        const errors = [];
        page.on("pageerror",error => errors.push(error.message));
        page.on("response",response => {
            if (response.status() >= 400) console.log(response.status(),new URL(response.url()).pathname);
        });
        await page.setViewportSize({width:1366,height:768});
        const login = async () => {
            await page.goto(app.url);
            await expect(page.getByText("Open dashboard")).toBeEnabled();
            await page.getByLabel("Login").fill("operator");
            await page.getByLabel("Password",{exact:true}).fill(app.password);
            await page.keyboard.press("Enter");
            await expect(page.getByText("Scheduler active")).toBeVisible();
        };
        await login();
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
        expect(errors).toEqual([]);
    } finally { await app.stop(); }
});
