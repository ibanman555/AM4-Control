'use strict';
const fs=require('node:fs'), path=require('node:path');
const {performance}=require('node:perf_hooks');
const base=path.join(process.env.LOCALAPPDATA||require('node:os').tmpdir(),'AM4-Control','DirectTest');
const cap=180000000;
let stream,scope,seq=0,used=0,dropped=0,lines=[],busy=false;
function record(event,fields={}){
  if(!stream || used>=cap)return;
  if(lines.length>=2048){dropped++;return;}
  const row=JSON.stringify({seq:++seq,utc:new Date().toISOString(),ms:performance.now(),event,...fields})+'\n';
  const bytes=Buffer.byteLength(row);
  if(used+bytes>cap){used=cap;return;}
  used+=bytes;lines.push(row);
}
function flush(){
  if(!stream||busy||!lines.length)return;
  const current=stream;
  busy=true;current.write(lines.join(''),()=>{if(current===stream)busy=false;});lines=[];
}
function end(){
  if(!stream)return Promise.resolve();
  record('stop',{dropped});
  const current=stream;stream=undefined;
  const p=new Promise(resolve=>current.end(lines.join(''),resolve));
  lines=[];return p;
}
function start(enabled,folder=base){
  if(!enabled||stream||fs.existsSync(path.join(folder,'logging.off')))return;
  try{
    fs.mkdirSync(folder,{recursive:true});
    const current=fs.createWriteStream(path.join(folder,'plugin.jsonl'),{flags:'w'});
    stream=current;seq=used=dropped=0;busy=false;
    current.on('error',()=>{if(current===stream){stream=undefined;lines=[];}});
    record('start',{pid:process.pid,version:'0.2.54.2',timeOrigin:performance.timeOrigin});
  }catch{}
}
const timer=setInterval(flush,100);timer.unref();
function withTurn(cmd,fn){const previous=scope;scope=cmd;try{return fn();}finally{scope=previous;}}
module.exports={record,start,end,flush,withTurn,cap,turn:()=>scope,currentTurn:()=>scope?.traceId,now:()=>performance.now()};
