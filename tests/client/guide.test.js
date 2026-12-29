import assert from "node:assert/strict";
import test from "node:test";
import { firstVisit } from "../../src/KeepWarm/Client/guide.js";
import { topics } from "../../src/KeepWarm/Client/topics.js";

test("Pip remembers only the first completed visit", () => {
    const stored = new Map();
    const win = {localStorage:{
        getItem:key => stored.get(key) ?? null,
        setItem:(key,value) => stored.set(key,value)
    }};
    assert.equal(firstVisit(win),true);
    assert.equal(firstVisit(win),false);
    assert.deepEqual([...stored],[["keepwarm.pip.seen","1"]]);
});

test("Blocked storage leaves the tour available on demand", () => {
    assert.equal(firstVisit({get localStorage() { throw new Error("blocked"); }}),false);
    assert.equal(firstVisit({localStorage:{getItem:()=>null,setItem:()=>{throw new Error("full");}}}),false);
});

test("Read-only tours omit controls reserved for administrators", () => {
    const viewer = topics(true,false);
    const admin = topics(false,false);
    for (const page of ["dashboard","jobs","job","history","run"]) {
        assert.ok(viewer[page].length > 0);
        for (const step of viewer[page]) {
            assert.ok(!step.sample);
            assert.ok(!["#add","#settings","#manage-jobs","#run-once"].includes(step.target));
        }
    }
    assert.ok(admin.dashboard[0].sample);
    assert.ok(admin.jobs[0].sample);
});
