import test from "node:test";
import assert from "node:assert/strict";
import { wireText } from "../../src/KeepWarm/Client/editor.js";

test("Unchanged textarea values retain their original line endings and whitespace", () => {
    const original = " one\r\ntwo\rthree\n ";
    assert.equal(wireText(original, " one\ntwo\nthree\n "), original);
    assert.equal(wireText("a\r\nb", "a\nc"), "a\nc");
    assert.equal(wireText("a\r\nb", ""), "");
    assert.equal(wireText(null, "a\nb"), "a\nb");
    assert.equal(wireText(undefined, ""), "");
});
