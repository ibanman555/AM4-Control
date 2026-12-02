import test from 'node:test';
import assert from 'node:assert/strict';
import {mkdtempSync,rmSync} from 'node:fs';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import direct from '../streamdeck/com.ibanman555.am4-control.sdPlugin/direct.js';

test('unmapped dial learns one isolated edit and reopens with a direct binding',()=>{
  const previous=process.env.LOCALAPPDATA;
  const dir=mkdtempSync(join(tmpdir(),'am4-dials-'));
  process.env.LOCALAPPDATA=dir;
  try {
    const commands=[];
    const bridge={send(c){commands.push(c);return true;},request(c,cb){cb(c==='LEARN START'?'LEARN READY':'LEARN FOUND 150 14 2');}};
    const p={name:'Mix',value:'50%',kind:'knob',block:null,address:null};
    const s={identity:'Example 1A',model:'Test',params:[p]};
    const d=direct.directDials(bridge,()=>{});
    assert.equal(d.label(s,p),'Press to map');
    d.turn(s,p,1);
    assert.deepEqual(commands,[]);
    d.learn(s,p);p.value='52%';d.observe(s);d.learn(s,p);
    direct.directDials(bridge,()=>{}).turn(s,p,-2);
    assert.deepEqual(commands,['DIRECT 150 14 5 2']);
  } finally {
    if(previous===undefined) delete process.env.LOCALAPPDATA;
    else process.env.LOCALAPPDATA=previous;
    rmSync(dir,{recursive:true,force:true});
  }
});
