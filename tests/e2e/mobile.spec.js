import { test, expect } from "./browser.js";
import { provision } from "./server.js";

test.use({isMobile:true,hasTouch:true,viewport:{width:390,height:844}});

async function checkLayout(page, scope) {
    const problems = await page.evaluate(selector => {
        const area = document.querySelector(selector);
        const issues = [];
        if (document.documentElement.scrollWidth > innerWidth || area.scrollWidth > area.clientWidth)
            issues.push("horizontal scrolling");
        const canvas = document.createElement("canvas").getContext("2d");
        for (const field of area.querySelectorAll("select,input[placeholder]:not([type=url])")) {
            if (!field.offsetWidth) continue;
            const style = getComputedStyle(field);
            canvas.font = style.font;
            const label = field.selectedOptions?.[0]?.text || field.placeholder;
            // A native select can clip text even when the element has no scrollable overflow.
            const arrow = field.tagName === "SELECT" ? 20 : 0;
            const space = field.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight) - arrow;
            if (canvas.measureText(label).width > space) issues.push("clipped " + label);
            if (field.offsetHeight < 44) issues.push("small target " + label);
        }
        const controls = [...area.querySelectorAll("#filters :is(select,input,button),.close,.pip-open,.more")]
            .filter(node => node.offsetWidth).map(node => node.getBoundingClientRect());
        for (const [i,box] of controls.entries()) {
            if (box.left < 0 || box.right > innerWidth) issues.push("off screen");
            if (controls.slice(i+1).some(other => box.left < other.right && other.left < box.right &&
                box.top < other.bottom && other.top < box.bottom)) issues.push("overlap");
        }
        return issues;
    },scope);
    expect(problems,scope + " at " + page.viewportSize().width + "px").toEqual([]);
}

test("Phone filters remain readable and usable across navigation, refresh and rotation", async ({page}) => {
    const app = await provision();
    const errors = [];
    page.on("pageerror",error => errors.push(error.message));
    const tap = name => page.getByRole("button",{name,exact:true}).tap();
    const resize = width => page.setViewportSize({width,height:width > 540 ? 390 : 760});
    try {
        const headers = {Authorization:"Bearer " + app.key};
        const response = await page.request.post(app.url+"/api/jobs",{headers,data:{
            name:"Storefront",portal:"Shop",description:"Readiness check",method:"GET",enabled:false,
            url:"https://fixture.invalid/"+"x".repeat(90),intervalSeconds:600,timeoutSeconds:10
        }});
        expect(response.status()).toBe(201);
        app.sql(`INSERT INTO keepwarm_metrics(event_id,job_id,revision,event_time,due,started,finished,
            outcome,code,duration_ms,recovery,name,description,method,safe_url,timeout_seconds,portal)
            SELECT gen_random_uuid(),id,revision,t,t,t,t,'success',200,75,false,
                name,description,method,url,timeout_seconds,portal
            FROM keepwarm_jobs CROSS JOIN (SELECT now()-n*interval '1 minute' AS t
                FROM generate_series(1,20) n) sample`);
        await app.start();
        await page.goto(app.url);
        await page.getByLabel("Login").fill("operator");
        await page.getByLabel("Password",{exact:true}).fill(app.password);
        await tap("Open dashboard");
        await tap("Close guide");
        for (const title of ["Dashboard","Jobs","Run history"]) {
            await page.getByRole("link",{name:title,exact:true}).tap();
            await expect(page.getByRole("heading",{name:title,exact:true})).toBeVisible();
            await expect(page.locator("article.jobrow,button.runrow").first()).toBeVisible();
            await expect(page.locator("#filters select")).toHaveCount(3);
            for (const width of [320,360,375,390,412,568,700,844]) {
                await resize(width);
                await checkLayout(page,"#console");
            }
            await resize(390);
            if (title === "Run history") {
                await page.getByLabel("Any trigger").selectOption("scheduled");
                await page.getByLabel("Any outcome").selectOption("success");
                await expect(page.locator("button.runrow")).toHaveCount(20);
                await page.locator("button.runrow").first().tap();
                await expect(page.locator("dialog[data-guide=run]")).toBeVisible();
                await tap("Close");
            } else {
                await page.getByLabel("All methods").selectOption("GET");
                await page.getByLabel("Any state").selectOption("Paused");
                await page.getByLabel("Any outcome").selectOption("success");
                await expect(page.locator(".marks button")).toHaveCount(20);
                await checkLayout(page,"#console");
                if (title === "Jobs") {
                    await tap("Manage jobs");
                    await checkLayout(page,"dialog");
                    await tap("Close");
                }
            }
            await page.locator("#filters").getByRole("button",{name:"Clear filters"}).tap();
            await expect(page.getByLabel("Any outcome")).toHaveValue("");
        }
        await resize(320);
        await tap("+ Add job");
        await page.locator(".editor details summary").tap();
        await checkLayout(page,"dialog");
        await tap("Close");
        await tap("Settings");
        await page.locator(".alert-rule").waitFor({state:"attached"});
        await page.locator(".maintenance-panel details").first().waitFor({state:"attached"});
        await page.locator("dialog details").evaluateAll(items => items.forEach(item => item.open = true));
        await checkLayout(page,"dialog");
        await tap("Close");
        await page.getByRole("link",{name:"Jobs",exact:true}).tap();
        await expect(page.locator("article.jobrow")).toBeVisible();
        const portal = await page.getByLabel("Portal filter").elementHandle();
        await Promise.all([page.waitForResponse("**/api/catalogue?*"),tap("Refresh")]);
        await expect(page.locator(".marks button")).toHaveCount(20);
        expect(await portal.evaluate(node => node.isConnected)).toBe(true);
        await tap("Actions for Storefront");
        await expect(page.locator(".trend button")).toHaveCount(20);
        await checkLayout(page,"dialog");
        await page.locator(".trend button").last().tap();
        await expect(page.locator("dialog[data-guide=run]")).toBeVisible();
        expect(await page.locator("dialog").evaluate(node => node.scrollTop)).toBe(0);
        expect(errors).toEqual([]);
    } finally { await app.stop(); }
});
