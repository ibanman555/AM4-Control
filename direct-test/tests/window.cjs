// Developer-only offline trace replay. Input stays local. No MIDI or UIA.
// Model a turn at the first native TX. Retries, IPC delay, additional UIA
// cost and changes to subsequent device behavior are deliberately excluded.
const {refreshWindow,fallbackMs}=require('../client/refresh');
const fs=require('node:fs'),assert=require('node:assert/strict');
const rows=fs.readFileSync(process.argv[2],'utf8').trim().split(/\r?\n/).map(s=>JSON.parse(s));
const {frequency}=rows[0].data, origin=rows[0].qpc;
const events=rows.map(({evt,qpc,data:d})=>({evt,d,t:((evt==='tx'?d.start:d?.arrival)??qpc)-origin})).sort((a,b)=>a.t-b.t);
let ms=0;
const guard=refreshWindow(()=>ms,()=>{}),holds=[],commands=new Set();
let active=0;
for(const {evt,d,t} of events){
  ms=t*1000/frequency;
  if(evt.startsWith('usb_'))guard.reset();
  if(evt==='rx'&&d.frame?.action===13)guard.mark(d.index,d.frame.block,d.frame.address,Math.floor(ms*1000));
  if(evt==='tx'&&!commands.has(d.id)){
    commands.add(d.id);
    const start=ms;
    if(guard.wait(d.id,()=>{holds.push([d.id,ms-start]);active--;}))active++;
  }
}
assert.equal(active,0,'incomplete/missing marker in historical data');
assert.ok(holds.every(([,delta])=>delta>=0&&delta<=fallbackMs));
const costs=holds.map(x=>x[1]).sort((a,b)=>a-b);
console.log('Original commands',commands.size,'shift candidates',costs.length,'unaffected',commands.size-costs.length);
console.log('Marker interval remaining, ms',JSON.stringify({median:(costs[Math.floor(costs.length/2)]+costs[Math.floor((costs.length-1)/2)])/2,p95:costs[Math.ceil(costs.length*.95)-1],max:costs.at(-1)}));
console.log('Command IDs',holds.map(x=>x[0]).join(','));
