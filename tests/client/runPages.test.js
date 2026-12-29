import test from "node:test";
import assert from "node:assert/strict";
import { combineRuns, exportUrl } from "../../src/KeepWarm/Client/runPages.js";

const rows = (start,count) => Array.from({length:count},(_,i) =>
    ({id:String(start-i),time:"2026-01-01T00:00:00Z"}));

test("Refresh retains a continuous older tail or starts a new cursor chain", () => {
    for (const cursor of [undefined,"older"]) {
        const prior = {items:rows(200,200),cursor};
        for (const arrivals of [0,1,99,100,101,120]) {
            const next = {items:rows(200+arrivals,100),cursor:"fresh"};
            const actual = combineRuns(prior,next,false,0);
            if (arrivals >= 100) assert.deepEqual(actual,next);
            else assert.deepEqual(actual,{items:rows(200+arrivals,200+arrivals),cursor});
        }
    }
});

test("Paging drops expired rows and duplicates and respects an exhausted fresh page", () => {
    const prior = {items:rows(4,4),cursor:"older"};
    prior.items[3].time = "2024-01-01T00:00:00Z";
    const floor = Date.parse("2025-01-01T00:00:00Z");
    const fresh = {items:rows(5,2),cursor:"first"};
    assert.deepEqual(combineRuns(prior,fresh,false,floor),{items:rows(5,4),cursor:"older"});
    assert.deepEqual(combineRuns(fresh,{items:rows(4,2)},true,floor),{items:rows(5,3),cursor:undefined});
    assert.deepEqual(combineRuns(prior,{items:[]},false,floor),{items:[]});
    assert.deepEqual(combineRuns(prior,fresh,false,Date.parse("2027-01-01T00:00:00Z")),fresh);
});

test("CSV uses the loaded window and filters without paging or summary flags", () => {
    const query = new URLSearchParams("jobId=A&portal=A%26B&code=503&from=old&cursor=1&includeSummary=true");
    const url = exportUrl(query,{from:"start",to:"end"});
    query.set("jobId","B");
    assert.equal(url,"/api/runs.csv?jobId=A&portal=A%26B&code=503&from=start&to=end");
    assert.equal(query.get("cursor"),"1");
});
