import { test } from "node:test";
import assert from "node:assert/strict";
import { filterJobs, interval, preview, diagnostic } from "../../src/KeepWarm/Client/format.js";

test("preview hides query values and rejects credentials", () => {
    assert.equal(preview("https://shop.example.test/Cat?x=private"), "https://shop.example.test/Cat?…");
    assert.equal(preview("https://name@example.test/"), "");
    assert.equal(interval(300), "5 min");
});
test("failed jobs sort first and search includes purpose", () => {
    const jobs = [{name:"A",description:"cache",url:"/"},{name:"Z",latest:{outcome:"failure"}}];
    assert.equal(filterJobs(jobs,new URLSearchParams())[0].name,"Z");
    assert.equal(filterJobs(jobs,new URLSearchParams("q=CACHE")).length,1);
});
test("write timeout is ambiguous", () => {
    assert.match(diagnostic({method:"DELETE",error:"timeout"}),/unknown/);
});
