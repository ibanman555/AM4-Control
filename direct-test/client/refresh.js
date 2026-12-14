'use strict';
const log=require('./latency');

// Passive timing hints only. These are observed display sweep boundaries,
// never addresses for new commands. The same 206/2022 marker occurs a
// second time, so require the leading 2/2022 on each cycle. Wire.Decode
// already checked the full display format and checksum.
function refreshWindow(now=log.now,record=log.record){
  let arm,open,waiting,timer,last=-1;
  function end(reason){
    const w=waiting;
    clearTimeout(timer);timer=waiting=open=undefined;
    if(!w)return;
    record('refresh_release',{turnId:w.id,reason,waitMs:now()-w.since,marker:w.marker});
    if(reason!=='reset')w.resume();
  }
  function reset(){
    arm=undefined;last=-1;end('reset');
  }
  function mark(index,block,address,micros){
    if(!Number.isSafeInteger(index)||!Number.isSafeInteger(micros)||index<=last)return;
    last=index;
    if(address===2022 && block===2){
      arm=micros;
      if(open)end('next cycle');
    }else if(address===2022 && block===206){
      const lead=micros-arm;arm=undefined;
      if(lead>=0 && lead<=50000 && !open)open={index,until:now()+24};
    }else if(open && ((address===2022 && (block===62 || block===1)) || (block===206 && address===63))){
      end('marker');
    }
  }
  function wait(id,resume){
    const since=now();
    if(!open || since>=open.until)return false;
    // Only the head of the existing queue may wait. The callback merely
    // restarts validation. It has neither a target value nor a MIDI command.
    if(waiting){
      // The old head was removed by navigation before the marker arrived.
      clearTimeout(timer);
      record('refresh_release',{turnId:waiting.id,reason:'superseded',waitMs:since-waiting.since,marker:waiting.marker});
    }
    waiting={id,marker:open.index,since,resume};
    record('refresh_wait',{turnId:id,marker:open.index,remainingMs:open.until-since});
    timer=setTimeout(()=>end('timeout'),Math.ceil(open.until-since));
    timer.unref?.();
    return true;
  }
  return {mark,wait,reset};
}
module.exports={refreshWindow};
