'use strict';
const assert=require('node:assert/strict'),test=require('node:test');
const path=require('node:path'),os=require('node:os'),fs=require('node:fs');
const dir=path.resolve(__dirname,'../build/com.ibanman555.am4-control-direct-test.sdPlugin');
const load=f=>require(path.join(dir,f));
const {prefix,manager}=load('managed');
const {motion,accelerate}=load('motion');
const {resolve,blockBypassCommand}=load('direct');
const {directDials}=load('controls');
function ready(child){for(const stage of ['script','uia','helper','catalog','ready'])child.stdout.write(JSON.stringify({stage})+'\n');}
const log=load('latency');
const {PassThrough}=require('node:stream');
const {EventEmitter}=require('node:events');
const cp=require('node:child_process');
const sleep=n=>new Promise(r=>setTimeout(r,n));
function state(){
  return {model:'Shiver Clean',identity:'Amp 1A',slots:['AMP','CHO','DLY','REV'],selected:0,slotLabels:['Amp 1A, Active','Chorus 1A','Delay 1A','Reverb 1A'],channel:'A',scene:'S1',preset:95,section:'Amp',
    params:['Gain','Bass','Treble','Presence','Depth','Master','Bright','Level'].map((name,i)=>({id:'x'+i,name,kind:'knob',enabled:true,value:'5.00'}))};
}
function ev(role,event,column=0,page=0,ticks=1){
  return {action:prefix+role,event,device:'one',context:role+column,payload:{coordinates:{column},settings:{page,navigationLayout:3},ticks}};
}
test('all AMP models and addresses, current PIT safeguards, Cab sides, GEQ and meter direction',()=>{
  const amps=load('amp-controls.json');let count=0;
  for(const [model,map] of Object.entries(amps)){
    const s={...state(),model,params:Object.keys(map).map(name=>({name}))};
    for(const p of s.params){assert.equal(resolve(s,p).address,map[p.name],model+' '+p.name);count++;}
  }
  console.log(Object.keys(amps).length,'Amp models,',count,'address pairs');
  const calls=[],d=directDials({send:c=>calls.push(c)});
  let s=state();d.turn(s,s.params[0],2);d.turn(s,s.params[1],-1);
  assert.deepEqual(calls,['TURN 2','BASS TURN -1']);
  assert.equal(blockBypassCommand(s,{slot:1,block:'CHO',preset:95,identity:'Chorus 1A'}),'DIRECT 78 3 7 1');
  assert.equal(blockBypassCommand(s,{slot:1,block:'CHO',preset:94,identity:'Chorus 1A'}),null);
  s.slots[0]='PIT';s.identity='Pitch 1A';s.slotLabels[0]=s.identity;s.model='Intelligent';s.params=[{name:'Mix'},{name:'Shift 1'},{name:'Shift'}];
  assert.equal(resolve(s,s.params[0]).address,1);
  assert.equal(d.turn(s,s.params[1],1),'unmapped');assert.equal(d.turn(s,s.params[2],1),'unmapped');
  s=state();s.ampSection='Cab';s.ampPage=false;
  for(const cabSide of [1,2])assert.equal(resolve(s,{name:'Pan',cabSide}).address,15+cabSide);
  assert.equal(resolve(s,{name:'Room Level'}).block,62);
  assert.equal(resolve(s,{name:'Room Size'}).block,62);
  assert.equal(resolve(s,{name:'Cab Master Level'}).address,0);
  s.ampSection='GEQ';s.params=['Bass','Mid','Treble','Presence'].map(name=>({name,value:'-3 dB'}));
  assert.equal(resolve(s,s.params[0]).address,62);assert.ok(d.feedback(s,s.params[0]).geqNegative.value<100);
  s.params.pop();assert.equal(resolve(s,s.params[0]).address,undefined);
  s=state();s.params[0].enabled=false;assert.equal(d.turn(s,s.params[0],3),'disabled');assert.equal(d.feedback(s,s.params[0]).indicator.enabled,false);
  assert.equal(calls.length,2);
});
test('exact .53 burst curve per tick, split and grouped, 110 ms idle and direction reset',()=>{
  for(let i=1;i<=127;i++){
    let sum=0,p;
    for(let j=0;j<i;j++){p=accelerate(p,1,j);sum+=p.delta;}
    assert.equal(sum,accelerate(null,i,0).delta);
    assert.equal(-sum,accelerate(null,-i,0).delta);
    assert.equal(accelerate(p,-1,i).delta,-1);
    assert.equal(accelerate(p,1,i+109).delta,1);
  }
  assert.equal(accelerate(null,12,1).delta,81);
});
test('passive samples cannot emit writes, reversals, no response, expired, mismatched or ambiguous seeds',()=>{
  let t=0;const m=motion(()=>t),s=state(),turn={value:'5.00'};
  const sample={block:58,address:11,action:13,value:500,caption:'5.00'};
  m.observe(s);t=20;m.receive(sample,1);
  assert.equal(m.prepare('TURN 2',1,turn),'SET 11 502');
  t=22;m.receive({...sample,action:2,value:502,caption:'5.02'},2);
  t=60;assert.equal(m.prepare('TURN 1',2,turn),'SET 11 504');
  t=61;m.receive({...sample,action:2,value:504,caption:'5.04'},3);
  t=70;assert.equal(m.prepare('TURN -1',3,turn),'SET 11 503');
  t=72;assert.equal(m.prepare('TURN 1',4,turn),'DIRECT 58 11 3 1');
  t=350;m.expire();m.receive({...sample,caption:'0.00',value:0},4);
  assert.equal(m.prepare('TURN -2',5,turn),'DIRECT 58 11 5 2');
  t=610;m.expire();m.receive(sample,5);t=861;
  assert.equal(m.prepare('TURN 1',6,turn),'DIRECT 58 11 3 1');
  m.reset('usb');assert.equal(m.prepare('TURN 1',7,turn),null);
});
test('sample invalidation on preset, block, channel, scene, model, section or control identity change',()=>{
  for(const patch of [{model:'Other'},{selected:1},{scene:'S2'},{preset:94},{channel:'B'},{section:'Cab'},{identity:'Amp 1B'},{params:[{name:'Gain',id:'y'}]}]){
    let t=0;const m=motion(()=>t);m.observe(state());t=20;
    m.receive({block:58,address:11,action:13,value:500,caption:'5.00'},1);t++;
    m.observe({...state(),...patch});assert.equal(m.prepare('TURN 1',1,{value:'5.00'}),'DIRECT 58 11 3 1');
  }
});
test('launcher is passive, one engine across swipes, Back, reopen and disconnect',async()=>{
  const events=[];
  const p=manager({handle:m=>events.push(m.event),close(){}},{start:()=>events.push('start'),stop:()=>events.push('stop'),status:()=>'connected',close:()=>events.push('close')});
  p.handle(ev('open','willAppear'));p.handle(ev('open','keyUp'));assert.deepEqual(events,['keyUp']);
  p.handle(ev('gain','willAppear'));assert.ok(!events.includes('start'));p.handle(ev('gain','willDisappear'));
  p.handle(ev('param','willAppear'));p.handle(ev('param','willDisappear'));p.handle(ev('param','willAppear',0,1));
  p.handle(ev('back','willAppear'));p.handle(ev('back','keyUp'));p.handle(ev('param','willDisappear'));p.handle(ev('back','willDisappear'));
  assert.equal(events.filter(s=>s==='start').length,1);assert.equal(events.filter(s=>s==='stop').length,1);
  p.handle(ev('open','keyUp'));p.handle(ev('slot','willAppear'));p.remove('one');p.close();
  assert.deepEqual(events.filter(s=>['start','stop','close'].includes(s)),['start','stop','start','stop','close']);
});
test('production view with mocked UIA: navigation, stale turn guards, priority, TYPE, SAVE, tuner, bypass, Back',async()=>{
  process.env.SystemRoot||='Windows';
  const writes=[],requests=[],deck=[],child=new EventEmitter(),launch=cp.spawn;
  child.stdout=new PassThrough();child.stdin=new EventEmitter();child.stdin.write=x=>requests.push(JSON.parse(x));child.kill=()=>child.killed=true;
  cp.spawn=(file,args,opts)=>{assert.ok(opts.windowsHide);assert.ok(args.includes('-OwnerPid'));return child;};
  delete require.cache[require.resolve(path.join(dir,'blocks.js'))];
  const {blockView}=load('blocks');cp.spawn=launch;
  const v=blockView({send:s=>deck.push(JSON.parse(s))},'test',{send:c=>{writes.push(c);return true;},observe(){},reset(){},watch(){},status:()=>'connected'},directDials);
  const send=(...args)=>v.handle(ev(...args));
  const reply=(patch={})=>child.stdout.write(JSON.stringify({...state(),samples:requests.at(-1)?.controls?.map(c=>({...c,enabled:true,value:'5.00'})),...patch})+'\n');
  try{
    send('open','keyUp');assert.equal(deck.at(-1).payload.profile,'am4-control-direct-054');
    for(let i=0;i<4;i++){send('param','willAppear',i);send('slot','willAppear',i);}
    send('back','willAppear');send('tuner','willAppear');ready(child);reply();
    assert.ok(deck.some(e=>e.payload?.caption==='Gain'&&e.payload?.value==='5.00'));
    send('param','dialRotate',0,0,1);send('param','dialRotate',0,0,2);send('param','dialRotate',0,0,1);send('param','dialRotate',0,0,-1);
    assert.equal(requests.at(-1).op,'turn');reply({turnIndex:0,turnTicks:1,fastRead:true});
    assert.equal(requests.at(-1).ticks,3);reply({turnIndex:0,turnTicks:3,fastRead:true});reply({turnIndex:0,turnTicks:-1,fastRead:true});
    assert.deepEqual(writes,['TURN 1','TURN 3','TURN -1']);
    for(const patch of [{model:'Other'},{channel:'C'},{preset:96},{scene:'S3'},{identity:'Amp 1B'},{selected:1}]){
      send('param','dialRotate');reply({turnIndex:0,turnTicks:1,...patch});
      send('param','dialRotate');reply();
    }
    assert.equal(writes.length,3);
    send('param','dialRotate');await sleep(115);reply({turnIndex:0,turnTicks:1});assert.equal(writes.length,3);
    for(let col=0;col<4;col++){
      send('param','dialDown',col);send('param','dialUp',col);
      assert.equal(requests.at(-1).group,col<2?'channel':'scene');assert.equal(requests.at(-1).direction,col%2?1:-1);reply();
    }
    send('param','touchTap',3);assert.equal(requests.at(-1).group,'section');reply();
    send('slot','keyDown',1);send('slot','keyUp',1);assert.equal(requests.at(-1).op,'select');reply();
    send('tuner','keyDown');send('tuner','keyUp');assert.equal(requests.at(-1).op,'tuner');reply();
    send('slot','keyDown',1);send('tuner','keyDown');send('param','dialDown',0);
    await sleep(1050);
    const drain=()=>{for(let n=0;n<10&&n<=requests.length;n++)reply({typeAvailable:true,typeResult:'changed'});};
    drain();assert.ok(requests.some(q=>q.op==='save'));assert.ok(writes.includes('DIRECT 78 3 7 1'));
    send('param','dialUp',0);send('param','dialRotate',0);assert.equal(requests.at(-1).op,'typeStep');reply({typeAvailable:true,typeResult:'changed'});
    send('param','dialDown',0);send('param','dialUp',0);
    send('preset-up','keyUp');reply();assert.equal(writes.at(-1),'PRESET 96');
    send('back','keyUp');assert.deepEqual(deck.at(-1).payload,{});
    v.connection('reconnecting');assert.ok(child.killed);
  }finally{v.close();}
});
test('asynchronous 180 MB log bound, overwrite, disabled leaves old data untouched',async()=>{
  const tmp=fs.mkdtempSync(path.join(os.tmpdir(),'am4-log-')),file=path.join(tmp,'plugin.jsonl');
  try{
    log.start(true,tmp);
    for(let i=0;i<1100;i++){log.record('fill',{text:'x'.repeat(180500)});if(i%20===0){log.flush();await sleep(15);}}
    await log.end();assert.ok(fs.statSync(file).size<=180000000 && fs.statSync(file).size>179000000);
    log.start(true,tmp);await log.end();const saved=fs.readFileSync(file,'utf8');assert.ok(saved.length<1000);
    fs.writeFileSync(path.join(tmp,'logging.off'),'');log.start(true,tmp);log.record('wrong');await log.end();assert.equal(fs.readFileSync(file,'utf8'),saved);
  }finally{fs.rmSync(tmp,{recursive:true,force:true});}
});
test('idle policy boundary conditions and accessible target recovery',()=>{
  const f=load('blocks').idleScanDecision;
  const b={now:1000,nextLayout:900,lastMotion:995,hasFeedback:true,needsRecovery:false};
  assert.equal(f(b),'feedback');
  assert.equal(f({...b,lastMotion:601}),'feedback');
  assert.equal(f({...b,lastMotion:600}),'read');
  assert.equal(f({...b,hasFeedback:false}),'read');
  assert.equal(f({...b,needsRecovery:true}),'read');
  assert.equal(f({...b,nextLayout:1100,hasFeedback:false}),'wait');
  assert.equal(f({...b,nextLayout:1100,lastMotion:0}),'feedback');
});
test('effect catalog parity, exact Pitch restrictions and disabled/empty safeguards',()=>{
  const baseline=require('../../streamdeck/com.ibanman555.am4-control-response-test.sdPlugin/direct.js');
  const effects=load('effect-controls.json');let pairs=0;
  for(const [block,info] of Object.entries(effects)){
    const s={slots:[block],selected:0,identity:block+' 1A',model:'Unknown',params:Object.keys(info.params).map(name=>({name,kind:'knob',value:'5.0'}))};
    for(const p of s.params){
      assert.deepEqual(resolve(s,p),baseline.resolve(s,p));pairs++;
    }
  }
  console.log(Object.keys(effects).length,'effect catalogs,',pairs,'labels evaluated against 0.2.53');
  assert.equal(Object.keys(effects.PIT.params).length,38);
  assert.equal(resolve({slots:[''],selected:0,identity:''},{name:'Gain'}).address,undefined);
  const s=state();s.identity='Amp 2A';assert.equal(resolve(s,s.params[0]).address,undefined);
});
test('only first paired display markers gate a turn, missed end times out, reset cancels, stale events ignored',async()=>{
  let t=0,n=0;
  const log=[],w=load('refresh').refreshWindow(()=>t,(tag,r)=>log.push({tag,...r}));
  const check=()=>w.wait(7,()=>n++);
  w.mark(1,206,2022,1000);assert.equal(check(),false);
  w.mark(2,2,2022,3000);w.mark(3,206,2022,56000);assert.equal(check(),false);
  w.mark(4,2,2022,18000);w.mark(5,1,2022,19000);w.mark(6,206,2022,22000);
  t=1;assert.ok(check());
  w.mark(5,62,2022,23000);w.mark(7,62,11,24000);assert.equal(n,0);
  t=7;w.mark(8,62,2022,29000);assert.equal(n,1);assert.equal(log.at(-1).waitMs,6);
  w.mark(9,206,2022,30000);assert.equal(check(),false);
  w.mark(10,2,2022,31000);w.mark(11,206,2022,35000);
  assert.ok(check());w.reset();await sleep(40);assert.equal(n,1);
  w.mark(1,2,2022,1000);w.mark(2,206,2022,2000);t+=24;assert.equal(check(),false);
  w.mark(3,2,2022,30000);w.mark(4,206,2022,32000);
  assert.ok(check());await sleep(45);assert.equal(n,2);assert.equal(log.at(-1).reason,'timeout');
  w.mark(5,62,2022,60000);assert.equal(n,2);
});
test('deferred turn checks identity again, keeps direction order, cancels on navigation and USB removal',()=>{
  process.env.SystemRoot||='Windows';
  const writes=[],requests=[],child=new EventEmitter(),launch=cp.spawn;
  child.stdout=new PassThrough();child.stdin=new EventEmitter();
  child.stdin.write=x=>requests.push(JSON.parse(x));child.kill=()=>child.killed=true;
  cp.spawn=()=>child;
  delete require.cache[require.resolve(path.join(dir,'blocks.js'))];
  const {blockView}=load('blocks');cp.spawn=launch;
  let resume;
  const b={send:c=>{writes.push(c);return true;},observe(){},reset(){},watch(){},status:()=>'connected',
    waitForRefresh:(id,cb)=>{if(resume)return false;resume=cb;return true;}};
  const v=blockView({send(){}},'test',b,directDials);
  const send=(...args)=>v.handle(ev(...args));
  const reply=(patch={})=>child.stdout.write(JSON.stringify({...state(),...patch})+'\n');
  const turn=(t=1)=>reply({turnIndex:0,turnTicks:t,fastRead:true});
  try{
    send('param','willAppear');ready(child);reply();
    send('param','dialRotate');turn();assert.equal(writes.length,0);
    const count=requests.length;
    send('param','dialRotate',0,0,-1);assert.equal(requests.length,count);
    resume();assert.equal(requests.length,count+1);assert.equal(requests.at(-1).ticks,1);
    turn();assert.equal(requests.at(-1).ticks,-1);turn(-1);
    assert.deepEqual(writes,['TURN 1','TURN -1']);
    resume=null;send('param','dialRotate');turn();resume();
    reply({turnIndex:0,turnTicks:1,channel:'B'});assert.equal(writes.length,2);
    send('param','dialRotate');reply();
    resume=null;send('param','dialRotate');turn();
    send('param','dialDown');send('param','dialUp');assert.equal(requests.at(-1).op,'navigate');
    resume();reply();assert.equal(writes.length,2);
    resume=null;send('param','dialRotate');turn();
    v.connection('reconnecting');resume();assert.equal(writes.length,2);
  }finally{v.close();}
});
test('engine marker IPC rejects stale USB generations, reset and Back never release a waiting write',()=>{
  const child=new EventEmitter();
  child.stdout=new PassThrough();child.stdin=new PassThrough();child.pid=123;
  const e=load('managed').embedded(()=>{},()=>child,true);
  const line=s=>child.stdout.write(s+'\n');
  function open(epoch=1){
    line('MARK '+epoch+' 1 2 2022 3000');line('MARK '+epoch+' 2 206 2022 5500');
  }
  let n=0;
  const wait=()=>e.waitForRefresh(1,()=>++n);
  try{
    e.start();line('ONLINE 1');
    open(2);assert.equal(wait(),false);
    open();assert.ok(wait());
    line('MARK 2 3 62 2022 9700');assert.equal(n,0);
    line('MARK 1 3 62 2022 9700');assert.equal(n,1);
    line('RESET 1');open();assert.ok(wait());line('RESET 1');
    line('MARK 1 3 62 2022 9700');assert.equal(n,1);assert.equal(wait(),false);
    line('OFFLINE 1');line('ONLINE 2');open(2);assert.ok(wait());
    assert.equal(child.stdin.readableLength,0);e.stop();line('MARK 2 3 62 2022 9700');
    assert.equal(n,1);assert.equal(child.stdin.read().toString(),'STOP\n');
  }finally{e.close();child.emit('close',0);}
});

