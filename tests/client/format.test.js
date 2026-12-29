import { test } from "node:test";
import assert from "node:assert/strict";
import { filterJobs, interval, preview, diagnostic, time, ms } from "../../src/KeepWarm/Client/format.js";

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
test("execution errors and skipped slots have operator diagnostics", () => {
    const expected = {
        connection:/connection/i, dns:/DNS/, http:/HTTP/, timeout:/timed out/,
        cancelled:/shutdown/, slow:/threshold/, response_limit:/size/, content:/content/,
        policy:/policy/, tls:/TLS/, transport:/transport/i, maintenance:/maintenance/,
        busy:/running/, capacity:/full/, delayed:/missed/
    };
    for (const [error,hint] of Object.entries(expected)) {
        assert.match(diagnostic({method:"GET",error}),hint);
    }
});
test("Labels distinguish missing, zero, exact and rounded values", () => {
    assert.equal(ms(0),"0 ms");
    assert.equal(ms(null),"—");
    assert.equal(interval(12),"12 s");
    assert.equal(interval(7200),"2 h");
    assert.equal(time(null),"—");
    assert.equal(time("2026-03-04T15:00:00+02:00",true),"2026-03-04T13:00:00.000Z");
    assert.ok(time("2000-01-01T00:00:00Z").length > 8);
    assert.equal(diagnostic({error:"unrecognized"}),"");
});

test("Schedule filtering combines method, state, last outcome and case-insensitive search", () => {
    const draft = {method:"GET",enabled:false,description:"Check inventory"};
    const jobs = [{...draft,name:"C"},{...draft,name:"A"},{...draft,name:"B",enabled:true},
        {...draft,name:"D",method:"POST"},{...draft,name:"E",latest:{outcome:"success"}}];
    const query = new URLSearchParams("method=GET&enabled=Paused&outcome=never&q=+INVENTORY+");
    assert.deepEqual(filterJobs(jobs,query).map(j => j.name),["A","C"]);
    assert.equal(jobs[0].name,"C");
    for (const url of ["garbage","ftp://example.test","https://example.test/#part"])
        assert.equal(preview(url),"");
    assert.equal(preview("http://example.test"),"http://example.test/");
});

test("write timeout is ambiguous", () => {
    assert.match(diagnostic({method:"DELETE",error:"timeout"}),/unknown/);
});
