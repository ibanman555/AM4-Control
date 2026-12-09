const fs=require('node:fs'),path=require('node:path');
const {spawn}=require('node:child_process');
const prefix='com.ibanman555.am4-control-response-test.';
const roles=new Set(['slot','param','back','preset-up','preset-down','tuner']);
// Profile lifecycle only. Task Scheduler owns the router independently.
function manager({host,blocks,disconnect,base=path.join(process.env.LOCALAPPDATA||require('node:os').tmpdir(),'AM4-Control'),launch=spawn}){
  const views=new Map(),active=new Set(),leaving=new Set();
  let closed=false,enabled=false;
  const disappearTimers=new Map();
  function cancel(device){clearTimeout(disappearTimers.get(device));disappearTimers.delete(device);}
  const trace=s=>{try{fs.mkdirSync(base,{recursive:true});fs.appendFileSync(path.join(base,'Persistent-Plugin.log'),new Date().toISOString()+' '+s+'\n')}catch{}};
  function sync(){const next=!closed&&active.size>0;if(next===enabled)return;enabled=next;blocks.setEnabled(next);if(!next)disconnect();trace(next?'profile active':'profile inactive; router untouched');}
  function startRouter(){
    if(closed)return;
    try{const child=launch(path.join(process.env.SystemRoot||'C:\\Windows','System32','schtasks.exe'),['/Run','/TN','AM4 Control Router'],{windowsHide:true,stdio:'ignore'});child.on('error',e=>trace('router task launch error '+e));child.on('exit',code=>trace('router task run exit='+code));child.unref?.();}catch(e){trace('router task launch error '+e);}
  }
  function handle(m){
    if(!m.action?.startsWith(prefix))return false;
    const role=m.action.slice(prefix.length),{event,device,context}=m;
    if(role==='open'){
      if(event==='keyUp'&&!closed){cancel(device);leaving.delete(device);active.add(device);sync();startRouter();blocks.handle(m);}
      return true;
    }
    if(!roles.has(role))return false;
    if(event==='willAppear'){
      cancel(device);views.set(context,m);if(!leaving.has(device)){active.add(device);sync();}blocks.handle(m);return true;
    }
    if(event==='willDisappear'){
      views.delete(context);blocks.handle(m);
      if(![...views.values()].some(v=>v.device===device)){cancel(device);if(leaving.has(device)){active.delete(device);leaving.delete(device);sync();}else{const timer=setTimeout(()=>{disappearTimers.delete(device);if(![...views.values()].some(v=>v.device===device)){active.delete(device);sync();}},2000);timer.unref?.();disappearTimers.set(device,timer);}}
      return true;
    }
    if(role==='back'&&event==='keyUp'){
      cancel(device);leaving.add(device);active.delete(device);sync();blocks.handle(m);return true;
    }
    if(enabled&&active.has(device)&&!leaving.has(device))blocks.handle(m);
    return true;
  }
  blocks.setEnabled(false);trace('AM4 Control 0.2.51 persistent router client started');
  return {handle,startRouter,isActive:()=>enabled&&!closed,close(){if(closed)return;closed=true;for(const timer of disappearTimers.values())clearTimeout(timer);disappearTimers.clear();active.clear();sync();trace('Stream Deck closed; router untouched');}};
}
module.exports={manager};
