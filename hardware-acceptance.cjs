// Windows integration: packaged plugin -> production named pipe -> actual Gain SysEx.
// Replace the Elgato host and Edit UIA worker; the pipe clients and Bridge logic are real.
const assert=require('node:assert/strict');
const fs=require('node:fs'), cp=require('node:child_process'), net=require('node:net');
const {EventEmitter,once}=require('node:events'),{PassThrough}=require('node:stream');
const readline=require('node:readline'),path=require('node:path');
const delay=ms=>new Promise(r=>setTimeout(r,ms));
async function wait(fn){for(let i=0;i<250;i++){if(fn())return;await delay(20);}throw Error('Timed out waiting for '+fn);}
(async()=>{
 const bridge=cp.spawn('dotnet',['test/physical-fixture/bin/Release/net8.0/Fixture.dll']);
 const lines=[];readline.createInterface({input:bridge.stdout}).on('line',s=>lines.push(s));
 let idle,host;const original=cp.spawn,feedback=[], seen=[];
 const state={slots:['WAH','AMP','DLY','REV'],selected:1,model:'Shiver Clean',identity:'Amp 1A',preset:88,
 params:['Gain','Bass','Treble','Presence'].map((name,i)=>({name,id:String(i),kind:'knob',value:'5.00'}))};
 try{
 await wait(()=>lines.includes('READY'));
 idle=net.connect('\\\\.\\pipe\\AM4-Control-Gain-v1');await once(idle,'connect');
 cp.spawn=()=>{
   const child=new EventEmitter();child.stdout=new PassThrough();child.stdin=new EventEmitter();child.kill=()=>{};
   child.stdin.write=line=>{
     const c=JSON.parse(line);seen.push(c);
     const reply=c.op==='visibleFeedback'?{samples:c.controls.map(({index})=>({index,value:state.params[index].value}))}:{...state,...(c.op==='turn'?{turnIndex:c.index,turnTicks:c.ticks,fastRead:true}:{})};
     setImmediate(()=>child.stdout.write(JSON.stringify(reply)+'\n'));
   };return child;
 };
 global.WebSocket=class {constructor(){host=this;}send(data){feedback.push(JSON.parse(data));}};
 require(path.resolve('unpacked/com.ibanman555.am4-control-response-test.sdPlugin/plugin.js'));
 const prefix='com.ibanman555.am4-control-response-test.';
 function event(event,col,extra={}){host.onmessage({data:JSON.stringify({action:prefix+'param',event,device:'physical',context:'dial'+col,payload:{coordinates:{column:col,row:0},settings:{page:0},...extra}})});}
 for(let i=0;i<4;i++)event('willAppear',i);
 await wait(()=>feedback.some(f=>f.payload.caption==='Presence'));
 if(process.env.AM4_EXPECT_PUSH_LABELS) {
   for(const [i,label] of ['Channel (-)','Channel (+)','Scene (-)','Scene (+)'].entries())
     assert.ok(feedback.some(f=>f.context==='dial'+i && f.payload.pushLabel===label));
 }
 await delay(400);
 for(const [col,ticks,addr] of [[0,1,11],[0,-1,11],[0,8,11],[0,-6,11],[1,3,12],[2,-3,14],[3,2,30]]){
   const at=lines.length;event('dialRotate',col,{ticks,pressed:false});
   await wait(()=>lines.slice(at).some(s=>s==='INPUT '+addr+' '+ticks));
   await wait(()=>lines.slice(at).some(s=>s.startsWith('WRITE F000017415013A00'+addr.toString(16).padStart(2,'0').toUpperCase())));
 }
 // Fast physical detents can arrive while the prior UIA validation is in flight.
 // Feed a complete movement and reversal before the mock worker is released.
 const start=lines.length;
 for(const ticks of [1,1,1,1,1,1,1,1,-1,-1,-1])event('dialRotate',0,{ticks});
 const motion=()=>lines.slice(start).filter(s=>s.startsWith('INPUT 11 ')).map(s=>Number(s.split(' ')[2]));
 await wait(()=>motion().includes(-3));
 const inputs=motion();
 assert.equal(inputs.filter(n=>n>0).reduce((a,b)=>a+b,0),8);
 assert.equal(inputs.at(-1),-3);
 assert.ok(inputs.length<=3,'Burst waited for one Edit lookup per physical detent');
 for(let i=0;i<4;i++)event('dialUp',i);
 await wait(()=>seen.filter(c=>c.op==='navigate').length===4);
 assert.deepEqual(seen.filter(c=>c.op==='navigate').map(c=>[c.group,c.direction]),[['channel',-1],['channel',1],['scene',-1],['scene',1]]);
 const before=lines.filter(s=>s.startsWith('WRITE')).length;
 for(const p of state.params)p.value='6.31';
 await wait(()=>[0,1,2,3].every(i=>feedback.some(f=>f.context==='dial'+i&&f.payload.value==='6.31')));
 assert.equal(lines.filter(s=>s.startsWith('WRITE')).length,before);
 console.log('PASS competing client, four encoder addresses, signed and batched rotation, channel/scene pushes, feedback without echo');
 }finally{host?.onclose?.();idle?.destroy();bridge.stdin.end('\n');cp.spawn=original;}
})().catch(e=>{console.error(e);process.exitCode=1;});
