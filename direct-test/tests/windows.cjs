'use strict';
const assert=require('node:assert/strict'),test=require('node:test');
const path=require('node:path'),fs=require('node:fs');
const cp=require('node:child_process'),readline=require('node:readline');
const {once}=require('node:events');
const folder=path.resolve(__dirname,'../build/extracted/com.ibanman555.am4-control-direct-test.sdPlugin');
const exe=path.join(folder,'engine','AM4-Direct-Engine.exe');
const {embedded}=require(path.join(folder,'managed'));
const sleep=n=>new Promise(r=>setTimeout(r,n));
async function until(check){
  for(let i=0;i<200;i++){if(check())return;await sleep(25);}
  assert.fail('Timeout: '+check);
}
function child(pid=process.pid){
  const p=cp.spawn(exe,['--fixture',String(pid)],{windowsHide:true});
  p.lines=[];readline.createInterface({input:p.stdout}).on('line',s=>p.lines.push(s));
  p.stderr.on('data',chunk=>console.error(String(chunk)));
  p.line=s=>p.stdin.write(s+'\n');
  p.waitFor=s=>until(()=>p.lines.some(line=>line.startsWith(s)));
  return p;
}
test('real engine IPC, no MIDI fixture: single owner, command expiry, duplicate, USB hotplug simulation, EOF',async t=>{
  const p=child();t.after(()=>p.kill());await p.waitFor('ONLINE 1');
  const duplicate=child();assert.equal((await once(duplicate,'close'))[0],5);assert.ok(duplicate.lines.includes('BUSY'));
  const cmd=(id,gen=1,deadline=Date.now()+180)=>p.line(id+' '+gen+' '+deadline+' SET 11 500');
  cmd(1);await p.waitFor('REPLY 1 1 sent 1');await p.waitFor('TEST F000017415013A000B0002000000040000000003785DF7');
  cmd(1);await p.waitFor('REPLY 1 1 duplicate 0');
  cmd(2,1,Date.now()-10);await p.waitFor('REPLY 2 1 expired 0');
  p.line('UNPLUG');await p.waitFor('OFFLINE 1');
  cmd(3);await p.waitFor('REPLY 3 1 offline 0');
  p.line('REPLUG');await p.waitFor('ONLINE 2');
  cmd(4);await p.waitFor('REPLY 4 1 offline 0');cmd(5,2);await p.waitFor('REPLY 5 2 sent 1');
  assert.equal(p.lines.filter(x=>x.startsWith('TEST ')).length,2);
  p.stdin.end();assert.equal((await once(p,'close'))[0],0);
});
test('parent process killed while stdin remains open releases singleton and exits',async t=>{
  const owner=cp.spawn(process.execPath,['-e','setInterval(()=>{},1000)']);
  const p=child(owner.pid);t.after(()=>{p.kill();owner.kill();});await p.waitFor('ONLINE 1');
  owner.kill();await until(()=>p.exitCode!==null);assert.equal(p.exitCode,0);
});
test('plugin starts its extracted sibling silently, relaunches on failure and stops on profile exit',async t=>{
  let p,calls=0;
  const e=embedded(()=>{},(file,args,opts)=>{
    assert.equal(file,exe);assert.ok(opts.windowsHide);assert.equal(opts.shell,false);
    calls++;p=cp.spawn(file,args,opts);return p;
  },true);
  t.after(()=>e.close());
  e.start();e.start();await until(()=>e.status()==='connected');assert.equal(calls,1);
  assert.ok(e.send('DIRECT 78 1 3 1'));await sleep(80);
  p.kill();await until(()=>calls===2 && e.status()==='connected');
  e.stop();await until(()=>p.exitCode!==null);assert.equal(p.exitCode,0);
  assert.equal(e.send('DIRECT 78 1 3 1'),false);
});
test('live Node 24 Stream Deck event entry, simulated host, no MIDI endpoints used',async t=>{
  const saved=global.WebSocket;const sent=[];
  let socket;
  global.WebSocket=class {constructor(url){socket=this;assert.equal(url,'ws://127.0.0.1:5555');this.readyState=1;}
    send(s){sent.push(JSON.parse(s));}};
  const old=process.argv;
  process.argv=['node','plugin.js','-port','5555','-pluginUUID','instance','-registerEvent','registerPlugin'];
  try{
    require(path.join(folder,'plugin.js'));socket.onopen();
    assert.deepEqual(sent[0],{event:'registerPlugin',uuid:'instance'});
    socket.onmessage({data:JSON.stringify({event:'keyUp',action:'com.ibanman555.am4-control-direct-test.open',device:'deck'})});
    assert.equal(sent[1].event,'switchToProfile');assert.deepEqual(sent[1].payload,{page:0,profile:'am4-control-direct-054'});
  }finally{socket?.onclose?.();global.WebSocket=saved;process.argv=old;}
});
