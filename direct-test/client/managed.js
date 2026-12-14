'use strict';
const {spawn}=require('node:child_process'), path=require('node:path');
const readline=require('node:readline');
const log=require('./latency');
const {motion}=require('./motion');
const {refreshWindow}=require('./refresh');
const prefix='com.ibanman555.am4-control-direct-test.';
const roles=new Set(['param','slot','back','preset-up','preset-down','tuner','gain']);
function embedded(onState,launch=spawn,fixture=false){
  let wanted=false,child,stopping=false,epoch=0,sequence=0,state='inactive',timer,closing=false;
  const pending=new Map(),cache=motion(),refresh=refreshWindow();
  let onReadback;
  function status(next){
    if(next===state)return;
    state=next;
    log.record('engine_state',{state,epoch});
    refresh.reset();cache.reset(next);pending.clear();
    onState(next);
  }
  function line(s){
    if(stopping)return;
    const [tag,a,b,c,d,us]=s.split(' ');
    if(tag==='START'){log.start(a==='log');log.record('engine_start',{pid:child.pid});}
    if(tag==='BUSY')status('busy');
    if(tag==='WAIT')status(({standalone:'Stop old router',service:'Check MidiSrv',access:'Check MIDI sharing',ambiguous:'Check AM4 ports',ports:'Connect AM4 USB'})[a]||'Connecting to AM4');
    if(tag==='ONLINE'){epoch=+a;status('connected');}
    if(tag==='OFFLINE' && epoch===+a){epoch=0;status('reconnecting');}
    if(tag==='RESET'&&epoch===+a){refresh.reset();cache.reset('physical preset');onState('reset');}
    if(tag==='MARK'&&epoch===+a&&epoch)refresh.mark(+b,+c,+d,+us);
    if(tag==='RX'&&epoch===+a && epoch){
      try{
        const sample=cache.receive(JSON.parse(s.slice(s.indexOf('{'))),+b,+c);
        if(sample)onReadback?.(sample);
      }
      catch{log.record('rejected_rx',{seq:b});}
    }
    if(tag==='REPLY'){
      const item=pending.get(+a);
      if(!item||item.epoch!==+b){log.record('stale_reply',{id:+a,epoch:+b});return;}
      pending.delete(+a);
      log.record('pipe_reply',{...item,status:c,count:+d,elapsedMs:log.now()-item.sentMs});
      if(c!=='sent')cache.reset('transport '+c);
      else if(+d===1)cache.sent(+a,+us);
    }
  }
  function start(){
    wanted=true;
    if(child||closing||stopping)return;
    clearTimeout(timer);
    status('starting');
    const proc=launch(path.join(__dirname,'engine','AM4-Direct-Engine.exe'),[fixture?'--fixture':'--owner',String(process.pid)],
      {windowsHide:true,stdio:['pipe','pipe','ignore'],shell:false});
    child=proc;
    const input=readline.createInterface({input:proc.stdout});
    input.on('error',()=>proc.kill());
    input.on('line',s=>{if(child===proc)line(s);});
    proc.stdin.on('error',()=>proc.kill());
    proc.on('error',e=>log.record('engine_error',{code:e.code}));
    proc.on('close',async code=>{
      if(proc!==child)return;
      clearTimeout(timer);
      closing=true;child=undefined;epoch=0;
      log.record('engine_exit',{code});
      const reopen=stopping;
      stopping=false;
      if(code!==5 || !wanted)status(wanted?'disconnected':'inactive');
      await log.end();closing=false;
      if(wanted)timer=setTimeout(start,reopen?0:1000);
    });
  }
  function stop(){
    wanted=false;clearTimeout(timer);
    epoch=0;status('inactive');
    if(!child)return;
    const proc=child;
    if(!stopping){stopping=true;log.record('engine_stop');proc.stdin.end('STOP\n');}
    timer=setTimeout(()=>{if(child===proc)proc.kill();},1800);
  }
  const reject=(reason,command)=>{log.record('rejected',{reason,command});return false;};
  function send(command){
    const turn=log.turn(),t=log.now();
    if(!wanted||!child||!epoch||stopping||state!=='connected')return reject('offline',command);
    if(!child.stdin.writable||child.stdin.writableLength>0 || pending.size>=4)return reject('backpressure',command);
    const budget=turn?100-(t-turn.traceFirstMs):100;
    if(budget<1)return reject('expired',command);
    cache.expire();
    const id=++sequence,wire=cache.prepare(command,id,turn);
    if(!wire)return reject('no validated target',command);
    const item={id,turnId:turn?.traceId,firstEventMs:turn?.traceFirstMs,epoch,command,wire,sentMs:log.now()};
    pending.set(id,item);
    child.stdin.write(id+' '+epoch+' '+(Date.now()+Math.floor(budget))+' '+wire+'\n');
    log.record('pipe_send',{...item,pending:pending.size});
    return true;
  }
  const watch=setInterval(()=>{
    cache.expire();
    for(const [id,item] of pending)if(log.now()-item.sentMs>250){
      log.record('command_timeout',{id});pending.delete(id);cache.reset('timeout');
      if(child&&!stopping)child.kill();
    }
  },60);watch.unref();
  return {start,stop,onReadback(fn){onReadback=fn;},status:()=>state,send,waitForRefresh:refresh.wait,observe:cache.observe,reset:cache.reset,watch(){},
    close(){clearInterval(watch);stop();}};
}
function manager(blocks,engine){
  const views=new Map(),leaving=new Set();
  let closed=false,timer,active=false;
  function sync(){
    clearTimeout(timer);
    const next=!closed&&[...views.values()].some(v=>v.action!==prefix+'gain'&&!leaving.has(v.device));
    if(active===next)return;
    active=next;
    if(next)engine.start();else engine.stop();
  }
  function handle(m){
    if(closed||!m.action?.startsWith(prefix))return;
    const role=m.action.slice(prefix.length),{event,device,context}=m;
    if(role==='open'){
      if(event==='keyUp'){leaving.delete(device);blocks.handle(m);}
      if(event==='willAppear' && leaving.has(device) && ![...views.values()].some(v=>v.device===device))leaving.delete(device);
      return;
    }
    if(!roles.has(role))return;
    if(event==='willDisappear'){
      views.delete(context);blocks.handle(m);
      if(![...views.values()].some(v=>v.device===device))leaving.delete(device);
      // Stream Deck tears down a page before delivering the new page's contexts.
      clearTimeout(timer);timer=setTimeout(sync,250);timer.unref?.();return;
    }
    if(event==='willAppear'){
      if(leaving.has(device))return;
      views.set(context,m);blocks.handle(m);sync();return;
    }
    if(!views.has(context)||leaving.has(device))return;
    if(role==='back'&&event==='keyUp'){
      leaving.add(device);sync();blocks.handle(m);return;
    }
    if(engine.status()==='connected')blocks.handle(m);
    else if(event==='dialRotate')log.record('rejected',{reason:engine.status(),ticks:m.payload?.ticks});
  }
  function remove(device){
    for(const m of views.values())if(m.device===device)handle({...m,event:'willDisappear'});
    leaving.delete(device);sync();
  }
  return {handle,remove,close(){if(closed)return;closed=true;clearTimeout(timer);views.clear();engine.close();blocks.close();}};
}
module.exports={embedded,manager,prefix};
