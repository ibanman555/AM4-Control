const net = require('node:net');
const readline = require('node:readline');
const args = process.argv.slice(2);
function argument(name) { return args[args.indexOf(name) + 1]; }

const host = new WebSocket('ws://127.0.0.1:' + Number(argument('-port')));
const contexts = new Set();
let bridge, current = 'Offline', ready = false;

function feedback(context) {
  const numeric = typeof current === 'number';
  const payload = {
    caption: 'AMP Gain',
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
  if (!contexts.size) return;
  if (ready) { if (contexts.size) bridge.write('GET\n'); return; }
  if (bridge) return;
  const socket = net.createConnection('\\\\.\\pipe\\AM4-Control-Experimental-Display-v1');
  bridge = socket;
  socket.setEncoding('ascii');
  socket.on('connect', () => {
    ready = true;
    update('—');
    if (contexts.size) socket.write('GET\n');
  });
  const lines = readline.createInterface({ input: socket });
  // readline also emits a socket connection error on the interface.
  lines.on('error', () => socket.destroy());
  lines.on('line', line => {
    if (/^\d{1,4}$/.test(line) && Number(line) <= 1000) update(Number(line));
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
  const {event, action, context, payload} = msg;
  if (action !== 'com.ibanman555.am4-direct-gain.gain') return;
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
host.onclose = () => { clearInterval(timer); contexts.clear(); bridge?.destroy(); };
