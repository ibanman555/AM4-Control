import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { PassThrough } from 'node:stream';
import readline from 'node:readline';
import vm from 'node:vm';

test('visible Gain dial retries after a missing pipe and reads the bridge value', () => {
  let host, poll, socket;
  const feedback = [];
  class Host {
    constructor() { host = this; }
    send(message) { feedback.push(JSON.parse(message).payload.value); }
  }
  const net = { createConnection() { socket = new PassThrough(); return socket; } };
  const plugin = new URL('../streamdeck/com.ibanman555.am4-control.sdPlugin/plugin.js', import.meta.url);
  vm.runInNewContext(readFileSync(plugin, 'utf8'), {
    WebSocket: Host, process: { argv: [] },
    require: name => name === './blocks' ? {blockView: () => ({handle: () => false, close() {}})} : name === 'node:net' ? net : readline,
    setInterval: fn => { poll = fn; }, clearInterval() {}
  });
  host.onmessage({data: JSON.stringify({
    event: 'willAppear', action: 'com.ibanman555.am4-control.gain', context: 'dial1'
  })});
  const first = socket;
  first.emit('error', Object.assign(new Error('missing pipe'), {code: 'ENOENT'}));
  first.emit('close');
  poll();
  assert.notEqual(socket, first);
  socket.emit('connect');
  socket.emit('data', '355\n');
  assert.deepEqual(feedback, ['Offline', 'Reading', '3.55']);
});
