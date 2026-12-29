import test from "node:test";
import assert from "node:assert/strict";
import { capacity } from "../../src/KeepWarm/Client/capacity.js";
import { time } from "../../src/KeepWarm/Client/format.js";

test("Bulk preview explains the bottleneck and limits the list of simultaneous starts", () => {
    const starts = Array(20).fill("2026-01-03T10:00:00Z");
    const plan = {workers:8,free:8,staggerSeconds:0,peak:20,missed:12,starts};
    const prompt = capacity(plan);
    assert.match(prompt,/8\/8 workers free/);
    assert.match(prompt,/12 could miss/);
    assert.match(prompt,/17 more/);
    assert.match(capacity({...plan,free:7,missed:13}),/13 could miss/);
});

test("Editor shows the staggered first due time and the next two slots", () => {
    const starts = ["2026-01-03T10:00:20Z"];
    const preview = capacity({workers:8,free:7,staggerSeconds:20,peak:1,missed:0,starts},600);
    assert.ok(preview.includes(time(starts[0])));
    assert.ok(preview.includes(time("2026-01-03T10:10:20Z")));
    assert.ok(preview.includes(time("2026-01-03T10:20:20Z")));
    assert.doesNotMatch(preview,/could miss/);
});
