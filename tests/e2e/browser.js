import { writeFileSync } from "node:fs";
import { test as base, expect } from "@playwright/test";

export { expect };

export const test = base.extend({
    page:async ({page},use,info) => {
        if (!process.env.KEEPWARM_UI_COVERAGE) return use(page);
        await page.coverage.startJSCoverage({resetOnNavigation:false});
        await use(page);
        const scripts = await page.coverage.stopJSCoverage();
        // Keep only function offsets and call counts for the published client.
        const ranges = scripts.filter(s => s.url.endsWith("/assets/main.js"))
            .flatMap(script => script.functions.map(fn => fn.ranges[0]))
            .filter(range => range.startOffset > 0);
        expect(ranges.length).toBeGreaterThan(0);
        writeFileSync(info.outputPath("client-functions.json"),JSON.stringify(ranges));
    }
});
