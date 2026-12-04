const {spawn} = require('node:child_process');
const path = require('node:path');
const readline = require('node:readline');

const {tile,symbols}=require('./tiles');
const prefix = 'com.ibanman555.am4-exact-gain.';
const profile = 'am4-exact-gain';
const pageCount = 32;

function blockView(host, pluginUUID, gainBridge, makeDials) {
  const visible = new Map();
  const migratedDevices = new Set();
  const queue = [];
  const steps = [];
  let pendingPreset, running, peekTimer, pendingFeedback;
  const logPath=path.join(require('node:os').tmpdir(),'AM4-Response-Test.log');
  const fs=require('node:fs');
  let logged=0;
  function trace(line){
    if(logged++<500)fs.appendFile(logPath,new Date().toISOString()+' '+line+'\n',()=>{});
  }
  trace('Response Test 3 started');
  function stopFeedback(){
    clearTimeout(peekTimer);
    pendingFeedback=undefined;
  }
  function requestFeedback(){
    const watch=pendingFeedback;
    if(!watch)return;
    if(!visible.size || Date.now()-watch.sent>=650){
      trace('dial='+watch.cmd.name+' feedback=timeout');
      stopFeedback();return;
    }
    if(busy || queue.length){peekTimer=setTimeout(requestFeedback,20);return;}
    queue.push({...watch.cmd,op:'peek'});
    pump();
  }
  function observeFeedback(state){
    const watch=pendingFeedback;
    if(!watch)return;
    const cmd=watch.cmd,p=state.params?.[cmd.index];
    if(state.selected!==cmd.slot || state.preset!==cmd.preset ||
       state.identity!==cmd.identity || state.model!==cmd.model || p?.id!==cmd.id ||
       !visible.has(cmd.context)){stopFeedback();return;}
    if(p.value!==watch.value && !watch.changed){
      trace('dial='+cmd.name+' editorValueMs='+(Date.now()-watch.sent)+' value='+p.value);
      watch.changed=true;
    }
    if(dials?.meter?.(state,p)!==watch.level){
      trace('dial='+cmd.name+' meterMs='+(Date.now()-watch.sent));
      stopFeedback();return;
    }
    if(running?.op==='peek'){
      clearTimeout(peekTimer);
      peekTimer=setTimeout(requestFeedback,30);
    }
  }
  function presetStep(s) {
    if (!Number.isInteger(s.preset) || s.preset < 0 || s.preset > 103) {
      steps.length = 0; pendingPreset = undefined; return;
    }
    if (pendingPreset && s.preset === pendingPreset.from) {
      if (Date.now() < pendingPreset.until) return;
      steps.length = 0;
    }
    pendingPreset = undefined;
    if (!steps.length) return;
    const next = s.preset + steps.shift();
    if (next >= 0 && next <= 103 && gainBridge?.send('PRESET ' + next)) {
      pendingPreset = {from:s.preset, until:Date.now() + 3000};
    }
  }
  let worker, busy = false, last, signature;
  const dials=makeDials?.(gainBridge,()=>{for(const [c,v] of visible) paint(c,v);});
  function send(event, device, context, payload) {
    host.send(JSON.stringify({event, device, context, payload}));
  }
  function switchPage(device, page) {
    send('switchToProfile', device, pluginUUID, {profile, page});
  }
  function paint(c, view) {
    const {role, col, page, device} = view;
    const s = last;
    if (role === 'slot') {
      const name = s?.slots[col] || '—';
      const active = s?.selected === col;
      const image=tile(name,active,s?.slotLabels?.[col]);
      if (view.image!==image) { send('setImage',device,c,{image});view.image=image; }
      send('setTitle',device,c,{title:name==='—' || Object.hasOwn(symbols,name) ? '' : name});
    } else if (role === 'param') {
      const p = s?.params[4*page + col];
      const level=p ? dials?.meter?.(s,p) : null;
      const feedback={caption:p?.name || (col===0 ? s?.hint || '' : ''),
        value:p?.value ?? '', indicator:{value:level ?? 0,enabled:level!=null}};
      const encoded=JSON.stringify(feedback);
      if(encoded!==view.feedback){send('setFeedback',device,c,feedback);view.feedback=encoded;}
    }
  }
  function refresh(s) {
    const key = JSON.stringify(s);
    if (key === signature) return;
    signature = key;
    last = s;
    for (const [c,v] of visible) paint(c,v);
  }
  let gainView, gainGeneration=0;
  function locateGain(){
    gainGeneration++;
    gainView=undefined;
    if(!last || last.slots[last.selected]!=='AMP')return;
    for(const [context,v] of visible){
      const index=4*v.page+v.col,p=last.params[index];
      if(v.role==='param' && p?.name==='Gain' && p.kind==='knob'){
        gainView={op:'gainFeedback',generation:gainGeneration,context,index,id:p.id,name:p.name,
          slot:last.selected,model:last.model,identity:last.identity,preset:last.preset};
        return;
      }
    }
  }
  function exactLayout(){
    if (!gainBridge.online() || !gainView || pendingPreset || steps.length) return null;
    const g=gainView, view=visible.get(g.context), param=last.params[g.index];
    if (!view || require('./direct').resolve(last,param).address!==11) return null;
    const key=JSON.stringify([g.context,g.preset,g.slot,g.model,g.identity,g.id,last.slotLabels?.[g.slot]]);
    const token=require('node:crypto').createHash('sha256').update(key).digest('hex').slice(0,32);
    return {token,col:view.col,value:param.value};
  }
  let exactBusy=false;
  const exactServer=require('./exact-server')(exactLayout,async(token,value)=>{
    if(exactBusy || exactLayout()?.token!==token || queue.length) return false;
    exactBusy=true;
    try {
      const validated=await new Promise(resolve=>{
        const timeout=setTimeout(()=>resolve(false),500);
        queue.push({...gainView,op:'exactCheck',finish:ok=>{clearTimeout(timeout);resolve(ok);}});
        pump();
      });
      if(!validated || queue.length || exactLayout()?.token!==token) return false;
      return await gainBridge.absolute(value);
    } finally {exactBusy=false;}
  });
  function pump(idleCommand) {
    if (!visible.size || busy) return;
    if (!worker) {
      const exe = path.join(process.env.SystemRoot, 'System32', 'WindowsPowerShell', 'v1.0', 'powershell.exe');
      const child = spawn(exe, ['-NoLogo','-NoProfile','-NonInteractive','-ExecutionPolicy','Bypass',
        '-File',path.join(__dirname,'editor.ps1')], {windowsHide:true,stdio:['pipe','pipe','ignore']});
      worker = child;
      const lines = readline.createInterface({input:child.stdout});
      lines.on('line',line=>{
        try {
          const state = JSON.parse(line);
          if(running?.op==='exactCheck'){
            running.finish(state.gainSample!=null);busy=false;if(queue.length)pump();return;
          }
          if(running?.op==='gainFeedback'){
            if(gainView && running.generation===gainGeneration){
              if(state.gainSample==null){ gainView=undefined; }
              else {
                const p=last.params[running.index];
                if(state.gainSample!==p.value){
                  p.value=state.gainSample;
                  signature=undefined;
                  for(const [c,v] of visible)if(v.role==='param' && 4*v.page+v.col===running.index)paint(c,v);
                }
              }
            }
            busy=false;
            if(queue.length)pump();
            return;
          }
          gainBridge?.watch(visible.size>0);
          presetStep(state);

          observeFeedback(state);
          if(running?.op==='turn'){
            trace('dial='+running.name+' ticks='+running.ticks+' dispatchMs='+(Date.now()-running.at)+' workerMs='+(Date.now()-running.started)+' fastRead='+state.fastRead+' validated='+!!state.turnTicks);
            running.fast=state.fastRead;delete state.fastRead;
          }
          if (state.turnTicks && state.params[state.turnIndex]) {
            dials?.turn(state,state.params[state.turnIndex],state.turnTicks);
            stopFeedback();
            if(running?.fast){
              const p=state.params[state.turnIndex];
              pendingFeedback={cmd:running,sent:Date.now(),value:p.value,level:dials?.meter?.(state,p)};
              peekTimer=setTimeout(requestFeedback,20);
            }
            delete state.turnIndex;
            delete state.turnTicks;
          }
          const sectionView=visible.get(state.sectionContext);
          delete state.sectionContext;
          refresh(state);
          locateGain();
          if (sectionView?.page) switchPage(sectionView.device,0);
        } catch { refresh({slots:[],params:[],selected:-1,hint:'Editor read error'}); }
        busy=false;
        if (queue.length) pump();
      });
      child.stdin.on('error',()=>child.kill());
      child.on('error',()=>{});
      child.on('close',()=>{
        stopFeedback(); gainView=undefined;worker=undefined; busy=false;queue.length=0;
        refresh({slots:[],params:[],selected:-1,hint:'Editor helper offline'});
      });
    }
    busy=true;
    running=queue.shift() || idleCommand || {op:'read'}; running.started=Date.now();
    worker.stdin.write(JSON.stringify(running)+'\n');
  }
  let nextLayout=0;
  const timer=setInterval(()=>{
    if(busy || !visible.size)return;
    if(Date.now()>=nextLayout){nextLayout=Date.now()+450;pump();}
    else if(gainView)pump(gainView);
  },16);
  function handle(msg) {
    const {action,event,device,context,payload={}}=msg;
    const role=action?.slice(prefix.length);
    if(pendingFeedback && (event==='keyUp' || event==='dialUp' || event==='touchTap' ||
       (event==='willDisappear' && context===pendingFeedback.cmd.context)))stopFeedback();
    if (!action?.startsWith(prefix) || !['open','slot','param','back','preset-up','preset-down','tuner'].includes(role)) return false;
    if (event==='keyUp' && (role==='preset-up' || role==='preset-down') && steps.length < 32) {
      steps.push(role==='preset-up' ? 1 : -1);
      pump();
    }
    if (event==='keyUp' && role==='tuner' && queue.length<128) { queue.push({op:'tuner'});pump(); }
    if (event==='keyUp' && role==='open') switchPage(device,0);
    if (event==='keyUp' && role==='back') send('switchToProfile',device,pluginUUID,{});
    if (role==='back' && event==='willAppear') {
      // Older bundled layouts also have Back on every page. Upgrade once per
      // device so navigating Back through profile history cannot trap the user.
      if (payload.settings?.navigationLayout !== 2 && !migratedDevices.has(device)) {
        migratedDevices.add(device);
        switchPage(device,0);
      }
      send('setImage',device,context,{image:tile('',false)});
      send('setTitle',device,context,{title:'Back'});
    }
    if (!['param','slot'].includes(role)) return true;
    if (event==='willDisappear') { visible.delete(context); locateGain(); if (!visible.size) { steps.length=0; pendingPreset=undefined; gainBridge?.watch(false); } }
    if (event==='willAppear') {
      const col=payload.coordinates?.column, page=payload.settings?.page;
      if (!Number.isInteger(col)||col<0||col>3||!Number.isInteger(page)||page<0||page>=pageCount) return true;
      if (role==='param') send('setFeedbackLayout',device,context,{layout:'dial-layout.json'});
      visible.set(context,{role,col,page,device});paint(context,visible.get(context));pump();
    }
    const v=visible.get(context);
    if (!v || !last) return true;
    if (event==='keyUp' && role==='slot' && last.slots[v.col]) {
      queue.push({op:'select',slot:v.col});pump();
      if (v.page) switchPage(device,0);
    }
    if (role==='param' && (event==='dialUp' || (event==='touchTap' && !payload.hold))) {
      const tap=event==='touchTap';
      const group=tap ? 'section' : v.col<2 ? 'channel' : 'scene';
      if ((group==='scene' || last.selected>=0) && queue.length<128) {
        const direction=(tap ? v.col<2 : v.col%2===0) ? -1 : 1;
        queue.push({op:'navigate',group,direction,preset:last.preset,slot:last.selected,
          block:last.slots[last.selected],context});
        pump();
      }
    }
    if (event==='dialRotate' && role==='param' && Number.isInteger(payload.ticks) && payload.ticks) {
      const index=4*v.page+v.col,p=last.params[index];
      if (p && queue.length<128) {
        queue.push({op:'turn',context,at:Date.now(),preset:last.preset,slot:last.selected,model:last.model,identity:last.identity,index,id:p.id,name:p.name,ticks:payload.ticks});
        pump();
      }
    }
    // Native SD+ swipes select an actual profile page. Trailing empty groups snap to the last populated page.
    if (event==='willAppear' && role==='param' && v.col===0 && last.params.length && !queue.length) {
      const end=Math.floor((last.params.length-1)/4);
      if (v.page>end) switchPage(device,end);
    }
    return true;
  }
  return {handle,close(){exactServer.close();clearInterval(timer);clearTimeout(peekTimer);visible.clear();worker?.kill();}};
}
module.exports = {blockView};
