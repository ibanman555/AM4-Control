'use strict';
const source=require('./direct');
const {targetReady}=require('./session');
const log=require('./latency');
// In the NoAmp Bass Pre capture, 118/11 tracked Presence while Drive never
// moved. Prevent that cross-write. A constant 118/49 is insufficient proof.
function resolve(s,p){
  if(s?.slots?.[s.selected]==='DRV' && /^noamp bass pre$/i.test(s.model?.trim()) &&
     /^drive$/i.test(p.name?.trim()))return {};
  return source.resolve(s,p);
}
function directDials(bridge){
  const impl=source.directDials(bridge);
  let pending;
  function turn(s,p,ticks){
    if(!targetReady(s))return 'unconfirmed';
    if(!p||p.enabled===false)return 'disabled';
    const target=resolve(s,p);
    if(!Number.isInteger(target.address))return 'unmapped';
    if(p.name!=='Bypass')return impl.turn(s,p,ticks);
    if(target.address!==3||!Number.isInteger(target.block))return 'unmapped';
    const caption=String(p.value).trim().toLowerCase();
    if(!/^(on|off|true|false|1|0|active|engaged|bypassed)$/.test(caption))return 'unconfirmed';
    const key=JSON.stringify([s.preset,s.selected,s.identity,s.model,s.channel,s.scene,p.id]);
    const on=/^(on|bypassed|true|1)$/.test(caption);
    if(pending && (key!==pending.key || pending.on!==on))pending=null;
    if(on===(ticks>0))return 'already-set';
    if(pending && log.now()<pending.until)return 'awaiting-feedback';
    const ok=bridge.send('DIRECT '+target.block+' 3 7 1');
    if(ok)pending={key,on,until:log.now()+800};
    return ok?'sent':'offline';
  }
  return {...impl,turn,reset(){pending=null;}};
}
module.exports={directDials,resolve};
