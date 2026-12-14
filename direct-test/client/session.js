'use strict';
const log=require('./latency');
const phases=['script','uia','helper','catalog','ready'];
// The process can take longer than a normal UIA call to load, especially
// just after installation. Only a new, ordered stage advances the deadline.
function startClock(now=log.now){
  const born=now();let phase=-1,last=born;
  return {advance(name){
    if(phases[phase+1]!==name)return false;
    phase++;last=now();return true;
  },remaining:()=>Math.max(0,Math.min(120000+born,30000+last)-now()),
    age:()=>now()-born,ready:()=>phase===phases.length-1,phase:()=>phases[phase]||'PowerShell'};
}
function channel(label){return String(label||'').match(/\b1([A-D])\b/i)?.[1]?.toUpperCase();}
function targetReady(s){
  return !!s && Number.isInteger(s.preset) && s.preset>=0 && s.preset<=103 && !!s.section &&
    Number.isInteger(s.selected) && s.selected>=0 && s.selected<4 && !!s.slots?.[s.selected] && /^[A-D]$/.test(s.channel) && /^S[1-4]$/.test(s.scene) &&
    channel(s.identity)===s.channel && channel(s.slotLabels?.[s.selected])===s.channel &&
    s.slotLabels[s.selected].split(',')[0].trim()===s.identity;
}
// Last coherent letters are display-only, bounded and scoped. They can
// never be passed into the resolver or the accessibility worker.
function channels(now=log.now){
  const slots=new Map();
  return {reset:()=>slots.clear(),label(s,i){
    if(!s)return '';
    const label=s.slotLabels?.[i]||'',old=slots.get(i),c=channel(label);
    const key=JSON.stringify([s.preset,s.scene,s.slots?.[i],i===s.selected?s.model:null]);
    if(!s.slots?.[i]){slots.delete(i);return label;}
    const valid=c && (i!==s.selected || targetReady(s));
    const value=valid?c:null;
    if(!old||old.key!==key||old.raw!==value)
      log.record('channel_observation',{slot:i,preset:s.preset,scene:s.scene,raw:c,selected:s.selected,peer:s.channel,confirmed:!!valid});
    if(valid){slots.set(i,{key,c,raw:c,since:null});return label;}
    if(!old||key!==old.key){slots.set(i,{key,raw:null});return '';}
    old.raw=null;old.since??=now();
    if(old.c&&now()-old.since<2200)return '1'+old.c+( /bypassed/i.test(label)?', Bypassed':'');
    return '';
  }};
}
module.exports={channel,startClock,targetReady,channels};
