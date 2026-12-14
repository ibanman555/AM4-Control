'use strict';
// DirectDial resolution and choice of relative controls come from the exact
// .53 direct.js. Only replace the old private GET/seed/forwarding transport.
const {resolve}=require('./controls');
const {record,now}=require('./latency');
function target(s){
  if(!s || !Number.isInteger(s.preset)||s.selected<0||!s.identity)return null;
  return JSON.stringify([s.preset,s.selected,s.identity,s.model,s.section,s.channel,s.scene,
    s.slots,s.params.map(p=>[p.id,p.name,p.cabSide,p.enabled!==false])]);
}
function accelerate(previous,ticks,at){
  let streak=previous && at-previous.at<110 && Math.sign(ticks)===previous.sign?previous.streak:0;
  const sign=Math.sign(ticks);
  let delta=0;
  for(let i=0;i<Math.abs(ticks);i++){
    streak=Math.min(20,streak+1);
    delta+=sign*(streak>=12?20:streak>=8?10:streak>=5?5:streak>=3?2:1);
  }
  return {at,sign,delta,streak};
}
function parse(command){
  let m=/^(?:(BASS|AMP (\d+)) )?TURN (-?\d+)$/.exec(command);
  if(m)return {block:58,address:m[2]?+m[2]:m[1]?12:11,ticks:+m[3]};
  m=/^DIRECT (\d+) (\d+) ([2357]) (\d+)$/.exec(command);
  if(m)return {block:+m[1],address:+m[2],action:+m[3],count:+m[4]};
}
const caption=v=>String(v??'').replace(/\s/g,'').replace(',','.').replace('−','-').toLowerCase();
function motion(clock=now){
  let key,readyAt=0,lastEdit=new Map();
  const samples=new Map(),motion=new Map(),pending=new Map();
  function reset(reason){
    key=null;samples.clear();motion.clear();pending.clear();lastEdit.clear();
    record('cache_reset',{reason});
  }
  function observe(s){
    const next=target(s);
    if(next!==key){reset('view');key=next;readyAt=clock();record('view',{key});}
    if(!key)return;
    for(const [index,p] of s.params.entries()){
      if(lastEdit.has(index)&&lastEdit.get(index)===p.value)continue;
      const old=lastEdit.get(index);lastEdit.set(index,p.value);
      const {block,address}=resolve(s,p);
      record('edit_value',{index,block,address,name:p.name,old,value:p.value,model:s.model,preset:s.preset,channel:s.channel,scene:s.scene});
    }
  }
  function sent(id,started){
    if(!Number.isSafeInteger(started)||started<=0)return;
    for(const w of pending.values())if(w.id===id)w.started=started;
  }
  function receive(frame,index,arrival){
    if(!key||clock()-readyAt<15)return;
    const {block,address,action,value,caption:text}=frame,k=block+'/'+address;
    const t=clock(),sample=samples.get(k),wait=pending.get(k);
    if(sample?.value===value && sample?.action===action && t-sample.at<20)
      record('duplicate_sample',{index,k,action,delta:t-sample.at});
    // Match by address/action/time only for measurement. It isn't a transaction ID.
    let following=false;
    if(wait && action===wait.action && t-wait.at<100){
      const inRange=wait.expect===undefined || Math.abs(wait.expect-value)<=1;
      record('candidate_response',{index,k,action,id:wait.id,turnId:wait.turnId,elapsedMs:t-wait.at,expected:wait.expect,value,inRange,text});
      if(--wait.remaining>0)return;
      pending.delete(k);
      following=inRange && !wait.overlap && wait.remaining===0;
    }else if(wait && t-wait.at<100)return;
    if(!Number.isInteger(value)||value<0||value>1000 || !text || action===7)return;
    // Ordinary display responses may be snapshots taken before an overlapping write.
    // They can seed only when the freshly validated Edit caption also agrees.
    if(action===13 && sample?.following && t-sample.at<110 && sample.value===value)return;
    samples.set(k,{at:t,value,text,action,following});
    // Only a matching numeric SET response can lead the screen. The native
    // timestamps order the frame after the send on the same clock. An early
    // RX, unsolicited frame, nudge, missing send result or overlap stays on
    // the normal Edit display path. Never expose a requested/predicted value.
    if(following && action===2 && wait.expect===value && wait.turn &&
       t-wait.at<40 && Number.isSafeInteger(arrival) && arrival>wait.started &&
       /^[+−-]?\d/.test(text)){
      return {turn:wait.turn,key,block,address,text,index,id:wait.id};
    }
  }
  function expire(){
    for(const [k,w] of pending)if(clock()-w.at>=120){
      record('response_timeout',{id:w.id,k,turnId:w.turnId,remaining:w.remaining});pending.delete(k);samples.delete(k);motion.delete(k);
    }
  }
  function prepare(command,id,turn){
    if(/^PRESET (\d+)$/.test(command)){reset('preset');return command;}
    const info=parse(command);
    if(!info)return null;
    const {block,address,ticks}=info,k=block+'/'+address,t=clock();
    const prev=pending.get(k);
    let action=info.action,remaining=info.count,expect;
    if(ticks!==undefined){
      if(!Number.isInteger(ticks)||Math.abs(ticks)>127||!ticks||!key||!turn)return null;
      const sample=samples.get(k),prior=motion.get(k),step=accelerate(prior,ticks,t);
      motion.set(k,step);
      // A normalized value has to come from a validated physical display frame.
      // During a burst Edit may be behind. Reuse only a very recent matching
      // observation. Never advance from our last commanded (predicted) value.
      const active=sample?.following && t-sample.at<110 && prior && t-prior.at<110;
      const aligned=sample && t-sample.at<250 && caption(sample.text)===caption(turn.value);
      if(!prev && (aligned || active)){
        expect=Math.max(0,Math.min(1000,sample.value+step.delta));
        command='SET '+address+' '+expect;action=2;remaining=1;
      }else{
        // One relative step per detent until a seed can be verified.
        action=ticks>0?3:5;remaining=Math.abs(ticks);
        command='DIRECT 58 '+address+' '+action+' '+remaining;
      }
      record('motion',{id,k,ticks,step,expect,mode:action===2?'confirmed':'relative',sampleAge:sample?t-sample.at:null});
    }
    if(prev)record('overlap',{id,k,previous:prev.id,age:t-prev.at});
    pending.set(k,{id,turn:expect!==undefined?turn:null,turnId:turn?.traceId,at:t,remaining,action,expect,overlap:!!prev});
    samples.delete(k);
    return command;
  }
  return {reset,observe,prepare,sent,receive,expire};
}
module.exports={target,accelerate,motion,parse};
