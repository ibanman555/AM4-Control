'use strict';
// Read-only Stream Deck smoke test. No MIDI API, no write command path.
const fs = require('node:fs'), os = require('node:os'), path = require('node:path');
const {PriorityDiscovery}=require('./encoder-policy');
const {createTrace}=require('./diagnostic-trace');
const folder = path.join(os.homedir(),'Library','Application Support','AM4-Control-Mac-Beta');
const prefix = 'com.ibanman555.am4-control-mac-beta.';
function routeState(status,now=Date.now()) {
  if (!status || status.version !== '0.1.1' || !Number.isFinite(status.time) || Math.abs(now-status.time*1000)>5000) return 'OFFLINE';
  if (status.state==='starting') return 'STARTING';
  if (status.state==='waiting') return 'WAIT USB';
  if (status.state!=='connected' || status.sendError!==0) return 'OFFLINE';
  if (status.editorLists>0 && status.hardwareLists>0) return 'BOTH WAYS';
  return 'WAIT MIDI';
}
function updateDial(v,event,payload={}) {
  if(event==='dialRotate' && Number.isInteger(payload.ticks) && Math.abs(payload.ticks)<=1000) v.ticks=Math.max(-99999,Math.min(99999,v.ticks+payload.ticks));
  if(event==='dialDown') v.ticks=0;
  return v;
}
function start() {
  function argument(name){const i=process.argv.indexOf(name);return i>=0?process.argv[i+1]:undefined;}
  const port=Number(argument('-port')),registerEvent=argument('-registerEvent'),uuid=argument('-pluginUUID');
  if(!Number.isInteger(port)||port<1||port>65535||!registerEvent||!uuid)throw Error('Launch from Stream Deck only.');
  if(process.platform!=='darwin')throw Error('This diagnostic is macOS only.');
  fs.mkdirSync(folder,{recursive:true,mode:0o700});
  const logFile=path.join(folder,'streamdeck-beta.log');
  const trace=createTrace(folder);let traceId=0,logCount=0;
  function log(line){if(++logCount>8000)return;fs.appendFile(logFile,`${new Date().toISOString()} ${line}\n`,{mode:0o600},e=>{if(e)console.error('Beta log:',e.message);});}
  const views=new Map();let host,timer,again,done=false,cachedStatus=null,liveFlight=false;
  function send(obj){if(host?.readyState!==WebSocket.OPEN)return false;host.send(JSON.stringify(obj));return true;}
  function render(context,v,id){
    const state=routeState(cachedStatus),title=v.dial?'DIAL TEST':`ROUTER\n${state}`;
    const data=v.dial?{title:'DIAL TEST',value:String(v.ticks)}:{title};
    const text=JSON.stringify(data);if(v.last===text)return;let sent;
    if(v.dial)sent=send({event:'setFeedback',context,payload:data});else sent=send({event:'setTitle',context,payload:{title,target:0}});
    if(sent){v.last=text;if(id)trace.record('display_send',{id,total:v.ticks});}
  }
  function showStatus(){for(const [ctx,v] of views)if(!v.dial)render(ctx,v);}
  async function readStatus(){try{return JSON.parse(await fs.promises.readFile(path.join(folder,'status.json'),'utf8'));}catch{return null;}}
  function completeStatus(s){return s?.version==='0.1.1'&&Number.isFinite(s.time)&&Math.abs(Date.now()-s.time*1000)<=5000&&['starting','waiting','connected','stopped','failed'].includes(s.state);}
  // Validated asynchronous heartbeat stays cheap during motion. Routine
  // discovery is deferred by the .53 policy; no automatic AX scan yet.
  const discovery=new PriorityDiscovery({now:trace.now,read:async()=>{const value=await readStatus();return {complete:completeStatus(value),value};},apply:value=>{cachedStatus=value;showStatus();},feedback:()=>{},record:trace.record});
  async function heartbeat(){
    if(done||!views.size||liveFlight||discovery.flight)return;
    liveFlight=true;const generation=discovery.generation;
    try{const s=await readStatus();if(done||generation!==discovery.generation)return;
      if(!completeStatus(s)){if(discovery.hasFeedback)discovery.invalidate();cachedStatus=null;}else cachedStatus=s;
      showStatus();
    }finally{liveFlight=false;}
  }
  function connect(){
    if(done)return;
    host=new WebSocket(`ws://127.0.0.1:${port}`);
    host.addEventListener('open',()=>{send({event:registerEvent,uuid});log('registered');});
    host.addEventListener('message',ev=>{
      let m;try{m=JSON.parse(ev.data);}catch{return;}
      if(typeof m.context!=='string'||typeof m.action!=='string'||!m.action.startsWith(prefix))return;
      const action=m.action.slice(prefix.length);
      if(!['route','dial'].includes(action))return;
      if(m.event==='willAppear'){const v={dial:action==='dial',ticks:0,last:''};views.set(m.context,v);render(m.context,v);log(`${action} appear`);return;}
      if(m.event==='willDisappear'){views.delete(m.context);log(`${action} disappear`);return;}
      const v=views.get(m.context);if(!v)return;
      if(v.dial&&['dialRotate','dialDown','dialUp','touchTap'].includes(m.event)){
        if(m.event==='dialRotate'){const id=++traceId;const ticks=m.payload?.ticks;trace.record('encoder_event',{id,ticks});discovery.motion(()=>{const before=v.ticks;updateDial(v,m.event,m.payload);trace.record('diagnostic_dispatch',{id,ticks,accepted:Number.isInteger(ticks)&&Math.abs(ticks)<=1000,delta:v.ticks-before,total:v.ticks});render(m.context,v,id);});}else{updateDial(v,m.event,m.payload);render(m.context,v);log('dial '+m.event);}
      }else if(!v.dial&&m.event==='keyUp'){v.last='';render(m.context,v);log('route keyUp');}
    });
    host.addEventListener('error',()=>log('host websocket error'));
    host.addEventListener('close',()=>{views.clear();discovery.invalidate();log('host closed');if(!done){clearTimeout(again);again=setTimeout(connect,1000);}});
  }
  timer=setInterval(()=>{if(!views.size||liveFlight)return;const p=discovery.pump();p.catch(()=>{});if(!discovery.flight)heartbeat().catch(()=>{});},250);
  async function stop(){if(done)return;done=true;clearInterval(timer);clearTimeout(again);discovery.stop();try{host?.close();}catch{};await trace.close();process.exit(0);}
  process.on('SIGINT',stop);process.on('SIGTERM',stop);connect();
}
module.exports={routeState,updateDial};
if(require.main===module)start();
