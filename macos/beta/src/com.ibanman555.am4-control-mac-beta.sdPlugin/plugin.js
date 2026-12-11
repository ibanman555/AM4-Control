'use strict';
// Read-only Stream Deck smoke test. No MIDI API, no write command path.
const fs = require('node:fs'), os = require('node:os'), path = require('node:path');
const folder = path.join(os.homedir(),'Library','Application Support','AM4-Control-Mac-Beta');
const prefix = 'com.ibanman555.am4-control-mac-beta.';
function routeState(status,now=Date.now()) {
  if (!status || status.version !== '0.1.0' || !Number.isFinite(status.time) || Math.abs(now-status.time*1000)>5000) return 'OFFLINE';
  if (status.state==='starting') return 'STARTING';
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
  const logFile=path.join(folder,'streamdeck-beta.log');
  function log(line){try{fs.mkdirSync(folder,{recursive:true,mode:0o700});if(fs.existsSync(logFile)&&fs.statSync(logFile).size>=1024*1024)return;fs.appendFileSync(logFile,`${new Date().toISOString()} ${line}\n`,{mode:0o600});}catch(e){console.error('Beta log:',e.message);}}
  const views=new Map();let host,timer,again,done=false;
  function send(obj){if(host?.readyState===WebSocket.OPEN)host.send(JSON.stringify(obj));}
  function render(context,v){
    let status;try{status=JSON.parse(fs.readFileSync(path.join(folder,'status.json'),'utf8'));}catch{}
    const state=routeState(status),title=v.dial?'DIAL TEST':`ROUTER\n${state}`;
    const data=v.dial?{title:'DIAL TEST',value:String(v.ticks)}:{title};
    const text=JSON.stringify(data);if(v.last===text)return;v.last=text;
    if(v.dial)send({event:'setFeedback',context,payload:data});else send({event:'setTitle',context,payload:{title,target:0}});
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
        updateDial(v,m.event,m.payload);render(m.context,v);
        log(`dial ${m.event}${m.event==='dialRotate'?' ticks='+String(Number(m.payload?.ticks))+' total='+v.ticks:''}`);
      }else if(!v.dial&&m.event==='keyUp'){v.last='';render(m.context,v);log('route keyUp');}
    });
    host.addEventListener('error',()=>log('host websocket error'));
    host.addEventListener('close',()=>{views.clear();log('host closed');if(!done){clearTimeout(again);again=setTimeout(connect,1000);}});
  }
  timer=setInterval(()=>{for(const [ctx,v] of views)render(ctx,v);},500);
  function stop(){done=true;clearInterval(timer);clearTimeout(again);try{host?.close();}catch{};process.exit(0);}
  process.on('SIGINT',stop);process.on('SIGTERM',stop);connect();
}
module.exports={routeState,updateDial};
if(require.main===module)start();
