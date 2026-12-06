const assert = require('node:assert/strict');
const path = require('node:path');
const api = require(path.resolve(process.argv[2], 'direct.js'));
const commands = [];
const dials = api.directDials({send(command) { commands.push(command); return true; }});
const params = ['Level','Room Level','Room Size','Cab Master Level'].map((name,i)=>({
  name,kind:'knob',id:String(i),value:['-35.2 dB','28.3 %','10.00 m','0.0 dB'][i]
}));
const state = {slots:['PIT','AMP','CHO','REV'],selected:1,identity:'Amp 1A',model:'Brit Silver',ampPage:false,params};
for(const [p,id] of [[params[1],28],[params[2],29],[params[3],0]]) {
  for(const ticks of [2,-1]) {
    assert.equal(dials.turn(state,p,ticks),'sent');
    assert.equal(commands.at(-1),'DIRECT 62 '+id+' '+(ticks>0?3:5)+' '+Math.abs(ticks));
  }
}
assert.equal(dials.meter(state,params[1]),28);
assert.ok(dials.meter(state,params[2])>0 && dials.meter(state,params[2])<100);
assert.equal(api.resolve(state,params[0]).block,58);
assert.equal(api.resolve(state,params[0]).address,0);
assert.equal(dials.meter(state,params[3]),80);
assert.equal(commands.length,6);
