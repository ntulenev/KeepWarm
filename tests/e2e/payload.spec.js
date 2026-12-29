import { test, expect } from "@playwright/test";
import { provision } from "./server.js";

test("Metadata edits preserve request bytes and multiline checks and deliberate edits replace them", async ({page}) => {
    const app = await provision();
    try {
        const headers = {Authorization:"Bearer " + app.key};
        const url = app.url + "/api/jobs";
        const cases = [
            ["POST","first\r\nsecond"],["PUT","first\nsecond"],["POST",""],["PUT",null],["GET",null]
        ];
        const checks = {contains:"first\r\nsecond",jsonPath:"probe.sta\rtus",jsonValue:"good\nhealthy"};
        for (const [index,[method,body]] of cases.entries()) {
            const response = await page.request.post(url,{headers,data:{
                name:"Payload " + index,description:"Initial",url:"https://fixture.invalid/",
                ...checks,method,body,contentType:body == null ? null : "text/plain",
                intervalSeconds:600,timeoutSeconds:2,enabled:false
            }});
            expect(response.status()).toBe(201);
            cases[index].push((await response.json()).id);
        }
        await page.goto(app.url);
        await page.getByLabel("Login").fill("operator");
        await page.getByLabel("Password",{exact:true}).fill(app.password);
        const click = name => page.getByRole("button",{name,exact:true}).click();
        await click("Open dashboard");
        await click("Close guide");
        for (const [index,[,body,id]] of cases.entries()) {
            await click("Payload " + index);
            await click("Edit");
            await page.getByLabel("Description",{exact:true}).fill("Metadata only");
            await click("Save paused");
            await expect(page.locator("form.editor")).toHaveCount(0);
            const read = async () => (await page.request.get(url + "/" + id,{headers})).json();
            expect(await read()).toMatchObject({...checks,revision:2,body,description:"Metadata only",
                contentType:body == null ? null : "text/plain"});
            if (index === 0) {
                await click("Edit");
                await page.getByLabel("Payload (optional, 64 KiB)").fill("changed");
                await page.getByText("Response checks and retries",{exact:true}).click();
                await page.getByLabel("Required text").fill("changed\ntext");
                await page.getByLabel("Expected JSON value").fill("");
                await click("Save paused");
                await expect(page.locator("form.editor")).toHaveCount(0);
                expect(await read()).toMatchObject({revision:3,body:"changed",
                    contains:"changed\ntext",jsonPath:checks.jsonPath,jsonValue:""});
                await click("Edit");
                await page.getByText("Response checks and retries",{exact:true}).click();
                await page.getByLabel("Required text").fill("");
                await page.getByLabel("JSON path").fill("");
                await click("Save paused");
                await expect(page.locator("form.editor")).toHaveCount(0);
                expect(await read()).toMatchObject({revision:4,contains:null,jsonPath:null,jsonValue:null});
            }
            await click("Close");
            await expect(page.locator("dialog")).toBeHidden();
        }
    } finally { await app.stop(); }
});
