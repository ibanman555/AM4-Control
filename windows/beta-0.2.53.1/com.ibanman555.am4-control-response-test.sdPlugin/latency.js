// No disk logging, trace buffer, flush timer or exit hook in the beta.
// Retain the timing and scope API used by the existing scheduler.
const {performance}=require('node:perf_hooks');
let scope=null;
function record(){}
function flush(){}
function withTurn(cmd,fn){const previous=scope;scope=cmd?.traceId??null;try{return fn();}finally{scope=previous;}}
module.exports={record,flush,withTurn,currentTurn:()=>scope,now:()=>performance.now()};
