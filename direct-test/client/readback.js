'use strict';
const {target}=require('./motion');
const {resolve}=require('./controls');
const {targetReady}=require('./session');
const log=require('./latency');

// This is a display-only layer. Never change the editor's live peer values,
// motion seeds, or selected controls. Unchanged Edit captions can trail a burst.
// An independent Edit change always wins over the short history of this turn.
function readbacks(now=log.now,record=log.record){
  const current=new Map();
  function discard(c,reason){
    const r=current.get(c);
    if(!r)return;
    current.delete(c);
    record('readback_end',{reason,id:r.id,turnId:r.turnId,ageMs:now()-r.at});
  }
  function reset(reason){for(const c of current.keys())discard(c,reason);}
  function accept(sample,state,view,revision){
    const {turn:q,key,text,block,address,index,id}=sample,p=state?.params?.[q.index];
    if(!view || view.token!==q.token || q.revision!==revision || view.role!=='param' ||
       4*view.page+view.col!==q.index || !targetReady(state) || target(state)!==key ||
       !p || p.id!==q.id || p.name!==q.name || p.enabled===false ||
       !['knob','range','number'].includes(p.kind))return false;
    const mapped=resolve(state,p);
    if(mapped.block!==block || mapped.address!==address)return false;
    const c=q.context,t=now(),prev=current.get(c);
    const recent=prev && prev.key===key && t-prev.at<200;
    const history=recent?[prev.text,...prev.history].slice(0,6):[];
    current.set(c,{key,text,id,turnId:q.traceId,token:q.token,at:t,from:p.value,history,
                   first:recent?prev.first:t,reported:recent&&prev.reported});
    record('hardware_readback',{id,turnId:q.traceId,index,block,address,text,editor:p.value});
    return true;
  }
  function shown(c,view,s,p){
    const r=current.get(c);
    if(!r)return p;
    if(!p || r.token!==view.token || !targetReady(s) || target(s)!==r.key)discard(c,'layout');
    else if(p.value===r.text)discard(c,'caught up');
    else if(now()-r.at>=2500)discard(c,'unconfirmed by editor');
    else if(p.value!==r.from && !(now()-r.at<160 && r.history.includes(p.value)))discard(c,'editor changed');
    else return {...p,value:r.text};
    return p;
  }
  function poll(repaint){
    const t=now();
    for(const [c,r] of current){
      if(!r.reported && t-r.first>=250){
        r.reported=true;
        record('editor_behind',{id:r.id,turnId:r.turnId,ageMs:t-r.first,text:r.text});
      }
      if(t-r.at>=2500 || (t-r.at>=160 && !r.checked)){
        r.checked=true;repaint(c);
      }
    }
  }
  return {accept,shown,discard,reset,poll};
}
module.exports={readbacks};