test('ordered cold boot progresses for 30 s per stage, duplicate cannot extend it, absolute bound',()=>{
  const {startClock}=load('session');let time=0;
  const c=startClock(()=>time);time=17830;
  assert.equal(c.remaining(),12170);assert.equal(c.advance('ready'),false);
  assert.ok(c.advance('script'));time+=29000;assert.equal(c.advance('script'),false);
  assert.equal(c.remaining(),1000);
  for(const phase of ['uia','helper','catalog','ready'])assert.ok(c.advance(phase));
  assert.ok(c.ready());time=120000;assert.equal(c.remaining(),0);
});
test('display hold expires, never authorizes uncertain writes, and a confirmed change is immediate',()=>{
  const {targetReady,channels}=load('session');let time=0;const c=channels(()=>time);
  const s=state();assert.ok(targetReady(s));assert.ok(c.label(s,0).includes('1A'));
  s.channel=null;s.slotLabels[0]='Amp';assert.equal(c.label(s,0),'1A');time=1940;assert.equal(c.label(s,0),'1A');
  const d=directDials({send:()=>assert.fail('uncertain')});
  assert.equal(d.turn(s,s.params[0],1),'unconfirmed');
  time=2222;assert.equal(c.label(s,0),'');s.channel='B';s.slotLabels[0]='Amp 1B';assert.ok(!targetReady(s));
  s.identity='Amp 1B';assert.equal(c.label(s,0),'Amp 1B');assert.ok(targetReady(s));
  s.channel=null;s.preset++;assert.equal(c.label(s,0),'');
});
test('W2 Shiver Clean Bypass both directions, pending retries and one wire toggle per state',()=>{
  const s=state();s.preset=89;s.ampSection='Amp';s.ampPage=true;
  const p={kind:'toggle',name:'Bypass',id:'bx',value:'Off',enabled:true};
  s.params.push(p);const calls=[],d=directDials({send:cmd=>calls.push(cmd)});
  for(let i=0;i<12;i++){
    const tick=i%2?-1:1;
    assert.equal(d.turn(s,p,tick),'sent');
    assert.equal(d.turn(s,p,tick),'awaiting-feedback');
    p.value=tick>0?'On':'Off';assert.equal(d.turn(s,p,tick),'already-set');
  }
  assert.deepEqual(calls,Array(12).fill('DIRECT 58 3 7 1'));
  p.value='Unknown';assert.equal(d.turn(s,p,1),'unconfirmed');
  s.slots[0]='DRV';s.identity=s.slotLabels[0]='Drive 1A';s.model='NoAmp Bass Pre';
  assert.equal(d.turn(s,{name:'Drive',kind:'knob'},1),'unmapped');
});
