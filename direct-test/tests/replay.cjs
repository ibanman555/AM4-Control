// Optional private baseline replay. No logs or rig identifiers are redistributed.
const assert=require('node:assert/strict');
const fs=require('node:fs');
const {directDials}=require('../build/com.ibanman555.am4-control-direct-test.sdPlugin/direct');
const {accelerate}=require('../build/com.ibanman555.am4-control-direct-test.sdPlugin/motion');
const rows=fs.readFileSync(process.argv[2],'utf8').trim().split(/\r?\n/).map(line=>JSON.parse(line));
const commands=new Map(),eligible=new Map(),streaks=new Map(),counts={};
const outbound=[];
const d=directDials({send:c=>outbound.push(c)});
let motion,turns=0,coalesced=0,ticks=0,compared=0,sent=0;
for(const r of rows){
  if(r.event==='turn_eligible'){motion=r;turns++;ticks+=r.ticks;}
  if(r.event==='turn_enqueue')eligible.set(r.turnId,motion);
  if(r.event==='turn_merge')coalesced++;
  if(r.event==='pipe_send')commands.set(r.turnId,r.command);
  if(r.event!=='turn_result')continue;
  const m=eligible.get(r.turnId);
  const p={name:m.name,kind:'knob',value:r.valueBefore,enabled:true};
  const s={identity:m.identity,model:m.model,slots:[m.identity.startsWith('Amp')?'AMP':'DLY'],selected:0,section:m.section,params:[p]};
  d.turn(s,p,r.ticks);
  assert.equal(outbound.at(-1),commands.get(r.turnId));
  compared++;sent+=r.ticks;counts[m.name]=(counts[m.name]||0)+1;
  const prev=streaks.get(m.name);
  const next=accelerate(prev,r.ticks,r.firstEventMs);
  let steps=prev,delta=0;
  for(let i=0;i<Math.abs(r.ticks);i++){steps=accelerate(steps,Math.sign(r.ticks),r.firstEventMs);delta+=steps.delta;}
  assert.equal(delta,next.delta);streaks.set(m.name,next);
}
assert.deepEqual([turns,coalesced,compared,ticks],[717,2,715,sent]);
console.log('PASS replay of mapped commands before transport adaptation',counts,{turns,coalesced,compared,ticks,sent});
