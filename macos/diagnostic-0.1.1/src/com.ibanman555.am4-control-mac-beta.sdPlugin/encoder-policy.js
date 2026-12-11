'use strict';
// Exact Windows 0.2.53 policy, extracted from blocks.js. Clock: monotonic ms.
const idleLayoutMs=900, motionQuietMs=400, recoveryMs=450;
function idleScanDecision({now,nextLayout,lastMotion,hasFeedback,needsRecovery}) {
  if(needsRecovery || !hasFeedback) return now>=nextLayout?'read':'wait';
  if(now>=nextLayout && now-lastMotion>=motionQuietMs)return 'read';
  return 'feedback';
}
// Single-flight discovery, never a MIDI writer. The diagnostic uses it for
// background status refresh. Future AX adapter must validate live identity.
class PriorityDiscovery {
  constructor({now,read,apply,feedback,record=()=>{}}){
    Object.assign(this,{now,read,apply,feedback,record});this.lastMotion=-Infinity;this.nextLayout=0;this.hasFeedback=false;this.needsRecovery=true;this.generation=0;this.flight=false;this.closed=false;
  }
  motion(fn){if(this.closed)return;this.lastMotion=this.now();return fn();}
  invalidate(){this.generation++;this.hasFeedback=false;this.needsRecovery=true;this.nextLayout=0;}
  stop(){this.closed=true;this.invalidate();}
  async pump(){
    if(this.closed||this.flight)return;
    const now=this.now(),decision=idleScanDecision({now,nextLayout:this.nextLayout,lastMotion:this.lastMotion,hasFeedback:this.hasFeedback,needsRecovery:this.needsRecovery});
    if(decision==='feedback'){this.feedback();return;}
    if(decision!=='read')return;
    const generation=this.generation,valid=this.hasFeedback&&!this.needsRecovery;
    this.nextLayout=now+(valid?idleLayoutMs:recoveryMs);this.flight=true;this.record('discovery_start',{recovery:!valid});
    try{
      const result=await this.read();
      if(this.closed||generation!==this.generation)return;
      if(!result?.complete){this.invalidate();this.apply(null);this.record('discovery_incomplete');return;}
      this.hasFeedback=true;this.needsRecovery=false;this.apply(result.value);this.record('discovery_complete');
    }catch{if(!this.closed&&generation===this.generation){this.invalidate();this.apply(null);this.record('discovery_error');}}
    finally{this.flight=false;}
  }
}
module.exports={idleScanDecision,PriorityDiscovery,idleLayoutMs,motionQuietMs,recoveryMs};
