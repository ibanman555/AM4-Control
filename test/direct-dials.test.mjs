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

test('block and Back key backgrounds contain only color',()=>{
 for(const [name,color] of [['','000000'],['CHO','0090bf'],['DLY','0001c0']]){
  const svg=Buffer.from(direct.tile(name,false).split(',')[1],'base64').toString();
  assert.ok(svg.includes('#'+color));assert.doesNotMatch(svg,/<(text|image|path|circle)\b/);
 }
 assert.notEqual(direct.tile('AMP',true),direct.tile('AMP',false));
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
