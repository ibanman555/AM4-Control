const net = require('node:net');
const latency=require('./latency');
let pipeSequence=0;
const readline = require('node:readline');
const args = process.argv.slice(2);
function argument(name) { return args[args.indexOf(name) + 1]; }

const host = new WebSocket('ws://127.0.0.1:' + Number(argument('-port')));
let pipeStatus='waiting';
const replies=[];
let replyLogCount=0;
function writeCommand(command){
  const item={command,pipeId:++pipeSequence,turnId:latency.currentTurn(),sentMs:latency.now()};
  replies.push(item);
  latency.record('pipe_send',{...item,pending:replies.length,bufferedBytes:bridge.writableLength});
  const accepted=bridge.write(command+'\n');
  if(!accepted)latency.record('pipe_backpressure',{pipeId:item.pipeId,bufferedBytes:bridge.writableLength});
}
let blockGainVisible = false;
const blocks = require('./blocks').blockView(host,argument('-pluginUUID'), {
  watch(visible) {
    if (blockGainVisible === visible) return;
    blockGainVisible = visible;
    if (visible) poll();
    else if (!contexts.size) bridge?.destroy();
  },
  status:()=>pipeStatus,
  send(command) {
    if (!ready || !managed.isActive()) return false;
    writeCommand(command);
    return true;
  },
}, require('./direct').directDials);
const contexts = new Set();
let bridge, current = 'Offline', ready = false;
const managed=require('./managed').manager({host,blocks,disconnect:()=>bridge?.destroy()});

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
  if (!contexts.size && !blockGainVisible) return;
  if (ready) { if (contexts.size) writeCommand('GET'); return; }
  if (bridge) return;
  const socket = net.createConnection('\\\\.\\pipe\\AM4-Control-Gain-v1');
  bridge = socket;
  socket.setEncoding('ascii');
  socket.on('connect', () => {
    pipeStatus='connected';
    ready = true;
    update('Reading');
    if (contexts.size) writeCommand('GET');
  });
  const lines = readline.createInterface({ input: socket });
  // readline also emits a socket connection error on the interface.
  lines.on('error', () => socket.destroy());
  lines.on('line', line => {
    const item=replies.shift(), command=item?.command;
    latency.record('pipe_reply',{pipeId:item?.pipeId,turnId:item?.turnId,command,line,elapsedMs:item?latency.now()-item.sentMs:null,pending:replies.length});
    if(command && command!=='GET' && replyLogCount++<500){
      const path=require('node:path').join(require('node:os').tmpdir(),'AM4-Response-Test.log');
      require('node:fs').appendFile(path,new Date().toISOString()+' command='+command+' bridgeReply='+line+'\n',()=>{});
    }
    if (line === 'WAIT') update('Reading');
    else if (/^\d{1,4}$/.test(line) && Number(line) <= 1000) update(Number(line));
  });
  socket.on('error', err => {pipeStatus=err.code || 'connection error';socket.destroy();});
  socket.on('close', () => {
    replies.length=0;
    if(pipeStatus==='connected')pipeStatus='disconnected';
    ready = false;
    bridge = undefined;
    update('Offline');
  });
}
host.onopen = () => { host.send(JSON.stringify({
  event: argument('-registerEvent'), uuid: argument('-pluginUUID')
})); managed.startRouter(); };
host.onmessage = ({data}) => {
  const msg = JSON.parse(data);
  if(msg.event==='dialRotate')latency.record('encoder_event',{context:msg.context,action:msg.action,ticks:msg.payload?.ticks,pressed:msg.payload?.pressed});
  if (managed.handle(msg)) return;
  const {event, action, context, payload} = msg;
  if (action !== 'com.ibanman555.am4-control-response-test.gain') return;
  if (event === 'willAppear') {
    if (!contexts.size) managed.startRouter();
    contexts.add(context);
    feedback(context);
    poll();
  } else if (event === 'willDisappear') {
    contexts.delete(context);
    if (!contexts.size && !blockGainVisible) bridge?.destroy();
  } else if (event === 'dialRotate' && contexts.has(context) && ready) {
    let ticks = payload.ticks;
    if (!Number.isSafeInteger(ticks) || Math.abs(ticks) > 127 || ticks === 0) return;
    writeCommand('TURN '+ticks);
  }
};
const timer = setInterval(poll, 300);
host.onclose = () => { clearInterval(timer); managed.close(); blocks.close(); contexts.clear(); bridge?.destroy(); latency.flush(); };
