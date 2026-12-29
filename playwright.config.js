import { defineConfig } from "@playwright/test";

export default defineConfig({
    testDir: "./tests/e2e", workers: 1, timeout: 240000, expect:{timeout:25000},
    use: { ignoreHTTPSErrors: true, reducedMotion:"reduce" }
});
