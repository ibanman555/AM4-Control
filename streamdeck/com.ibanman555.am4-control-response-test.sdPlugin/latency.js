// Observation only. No timers or commands are used to change control behavior.
const fs=require('node:fs'),path=require('node:path'),os=require('node:os');
const {performance}=require('node:perf_hooks');
const file=path.join(os.tmpdir(),'AM4-Latency-'+process.pid+'.jsonl');
let buffer=[],writing=false,seq=0,scope=null,dropped=0,total=0;
function record(event,fields={}){
  try{
    if(total>=60000 || buffer.length>=4096){dropped++;return;}
    buffer.push(JSON.stringify({seq:++seq,utc:new Date().toISOString(),ms:performance.now(),event,...fields}));total++;
  }catch{}
}
function flush(){
  if(writing||(!buffer.length&&!dropped))return;
  const rows=buffer;buffer=[];
  if(dropped){rows.push(JSON.stringify({event:'trace_dropped',count:dropped,utc:new Date().toISOString()}));dropped=0;}
  writing=true;fs.appendFile(file,rows.join('\n')+'\n',err=>{writing=false;if(err)process.stderr.write('Latency log write failed: '+err.message+'\n');});
}
const timer=setInterval(flush,500);timer.unref();
process.on('exit',()=>{try{if(buffer.length||dropped)fs.appendFileSync(file,buffer.join('\n')+'\n'+(dropped?JSON.stringify({event:'trace_dropped',count:dropped})+'\n':''));}catch{}});
function withTurn(cmd,fn){const previous=scope;scope=cmd?.traceId??null;try{return fn();}finally{scope=previous;}}
record('start',{version:'0.2.53.0',baseline:'0.2.51.0',pid:process.pid});
module.exports={record,flush,withTurn,currentTurn:()=>scope,now:()=>performance.now()};
