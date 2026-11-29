import { test } from "node:test";
import assert from "node:assert/strict";
import { MidiRouter } from "../src/router.mjs";
function port() {
  const listeners = new Set(), sent = [];
  return { sent, send: bytes => sent.push([...bytes]), subscribe(fn) {
    listeners.add(fn); return () => listeners.delete(fn);
  }, receive(bytes) { for (const fn of listeners) fn(bytes); } };
}
test("routes complete SysEx both ways without echo or mutation", () => {
  const hardware = port(), editor = port(), observed = [];
  const router = new MidiRouter({ hardware, editor, observe: (direction, bytes) => observed.push([direction, [...bytes]]) });
  router.start(); router.start();
  const request = [240,0,1,116,21,1,247], reply = [240,0,1,116,21,2,247];
  editor.receive(request); hardware.receive(reply);
  assert.deepEqual(hardware.sent, [request]);
  assert.deepEqual(editor.sent, [reply]);
  assert.deepEqual(observed, [["editor",request],["hardware",reply]]);
  router.stop(); editor.receive(request);
  assert.equal(hardware.sent.length, 1);
});
