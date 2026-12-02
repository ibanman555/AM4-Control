const net = require('node:net');
const readline = require('node:readline');
const args = process.argv.slice(2);
function argument(name) { return args[args.indexOf(name) + 1]; }

const host = new WebSocket('ws://127.0.0.1:' + Number(argument('-port')));
let blockGainVisible = false;
const blocks = require('./blocks').blockView(host,argument('-pluginUUID'), {
  watch(visible) {
    if (blockGainVisible === visible) return;
    blockGainVisible = visible;
    if (visible) poll();
  },
  turn(ticks, parameter, address) {
    if (!ready || !Number.isInteger(ticks) || Math.abs(ticks) > 127) return false;
    if (!Number.isInteger(address) || address < 0 || address > 16383) return false;
    const command = address === 11 ? 'TURN ' : address === 12 ? 'BASS TURN ' : 'AMP ' + address + ' TURN ';
    bridge.write(command + ticks + '\n');
    return true;
  }
});
const contexts = new Set();
let bridge, current = 'Offline', ready = false;

function feedback(context) {
  const numeric = typeof current === 'number';
  const payload = {
    title: 'AMP Gain',
    value: numeric ? (current / 100).toFixed(2) : current,
    indicator: numeric ? current / 10 : 0
  };
  host.send(JSON.stringify({event: 'setFeedback', context, payload}));
}
function update(value) {
  if (value === current) return;
  current = value;
  for (const context of contexts) feedback(context);
}
function poll() {
  if (!contexts.size && !blockGainVisible) return;
  if (ready) { bridge.write('GET\n'); return; }
  if (bridge) return;
  const socket = net.createConnection('\\\\.\\pipe\\AM4-Control-Gain-v1');
  bridge = socket;
  socket.setEncoding('ascii');
  socket.on('connect', () => {
    ready = true;
    update('Reading');
    socket.write('GET\n');
  });
  const lines = readline.createInterface({ input: socket });
  // readline also emits a socket connection error on the interface.
  lines.on('error', () => socket.destroy());
  lines.on('line', line => {
    if (line === 'WAIT') update('Reading');
    else if (/^\d{1,4}$/.test(line) && Number(line) <= 1000) update(Number(line));
  });
  socket.on('error', () => socket.destroy());
  socket.on('close', () => {
    ready = false;
    bridge = undefined;
    update('Offline');
  });
}
host.onopen = () => host.send(JSON.stringify({
  event: argument('-registerEvent'), uuid: argument('-pluginUUID')
}));
host.onmessage = ({data}) => {
  const msg = JSON.parse(data);
  if (blocks.handle(msg)) return;
  const {event, action, context, payload} = msg;
  if (action !== 'com.ibanman555.am4-control.gain') return;
  if (event === 'willAppear') {
    contexts.add(context);
    feedback(context);
    poll();
  } else if (event === 'willDisappear') {
    contexts.delete(context);
  } else if (event === 'dialRotate' && contexts.has(context) && ready) {
    let ticks = payload.ticks;
    if (!Number.isSafeInteger(ticks) || Math.abs(ticks) > 127 || ticks === 0) return;
    bridge.write('TURN ' + ticks + '\n');
  }
};
const timer = setInterval(poll, 300);
host.onclose = () => { clearInterval(timer); blocks.close(); contexts.clear(); bridge?.destroy(); };
