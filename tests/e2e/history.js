import { expect } from "@playwright/test";

// Browser-only timeline fixture. No HTTP requests are sent to the job destination.
export async function inspectHistory(page) {
    await page.setViewportSize({width:1366,height:768});
    let stale = false;
    const runs = [];
    await page.route("**/api/dashboard?*", async route => {
        if (stale) return route.abort();
        const response = await route.fetch();
        const data = await response.json();
        const job = data.jobs[0];
        if (!runs.length) {
            for (const [i,code] of [200,503,null,204].entries()) {
                const end = new Date(Date.parse(data.now) - (5-i)*60000).toISOString();
                runs.unshift({
                    ...job, jobId:job.id, id:crypto.randomUUID(), code, durationMs:code ? 45 : 10000,
                    time:end, start:end, finish:end, trigger:"manual",
                    error:code === null ? "timeout" : code === 503 ? "http" : null,
                    recovery:code === 204, outcome:code === 200 || code === 204 ? "success" : "failure"
                });
            }
        }
        job.marks = runs;
        job.latest = runs[0];
        job.failure = runs[1].finish;
        job.success = job.latest.finish;
        data.totals = {success:2,failed:2,rate:50,skipped:0,cancelled:0,running:0,average:2534,p95:10000};
        runs.forEach((run,i) => {
            data.chart.at(-i-2)[run.outcome === "success" ? "success" : "failed"] = 1;
        });
        await route.fulfill({response,json:data});
    });
    await page.route("**/api/runs/*",route => route.fulfill({
        json:runs.find(r => route.request().url().endsWith(r.id))
    }));
    await page.getByLabel("Refresh",{exact:true}).click();
    await expect(page.getByText("50.0%")).toBeVisible();
    await expect(page.getByText(/Recovered 204/)).toBeVisible();
    await page.screenshot({path:"artifacts/activity.png"});
    const failure = page.locator(".marks .failure").last();
    await failure.focus();
    await page.keyboard.press("Enter");
    await expect(page.getByText(/Request timed out/)).toBeVisible();
    await page.goBack();
    await expect(page.locator("dialog")).toBeHidden();
    stale = true;
    await page.getByLabel("Refresh",{exact:true}).click();
    await expect(page.getByText(/Stale ·/)).toBeVisible();
    await expect(page.getByText("Fixture",{exact:true})).toBeVisible();
    stale = false;
    await page.getByLabel("Refresh",{exact:true}).click();
    await expect(page.locator("#updated")).toHaveText(/^Updated /);
    await page.unroute("**/api/dashboard?*");
    await page.unroute("**/api/runs/*");
}
