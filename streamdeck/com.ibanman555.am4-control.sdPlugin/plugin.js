const net = require('node:net');
const readline = require('node:readline');
const args = process.argv.slice(2);
function argument(name) { return args[args.indexOf(name) + 1]; }

const host = new WebSocket('ws://127.0.0.1:' + Number(argument('-port')));
let blockGainVisible = false, learnReply;
const blocks = require('./blocks').blockView(host,argument('-pluginUUID'), {
  watch(visible) {
    if (blockGainVisible === visible) return;
    blockGainVisible = visible;
    if (visible) poll();
  },
  send(command) {
    if (!ready) return false;
    bridge.write(command+'\n');
    return true;
  },
  request(command, callback) {
    if (!ready || learnReply) { callback('OFFLINE'); return; }
    const timer=setTimeout(()=>{ if (learnReply) bridge?.destroy(); },2500);
    learnReply=line=>{clearTimeout(timer);learnReply=undefined;callback(line);};
    bridge.write(command+'\n');
  }
}, require('./direct').directDials);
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
  if (ready) { if (contexts.size) bridge.write('GET\n'); return; }
  if (bridge) return;
  const socket = net.createConnection('\\\\.\\pipe\\AM4-Control-Gain-v1');
  bridge = socket;
  socket.setEncoding('ascii');
  socket.on('connect', () => {
    ready = true;
    update('Reading');
    if (contexts.size) socket.write('GET\n');
  });
  const lines = readline.createInterface({ input: socket });
  // readline also emits a socket connection error on the interface.
  lines.on('error', () => socket.destroy());
  lines.on('line', line => {
    if (line.startsWith('LEARN ') && learnReply) { learnReply(line); return; }
    if (line === 'WAIT') update('Reading');
    else if (/^\d{1,4}$/.test(line) && Number(line) <= 1000) update(Number(line));
  });
  socket.on('error', () => socket.destroy());
  socket.on('close', () => {
    ready = false;
    learnReply?.('OFFLINE');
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
