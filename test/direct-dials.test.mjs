import test from 'node:test';
import assert from 'node:assert/strict';
import direct from '../streamdeck/com.ibanman555.am4-control.sdPlugin/direct.js';
const commands=[];
const dials=direct.directDials({send:msg=>commands.push(msg)});
function state(block,model,names) {
  return {slots:[block],selected:0,model,identity:block+' 1A',params:names.map(name=>({name,kind:'knob',value:'5.00'}))};
}
test('preset switches retain Gain/Bass and resolve both Presence and Master variants',()=>{
  for(const [model,name,address] of [['Shiver Clean','Treble',14],['JMPre-1 Clean1','Presence',65],['JMPre-1 Clean1','P.A. Presence',30],['JS410 Crunch','Master',145],['JS410 Crunch','Ch Master',15]]) {
    const s=state('AMP',model,[name]);dials.turn(s,s.params[0],1);assert.equal(commands.at(-1),'AMP '+address+' TURN 1');
  }
  for (const [name,cmd] of [['Gain','TURN 1'],['Bass','BASS TURN 1']]) {
    const s=state('AMP','Shiver Clean',[name]);dials.turn(s,s.params[0],1);assert.equal(commands.at(-1),cmd);
  }
});
test('chorus display values produce independently scaled feedback and direct commands',()=>{
 const s=state('CHO','Digital Mono',['Mix','Rate','Depth','Level']);
 for(const [i,v,mark,address] of [[0,'22.5 %',23,1],[1,'1.000 Hz',50,12],[2,'50.0 %',50,14],[3,'0.0 dB',80,0]]){
   const p=s.params[i];p.value=v;assert.equal(dials.meter(s,p),mark);dials.turn(s,p,-1);
   assert.equal(commands.at(-1),'DIRECT 78 '+address+' 5 1');
 }
 s.params[1].value='10 Hz';assert.equal(dials.meter(s,s.params[1]),100);
});
test('unresolved controls keep the editor value without emitting a write',()=>{
 const s=state('PIT','Unknown',['Mix']);s.params[0].value='38 %';const n=commands.length;
 dials.turn(s,s.params[0],1);assert.equal(commands.length,n);assert.equal(dials.meter(s,s.params[0]),38);
});

test('each block renders its symbol, live channel, bypass and selection independently',async()=>{
 const {readFileSync}=await import('node:fs');
 const colors=JSON.parse(readFileSync(new URL('../streamdeck/com.ibanman555.am4-control.sdPlugin/colors.json',import.meta.url)));
 const svg=(...args)=>Buffer.from(direct.tile(...args).split(',')[1],'base64').toString();
 for(const name of Object.keys(colors)){
   const normal=svg(name,false,name+' 1D, Active');
   assert.ok(normal.includes('>'+name+'</text>') && normal.includes('>D</text>'));
   assert.ok(!svg(name,false).includes('>A</text>'));
   assert.ok(svg(name,false,name+' 1D, Bypassed').includes('opacity=".52"'));
   assert.ok(svg(name,true,name+' 1D, Bypassed').includes('#ffbf26'));
   assert.ok(!normal.includes('#ffbf26'));
 }
 assert.doesNotMatch(svg('',false),/<(text|path)\b/);
});

test('every discovered model/control pair retains its catalog address including model names with +',async()=>{
  const {readFileSync}=await import('node:fs');
  const all=JSON.parse(readFileSync(new URL('../streamdeck/com.ibanman555.am4-control.sdPlugin/amp-controls.json',import.meta.url)));
  for(const [model,map] of Object.entries(all)) {
    const s=state('AMP',model,Object.keys(map));
    for(const p of s.params) assert.equal(direct.resolve(s,p).address,map[p.name],model+' '+p.name);
  }
  const s=state('CHO','Unknown',['Firmware control']);
  assert.equal(direct.resolve(s,s.params[0]).address,undefined);
});
