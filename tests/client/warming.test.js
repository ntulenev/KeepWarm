import test from "node:test";
import assert from "node:assert/strict";
import { elapsed, reason } from "../../src/KeepWarm/Client/warming.js";

test("Scheduled evidence separates uncertain coverage from HTTP and capacity failures", () => {
    assert.equal(reason({reason:"gap"}),"Recent scheduled results missing");
    assert.equal(reason({reason:"history"}),"History writer unavailable");
    assert.equal(reason({reason:"waiting"}),"Waiting for a scheduled check");
    assert.equal(reason({reason:"delayed"}),"Scheduler ran late");
    assert.equal(reason({reason:"http"}),"Unexpected HTTP status");
    assert.equal(reason({reason:"busy"}),"Previous attempt still running");
    assert.equal(reason({reason:"timeout"}),"Request timed out");
    assert.equal(reason({reason:"capacity"}),"Worker pool full");
});

test("Time since scheduled success uses the server clock", () => {
    const now = "2026-01-03T10:00:00Z";
    assert.equal(elapsed(now,null),"No recorded success");
    assert.equal(elapsed(now,now),"Just now");
    assert.equal(elapsed(now,"2026-01-03T09:50:00Z"),"10 min ago");
    assert.equal(elapsed(now,"2026-01-03T08:30:00Z"),"1 h ago");
    assert.equal(elapsed(now,"2026-01-01T10:00:00Z"),"2 d ago");
});
