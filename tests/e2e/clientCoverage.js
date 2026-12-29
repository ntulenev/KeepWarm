import { execFileSync } from "node:child_process";
import { globSync, readFileSync } from "node:fs";
import { resolve } from "node:path";

// Playwright resets its output directory for each run. Each navigation can load
// the same bundle at a different origin, so count each function range once.
execFileSync(process.execPath,[resolve("node_modules/@playwright/test/cli.js"),"test"],{
    env:{...process.env,KEEPWARM_UI_COVERAGE:"1"},stdio:"inherit",windowsHide:true
});
const functions = new Map();
for (const path of globSync("test-results/**/client-functions.json")) {
    for (const {startOffset,endOffset,count} of JSON.parse(readFileSync(path,"utf8"))) {
        const key = startOffset + ":" + endOffset;
        functions.set(key,count > 0 || functions.get(key) === true);
    }
}
if (!functions.size) throw new Error("No client function coverage was collected.");
const hit = [...functions.values()].filter(Boolean).length;
console.log("Chromium executed",hit,"of",functions.size,"reported bundle functions",
    "(" + (100*hit/functions.size).toFixed(2) + "%)");
