import { test, expect } from "@playwright/test";
import { provision } from "./server.js";

test("Metadata edits preserve original request bytes and deliberate edits replace them", async ({page}) => {
    const app = await provision();
    try {
        const headers = {Authorization:"Bearer " + app.key};
        const url = app.url + "/api/jobs";
        const cases = [
            ["POST","first\r\nsecond"],["PUT","first\nsecond"],["POST",""],["PUT",null]
        ];
        for (const [index,[method,body]] of cases.entries()) {
            const response = await page.request.post(url,{headers,data:{
                name:"Payload " + index,description:"Initial",url:"https://fixture.invalid/",
                method,body,contentType:body == null ? null : "text/plain",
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
            expect(await read()).toMatchObject({revision:2,body,description:"Metadata only",
                contentType:body == null ? null : "text/plain"});
            if (index === 0) {
                await click("Edit");
                await page.getByLabel("Payload (optional, 64 KiB)").fill("changed");
                await click("Save paused");
                await expect(page.locator("form.editor")).toHaveCount(0);
                expect(await read()).toMatchObject({revision:3,body:"changed"});
            }
            await click("Close");
            await expect(page.locator("dialog")).toBeHidden();
        }
    } finally { await app.stop(); }
});
