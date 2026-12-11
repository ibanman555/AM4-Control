'use strict';
const fs=require('node:fs'),path=require('node:path'),{performance}=require('node:perf_hooks');
// Bounded asynchronous writes; no disk IO on encoder event hot path.
function createTrace(folder){
  const file=path.join(folder,`encoder-beta-${process.pid}-${Date.now()}.jsonl`);let buffer=[],writing=false,closed=false,seq=0,total=0,dropped=0;
  function record(event,fields={}){if(closed)return;if(total>=60000||buffer.length>=4096){dropped++;return;}buffer.push(JSON.stringify({seq:++seq,ms:performance.now(),utc:new Date().toISOString(),event,...fields}));total++;}
  async function flush(){if(writing||(!buffer.length&&!dropped))return;writing=true;const rows=buffer;buffer=[];if(dropped){rows.push(JSON.stringify({event:'trace_dropped',count:dropped}));dropped=0;}try{await fs.promises.appendFile(file,rows.join('\n')+'\n',{mode:0o600});}catch(e){console.error('trace write failed:',e.message);}finally{writing=false;}}
  const timer=setInterval(flush,500);timer.unref();record('start',{version:'0.1.1',baseline:'0.2.53',mode:'diagnostic-no-midi'});
  async function close(){clearInterval(timer);closed=true;while(writing)await new Promise(r=>setTimeout(r,10));await flush();}
  return {record,close,now:()=>performance.now()};
}
module.exports={createTrace};
