'use strict';
const {performance}=require('node:perf_hooks');
const {idleScanDecision,idleLayoutMs,discoveryLayoutMs}=require('./idle-policy.cjs');
// Adapter contract: validate and turn must fail closed on generation/identity mismatch.
// No native hardware transport is wired to this development scheduler yet.
class EncoderScheduler {
  constructor(adapter,clock=()=>performance.now()) {
    this.adapter=adapter;this.clock=clock;this.queue=[];this.generation=0;this.lastMotion=-Infinity;
    this.nextLayout=0;this.hasFeedback=false;this.busy=false;
  }
  invalidate(){this.generation++;this.queue=[];this.hasFeedback=false;this.nextLayout=0;}
  enqueue(identity,ticks){
    if(typeof identity!=='string'||!identity||!Number.isSafeInteger(ticks)||!ticks||Math.abs(ticks)>1000||this.queue.length>=128)return false;
    this.lastMotion=this.clock();this.queue.push({identity,ticks,generation:this.generation,firstEvent:this.lastMotion});return true;
  }
  async step(){
    if(this.busy)return 'busy';this.busy=true;
    const generation=this.generation;const current=()=>generation===this.generation;
    try{
      if(this.queue.length){
        const turn=this.queue.shift();
        if(turn.generation!==generation||!await this.adapter.validate(turn)||!current()){if(current())this.invalidate();return 'invalid';}
        // Adapter must recheck generation at dispatch; socket acknowledgment is not hardware confirmation.
        await this.adapter.turn(turn,current);return current()?'turn':'invalid';
      }
      const decision=idleScanDecision({now:this.clock(),nextLayout:this.nextLayout,lastMotion:this.lastMotion,hasFeedback:this.hasFeedback,needsRecovery:!this.hasFeedback});
      if(decision==='wait')return decision;
      const sample=await (decision==='read'?this.adapter.scan():this.adapter.feedback());
      if(!current())return 'invalid';
      if(!sample||!Number.isInteger(sample.requested)||sample.requested<1||sample.received!==sample.requested){this.invalidate();return 'invalid';}
      this.hasFeedback=true;if(decision==='read')this.nextLayout=this.clock()+idleLayoutMs;return decision;
    }catch(e){if(current()){this.invalidate();this.nextLayout=this.clock()+discoveryLayoutMs;}throw e;}
    finally{this.busy=false;}
  }
}
module.exports={EncoderScheduler};
