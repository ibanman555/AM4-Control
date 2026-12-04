const {test}=require('node:test');
const assert=require('node:assert/strict');
const fs=require('node:fs');
const vm=require('node:vm');
const src=fs.readFileSync('experimental/vp/gesture.js','utf8');
assert.ok(fs.readFileSync('experimental/vp/panel.html','utf8').includes(src));
const gesture=vm.runInNewContext(src+';gainGesture',{clearTimeout,setTimeout});
test('reverse during a slow write, release at 41%, then follow Edit',async()=>{
  let finish;const writes=[];
  const g=gesture((token,value)=>new Promise(r=>{writes.push(value);finish=r}),()=>{},()=>assert.fail());
  g.feedback('amp',258);
  for(const target of [310,500,700,610,515,410])g.input(target);
  g.release();g.feedback('amp',700);
  assert.equal(g.position(),410);finish();await new Promise(setImmediate);
  assert.deepEqual(writes,[310,410]);finish();await new Promise(setImmediate);
  g.feedback('amp',410);g.feedback('amp',622);
  assert.equal(g.position(),622);assert.deepEqual(writes,[310,410]);
});
test('changing block drops an unsent target',async()=>{
  let finish;const writes=[];
  const g=gesture((token,value)=>new Promise(r=>{writes.push(value);finish=r}),()=>{},()=>assert.fail());
  g.feedback('first',0);g.input(500);g.input(1000);g.feedback(null,null);
  finish();await new Promise(setImmediate);assert.deepEqual(writes,[500]);
});
