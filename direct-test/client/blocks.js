const {spawn} = require('node:child_process');
const latency=require('./latency');
const {startClock,targetReady,channels}=require('./session');
const path = require('node:path');
const readline = require('node:readline');

const {tile,symbols}=require('./tiles');
const {typeStripTile}=require('./type-display');
const {blockBypassCommand}=require('./direct');
const prefix = 'com.ibanman555.am4-control-direct-test.';
const profile = 'am4-control-direct-054';
const pushLabels = ['Channel (-)', 'Channel (+)', 'Scene (-)', 'Scene (+)'];
const pageCount = 32;
// Always retain the live Active-Layout checks for each turn and visible sample.
// Only the expensive unsolicited full layout discovery is deferred by movement.
const idleLayoutMs=900, motionQuietMs=1200;
function idleScanDecision({now,nextLayout,lastMotion,hasFeedback,needsRecovery}) {
  if(needsRecovery || !hasFeedback) return now>=nextLayout?'read':'wait';
  if(now>=nextLayout && now-lastMotion>=motionQuietMs)return 'read';
  return 'feedback';
}

// The native profile has 32 pages, but only some contain parameters.
// Stop at the populated boundaries, including native profile wrap events.
function clampParameterPage(page, previous, parameterCount) {
  const end=Math.min(pageCount-1,Math.max(0,Math.ceil(parameterCount/4)-1));
  if (previous===0 && page===pageCount-1) return 0;
  if (previous===pageCount-1 && page===0 && end===pageCount-1) return end;
  return Math.min(end,Math.max(0,page));
}

function blockView(host, pluginUUID, gainBridge, makeDials) {
  const visible = new Map();
  const parameterPages = new Map();
  const tunerPresses = new Map();
  const blockPresses = new Map();
  const typePresses = new Map();
  const typeExitDown = new Set();
  const blockHoldMs = 1000;
  const typeHoldMs = 1000;
  const monotonic = () => require('node:perf_hooks').performance.now();
  let viewToken=0, latencyTurnId=0, latencyWorkerId=0, lastMotion=-Infinity, deferLogged=false;
  const tunerSaveHoldMs = 1000;
  const tunerImage = 'data:image/png;base64,' + require('node:fs').readFileSync(path.join(__dirname,'tuner-save.png')).toString('base64');
  const migratedDevices = new Set();
  const queue = [];
  const steps = [];
  let pendingPreset, running, peekTimer, pendingFeedback, waitingTurn;
  function trace(line){latency.record('detail',{line});}
  const letters=channels(),screen=require('./readback').readbacks();
  let status='Initializing MIDI',attempt=0,retryAt=0,retiring,revision=0,workerTimeout;
  function invalidate(reason){
    revision++;screen.reset(reason);
    stopFeedback();feedbackView=undefined;
    gainBridge.reset(reason);dials?.reset?.();
    for(let i=queue.length-1;i>=0;i--)if(['turn','peek','toggleBypass'].includes(queue[i].op))queue.splice(i,1);
  }
  function connection(state){
    if(state==='reset'){invalidate('program change');setEnabled(false);setEnabled(true);return;}
    status=({starting:'Initializing MIDI',connected:'Initializing Editor',reconnecting:'Connecting to AM4','waiting for AM4':'Connect AM4 USB',busy:'Direct Test in use',inactive:'',disconnected:'Connecting to AM4'})[state]??state;
    setEnabled(state==='connected');
    for(const [c,v] of visible) paint(c,v);
  }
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
       state.identity!==cmd.identity || state.model!==cmd.model || state.section!==cmd.section || p?.id!==cmd.id || p?.enabled===false ||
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
      invalidate('preset step');
      pendingPreset = {from:s.preset, until:Date.now() + 3000};
    }
  }
  let worker, busy = false, last, signature, readGap, enabled=true;
  const readGraceMs=1200;
  const dials=makeDials?.(gainBridge,()=>{for(const [c,v] of visible) paint(c,v);});
  gainBridge.onReadback?.(sample=>{
    const c=sample.turn.context,v=visible.get(c);
    if(!enabled || readGap || pendingPreset || steps.length || activeTypePress(v))return;
    if(screen.accept(sample,last,v,revision))paint(c,v);
  });
  function send(event, device, context, payload) {
    if(host.readyState===undefined || host.readyState===1)host.send(JSON.stringify({event, device, context, payload}));
  }
  function switchPage(device, page) {
    // Programmatic navigation (select block, change section, open profile,
    // or correct an overswipe) is not a native swipe from the old page.
    parameterPages.set(device,{page});
    trace('diagnostic profile page='+page);
    send('switchToProfile', device, pluginUUID, {profile, page});
  }
  function enforcePageBounds(device) {
    const entry=parameterPages.get(device);
    if (!enabled || !entry || readGap || !Number.isInteger(last?.preset) || last.selected<0 || !last.params?.length) return;
    if ([...typePresses].some(([c,p])=>p.armed && visible.get(c)?.device===device)) return;
    const target=clampParameterPage(entry.page,entry.previous,last.params.length);
    if(target!==entry.page) switchPage(device,target);
  }
  // The four SDK encoder canvases form a single 800 x 100 touch strip.
  // Scope the overlay to the initiating device and page, not other decks.
  function activeTypePress(view) {
    if(!view)return;
    for (const [context,press] of typePresses) {
      const owner=visible.get(context);
      if(press.armed && owner?.role==='param' && owner.device===view.device && owner.page===view.page) return press;
    }
  }
  function paintTypeDevice(device) {
    for(const [c,v] of visible)if(v.role==='param' && v.device===device)paint(c,v);
  }
  function paint(c, view) {
    const {role, col, page, device} = view;
    const s = last;
    if (role === 'slot') {
      const name = s?.slots[col] || '—';
      const active = s?.selected === col;
      const label=letters.label(s,col);
      const image=tile(name,active,label);
      if(view.image!==image)latency.record('channel_draw',{col,name,active,label});
      if (view.image!==image) { send('setImage',device,c,{image});view.image=image; }
      const title=name==='—' || Object.hasOwn(symbols,name) ? '' : name;
      if(view.title!==title){send('setTitle',device,c,{title});view.title=title;}
    } else if (role === 'param') {
      const raw = s?.params[4*page + col];
      const p = screen.shown(c,view,s,raw);
      if(view.gain && (!p || p.name!=='Gain' || s?.slots[s.selected]!=='AMP')){
        const info={caption:'AMP Gain',value:enabled?'Select Amp':status,indicator:{value:0,enabled:false}};
        if(view.feedback!==JSON.stringify(info)){send('setFeedback',device,c,info);view.feedback=JSON.stringify(info);}
        return;
      }
      const press=activeTypePress(view);
      if(press){
        if(s?.typeAvailable && sameTypeTarget(press))press.confirmedModel=s.model;
        const model=s?.typeAvailable && sameTypeTarget(press) ? s.model :
          (s?.selected>=0 && !sameTypeTarget(press)?'Selection changed':press.confirmedModel || 'Unavailable');
        const status=press.error?'Type: retry':(!s?.typeAvailable && press.confirmedModel?'Reloading':'Type mode');
        const layout='dial-layout-type.json';
        if(view.layout!==layout){send('setFeedbackLayout',device,c,{layout});view.layout=layout;view.feedback=undefined;}
        const feedback={strip:typeStripTile(col,model,status)};
        const encoded=JSON.stringify(feedback);
        if(encoded!==view.feedback){send('setFeedback',device,c,feedback);view.feedback=encoded;}
        if(col===0)view.problem=null;
        return;
      }
      const disabled=p?.enabled===false;
      const layout=disabled?'dial-layout-disabled.json':'dial-layout.json';
      if(view.layout!==layout){send('setFeedbackLayout',device,c,{layout});view.layout=layout;view.feedback=undefined;}
      const meters=dials.feedback(s,p);
      const cabCaption=p && s?.ampSection==='Cab' && ['Pan','M','Low Cut','High Cut','Mic Distance','Proximity','Position','Distance','Blend'].includes(p.name)
        ? (p.cabSide ? 'Cab '+p.cabSide+' ' : 'Cab Master ')+p.name : p?.name;
      const feedback={pushLabel:pushLabels[col],caption:cabCaption || (col===0 ? s?.hint || (status==='Connected'?'':status) : ''),
        value:disabled ? (p.value || 'Disabled') : p?.value ?? '', ...meters};
      if(disabled) view.problem=null;
      if(view.problem && view.problem.id===p?.id && view.problem.preset===s?.preset && view.problem.model===s?.model){
        if(view.problem.text.startsWith('Bridge') && gainBridge.status()==='connected')view.problem=null;
        else feedback.value=view.problem.text;
      }
      const encoded=JSON.stringify(feedback);
      if(encoded!==view.feedback){send('setFeedback',device,c,feedback);view.feedback=encoded;latency.record('display_send',{context:c,name:p?.name,value:feedback.value,rawValue:raw?.value,source:p===raw?'editor':'hardware',preset:s?.preset,identity:s?.identity,model:s?.model,section:s?.section,index:4*page+col,meter:feedback.indicator?.value});}
    }
  }
  function refresh(s) {
    // UIA may briefly lose the editor tree during normal repaint or reload.
    // Retain the last display for a bounded interval, but never use it for input.
    const incomplete=!Number.isInteger(s?.preset) || !Array.isArray(s.slots) || s.slots.length!==4 ||
      !Array.isArray(s.params) || s.hint==='No FX slots' || s.hint==='Open FX Edit' ||
      (last?.selected>=0 && (s.selected<0 || (last.params?.length>0 && !s.params.length)));
    if(incomplete && (readGap || last && Number.isInteger(last.preset))) {
      if(!readGap){
        readGap={since:monotonic(),reason:s.hint||'incomplete layout',published:false};
        trace('diagnostic editor read gap: '+readGap.reason+' preset='+s.preset+' selected='+s.selected+' params='+s.params?.length);
        invalidate('editor gap');queue.length=0;
        for(const p of blockPresses.values())clearTimeout(p.timer);blockPresses.clear();
        for(const [c,p] of typePresses)if(!p.armed)clearTypePress(c);
      }
      if(monotonic()-readGap.since<readGraceMs)return false;
      if(!readGap.published){readGap.published=true;trace('diagnostic editor read gap sustained');}
      if(Number.isInteger(s.preset) && s.slots?.length===4 && Array.isArray(s.params) && !['No FX slots','Open FX Edit'].includes(s.hint)){readGap=undefined;}
    } else if(!incomplete && readGap){
      trace('diagnostic editor recovered after '+Math.round(monotonic()-readGap.since)+'ms');readGap=undefined;
    }
    const key = JSON.stringify(s);
    if(s.selected>=0&&!targetReady(s)){
      if(key!==signature)latency.record('uncertain_target',{identity:s.identity,channel:s.channel,scene:s.scene,preset:s.preset});
      nextLayout=Math.min(nextLayout,monotonic()+120);
      for(const [c,v] of visible)if(v.role==='slot')paint(c,v);
    }
    if (key === signature) return true;
    signature = key;
    last = s;
    gainBridge.observe(s);
    // A model reload is not a selection change. A different confirmed target is.
    if(Number.isInteger(s.preset) && s.selected>=0 && s.identity) {
      for(const [c,p] of typePresses)if(!sameTypeTarget(p)){
        if(p.down)typeExitDown.add(c);
        clearTypePress(c);
      }
    }
    // A late editor read or a model/section change can shorten the list.
    // Recheck the visible page even when no new swipe event is delivered.
    for(const device of new Set([...visible.values()].filter(v=>v.role==='param').map(v=>v.device)))
      enforcePageBounds(device);
    for (const [c,v] of visible) paint(c,v);
    return true;
  }
  let feedbackView, generation=0;
  function locateControls(){
    generation++;
    if(readGap){feedbackView=undefined;return;}
    const controls=[];
    for(const v of visible.values()){
      const index=4*v.page+v.col,p=last?.params[index];
      if(v.role==='param' && p && ['knob','range','number','choice','toggle'].includes(p.kind) && p.enabled!==false && !controls.some(x=>x.index===index))
        controls.push({index,id:p.id,name:p.name});
    }
    feedbackView=controls.length?{op:'visibleFeedback',generation,controls,slot:last.selected,
      model:last.model,identity:last.identity,section:last.section,preset:last.preset}:undefined;
  }
  function pump(idleCommand) {
    // Only interrupt a background audit. The worker discards its partial
    // scan, replies once and validates the queued turn against live peers.
    if(busy && enabled && worker && running?.idleScan && !running.yieldRequested &&
       queue.some(q=>q.op==='turn')){
      running.yieldRequested=true;
      latency.record('layout_interrupt',{workerId:running.traceWorkerId});
      worker.stdin.write('{"op":"yield"}\n');
    }
    if (!enabled || !visible.size || busy || retiring || monotonic()<retryAt) return;
    for(let i=queue.length-1;i>=0;i--){
      const q=queue[i];
      if(q.op==='turn' && (monotonic()-q.traceFirstMs>100 || q.revision!==revision ||
          visible.get(q.context)?.token!==q.token)){
        queue.splice(i,1);latency.record('stale_turn',{turnId:q.traceId,name:q.name,ageMs:monotonic()-q.traceFirstMs,reason:'deadline, revision or view changed'});
      }
    }
    const hadQueued=queue.length>0;
    while(queue[0]?.op==='typeStep' && (visible.get(queue[0].context)?.token!==queue[0].token || typePresses.get(queue[0].context)?.gesture!==queue[0].gesture || !typePresses.get(queue[0].context)?.armed))queue.shift();
    if(hadQueued && !queue.length && !idleCommand)return;
    if(waitingTurn && queue[0]===waitingTurn)return;
    if (!worker) {
      const exe = path.join(process.env.SystemRoot, 'System32', 'WindowsPowerShell', 'v1.0', 'powershell.exe');
      const child = spawn(exe, ['-NoLogo','-NoProfile','-NonInteractive','-ExecutionPolicy','RemoteSigned',
        '-File',path.join(__dirname,'editor.ps1'),'-OwnerPid',String(process.pid)], {windowsHide:true,stdio:['pipe','pipe','pipe']});
      worker=child;busy=true;
      const clock=startClock();
      child.boot=clock;child.initial=true;
      latency.record('helper_start',{attempt:++attempt,pid:child.pid});
      function message(next){
        status=next;
        for(const [c,v] of visible)if(v.role==='param')paint(c,v);
      }
      function coldWatch(){
        clearTimeout(workerTimeout);
        workerTimeout=setTimeout(()=>{
          if(child!==worker)return;
          latency.record('helper_start_timeout',{phase:clock.phase(),elapsedMs:clock.age(),pid:child.pid});
          child.failed=true;child.kill();
        },Math.ceil(clock.remaining()));
      }
      message('Initializing Editor');coldWatch();
      let errorBudget=2048;
      child.stderr?.on('data',buf=>{
        if(errorBudget<=0)return;
        latency.record('helper_stderr',{phase:clock.phase(),error:buf.toString().slice(0,errorBudget)});
        errorBudget-=buf.length;
      });
      const lines = readline.createInterface({input:child.stdout});
      lines.on('line',line=>{
        if(child!==worker||child.failed)return;
        clearTimeout(workerTimeout);
        try {
          if(!enabled){busy=false;return;}
          const state = JSON.parse(line);
          if(!clock.ready()||state.stage){
            if(!clock.advance(state.stage) || (child.pid && +state.pid!==child.pid))throw Error('invalid initialization handshake');
            latency.record('helper_stage',{phase:state.stage,pid:state.pid,elapsedMs:clock.age(),scriptMs:state.elapsedMs});
            if(!clock.ready()){coldWatch();return;}
            queue.length=0; // No pre-ready navigation or SAVE may run after a cold boot.
            message('Synchronizing');busy=false;pump();return;
          }
          if(child.initial){
            child.initial=false;attempt=0;
            latency.record('helper_first_result',{elapsedMs:clock.age(),hint:state.hint});
          }
          if(state.slots){
            const next=Number.isInteger(state.preset)?'Connected':'Editor unavailable';
            if(status!==next){status=next;latency.record('helper_state',{status,hint:state.hint});}
          }
          latency.record('worker_reply',{validationMs:state.validationMs,workerId:running?.traceWorkerId,op:running?.op,turnId:running?.traceId,elapsedMs:latency.now()-running?.traceStart,queue:queue.length,fast:state.fastRead,validated:!!state.turnTicks,samples:state.samples?.map(p=>({index:p.index,value:p.value,enabled:p.enabled})),value:state.params?.[running?.index]?.value,hint:state.hint});
          delete state.validationMs;
          if(state.yielded){
            if(!running?.idleScan||!running.yieldRequested)throw Error('unexpected layout interruption');
            latency.record('layout_yielded',{workerId:running.traceWorkerId,elapsedMs:latency.now()-running.traceStart});
            nextLayout=0;busy=false;
            if(queue.length)pump();
            return;
          }
          if(running?.op==='visibleFeedback'){
            if(feedbackView && running.generation===generation){
              let availabilityChanged=false;
              for(const {index,value,enabled} of state.samples || []){
                const p=last.params[index];
                if(p && (p.value!==value || (typeof enabled==='boolean' && p.enabled!==enabled))){
                  if(typeof enabled==='boolean' && p.enabled!==enabled){p.enabled=enabled;availabilityChanged=true;}
                  p.value=value;signature=undefined;gainBridge.observe(last);
                  for(const [c,v] of visible)if(v.role==='param' && 4*v.page+v.col===index)paint(c,v);
                }
              }
              if(availabilityChanged)locateControls();
              observeFeedback(last);
              if((state.samples?.length||0)<running.controls.length){
                latency.record('layout_recovery',{reason:'incomplete live feedback',received:state.samples?.length||0,expected:running.controls.length});
                invalidate('incomplete feedback');nextLayout=0;
              }
            }
            busy=false;
            if(queue.length)pump();
            return;
          }
          gainBridge?.watch(visible.size>0);
          if(running?.op!=='turn' && running?.op!=='peek')presetStep(state);
          if(running?.op==='turn' && !state.turnTicks)
            latency.record('rejected_turn',{turnId:running.traceId,reason:state.hint||'UIA identity, availability or layout'});
          if(running?.op==='turn' && state.turnTicks){
            const p=state.params?.[state.turnIndex],q=running;
            if(!targetReady(state) || q.revision!==revision || pendingPreset || steps.length || q.traceFirstMs+100<latency.now() ||
                q.preset!==state.preset || q.identity!==state.identity || q.model!==state.model ||
                q.section!==state.section || q.slot!==state.selected || q.index!==state.turnIndex ||
                q.channel!==state.channel || q.scene!==state.scene || q.block!==state.slots?.[q.slot] ||
                q.id!==p?.id || q.name!==p?.name || p.enabled===false || q.ticks!==state.turnTicks ||
                visible.get(q.context)?.token!==q.token || activeTypePress(visible.get(q.context))){
              latency.record('rejected_turn',{turnId:q.traceId,reason:!targetReady(state)?'channel or scene unconfirmed':q.traceFirstMs+100<latency.now()?'input deadline':'changed panel',name:q.name,ageMs:latency.now()-q.traceFirstMs});
              delete state.turnIndex;delete state.turnTicks;
            }else if(gainBridge.waitForRefresh?.(q.traceId,()=>{
              if(waitingTurn!==q)return;
              waitingTurn=undefined;
              if(queue[0]===q)pump();
            })){
              // No MIDI was prepared. Recheck all identities against Edit after
              // the marker, with the original event time and 100 ms deadline.
              // Navigation and disconnect can still invalidate the queued turn.
              waitingTurn=q;queue.unshift(q);busy=false;
              return;
            }else{
              q.value=p.value;gainBridge.observe(state);
            }
          }

          observeFeedback(state);
          if(running?.op==='toggleBypass' && running.revision===revision && !pendingPreset){
            const cmd=running, view=visible.get(cmd.context);
            const wire=view && /^[A-D]$/.test(require('./session').channel(state.slotLabels?.[cmd.slot])) && (cmd.slot!==state.selected||targetReady(state)) && view.role==='slot' && view.col===cmd.slot &&
              view.token===cmd.token ? blockBypassCommand(state,cmd) : null;
            const sent=wire && gainBridge?.send(wire);
            trace('blockHold slot='+cmd.slot+' identity='+cmd.identity+' preset='+cmd.preset+
              ' command='+(wire || 'unmapped-or-stale')+' output='+(sent?'sent':wire?'offline':'skipped')+
              ' pipe='+gainBridge?.status());
          }
          if(running?.op==='typeStep') {
            const result=state.typeResult||state.hint||'no result';
            trace('typeStep direction='+running.direction+' model='+state.model+' available='+!!state.typeAvailable+' discovery='+state.typeDiagnostic+' result='+result);
            const press=typePresses.get(running.context);
            if(press?.gesture===running.gesture){
              press.error=!['changed','reload','unchanged'].includes(result);
              if(press.error){
                // Do not repeat a failed selection.
                for(let i=queue.length-1;i>=0;i--)if(queue[i].op==='typeStep' && queue[i].gesture===press.gesture)queue.splice(i,1);
              }
              const v=visible.get(running.context);if(v)paintTypeDevice(v.device);
            }
            delete state.typeResult;
          }
          if(running?.op==='turn'){
            trace('dial='+running.name+' ticks='+running.ticks+' dispatchMs='+(Date.now()-running.at)+' workerMs='+(Date.now()-running.started)+' fastRead='+state.fastRead+' validated='+!!state.turnTicks);
            running.fast=state.fastRead;delete state.fastRead;
          }
          if (state.turnTicks && state.params[state.turnIndex]?.enabled!==false && state.params[state.turnIndex] && visible.get(running?.context)?.token===running?.token && !activeTypePress(visible.get(running.context))) {
            const param=state.params[state.turnIndex];
            const result=latency.withTurn(running,()=>dials?.turn(state,param,state.turnTicks));
            latency.record('turn_result',{turnId:running.traceId,result,name:param.name,ticks:state.turnTicks,valueBefore:param.value,firstEventMs:running.traceFirstMs,lastEventMs:running.traceLastMs,eventCount:running.traceCount});
            const view=visible.get(running?.context);
            if(view){
              const pipe=gainBridge.status();
              const text=result==='offline' ? (pipe==='EBUSY'?'Bridge busy':'Bridge offline') : result==='unmapped'?'Unmapped':result==='unconfirmed'?'Check channel':null;
              view.problem=text?{id:param.id,preset:state.preset,model:state.model,text}:null;
              if(text || result==='sent'){
                trace('dial='+param.name+' output='+result+' pipe='+pipe+' model='+state.model+' block='+state.identity);
                paint(running.context,view);
              }
            }
            stopFeedback();
            if(running?.fast && result==='sent'){
              const p=state.params[state.turnIndex];
              pendingFeedback={cmd:running,sent:Date.now(),value:p.value,level:dials?.meter?.(state,p)};
              peekTimer=setTimeout(requestFeedback,20);
            }
            delete state.turnIndex;
            delete state.turnTicks;
          }
          const sectionView=visible.get(state.sectionContext);
          delete state.sectionContext;
          const accepted=refresh(state);
          locateControls();
          if (accepted && !readGap && sectionView?.page && Number.isInteger(state.preset) && state.selected>=0) switchPage(sectionView.device,0);
        } catch (e) {
          latency.record('helper_protocol_error',{message:String(e),phase:clock.phase()});
          child.failed=true;child.kill();return;
        }
        busy=false;
        if (queue.length) pump();
      });
      child.stdin.on('error',()=>child.kill());
      child.on('error',e=>latency.record('helper_error',{code:e.code,phase:clock.phase()}));
      child.on('close',(code,signal)=>{
        latency.record('helper_exit',{pid:child.pid,code,signal,elapsedMs:clock.age(),phase:clock.phase()});
        if(retiring===child){retiring=null;if(enabled)pump();return;}
        if(child!==worker)return;
        retryAt=monotonic()+Math.min(5000,250*2**Math.min(5,attempt));
        clearTimeout(workerTimeout);invalidate('editor worker exit');
        trace('diagnostic helper closed code='+code+' signal='+signal);
        stopFeedback(); feedbackView=undefined;worker=undefined; busy=false;queue.length=0;signature=undefined;
        for(const [c,p] of typePresses){if(p.down)typeExitDown.add(c);clearTypePress(c);}
        last=undefined;letters.reset();running=undefined;
        if(enabled)message(clock.ready()?'Editor unavailable':'Check Editor helper');
      });
      return;
    }
    busy=true;
    running=queue.shift() || idleCommand || {op:'read'}; running.started=Date.now();
    running.traceWorkerId=++latencyWorkerId;running.traceStart=latency.now();
    const timeout=worker.initial?30000:5000;
    workerTimeout=setTimeout(()=>{
      latency.record('worker_timeout',{op:running.op,timeout,pid:worker.pid,phase:worker.initial?'initial discovery':'request'});
      worker.failed=true;worker.kill();
    },timeout);
    latency.record('worker_start',{queueWaitMs:running.traceFirstMs==null?null:running.traceStart-running.traceFirstMs,workerId:running.traceWorkerId,op:running.op,turnId:running.traceId,name:running.name,ticks:running.ticks,queue:queue.length,firstEventMs:running.traceFirstMs,lastEventMs:running.traceLastMs});
    const {traceWorkerId,traceStart,traceId,traceFirstMs,traceLastMs,traceCount,...wireCommand}=running;
    worker.stdin.write(JSON.stringify(wireCommand)+'\n');
  }
  let nextLayout=0;
  const timer=setInterval(()=>{
    if(!enabled || !visible.size)return;
    screen.poll(c=>{
      const v=visible.get(c);
      if(v)paint(c,v);else screen.discard(c,'gone');
    });
    if(busy)return;
    if(queue.length){pump();return;}
    const now=monotonic();
    const hasFeedback=!!feedbackView;
    const decision=idleScanDecision({now,nextLayout,lastMotion,hasFeedback,needsRecovery:!!readGap});
    if(decision==='read'){
      nextLayout=now+(hasFeedback&&!readGap?idleLayoutMs:450);
      deferLogged=false;
      latency.record('layout_scan',{reason:hasFeedback&&!readGap?'idle':'recovery-or-discovery',quietMs:Number.isFinite(lastMotion)?now-lastMotion:null});
      pump({op:'read',idleScan:hasFeedback&&!readGap});
    } else if(decision==='feedback'){
      if(now>=nextLayout&&!deferLogged){deferLogged=true;latency.record('layout_deferred',{quietMs:now-lastMotion});}
      pump(feedbackView);
    }
  },16);
  let typeGesture=0;
  function clearTypePress(context){
    const press=typePresses.get(context);
    clearTimeout(press?.timer);typePresses.delete(context);
    if(press)for(let i=queue.length-1;i>=0;i--)if(queue[i].op==='typeStep' && queue[i].gesture===press.gesture)queue.splice(i,1);
    return press;
  }
  function sameTypeTarget(press){
    return last && press.preset===last.preset && press.slot===last.selected &&
      press.identity===last.identity && press.block===last.slots[last.selected];
  }
  function exitTypeDevice(device){
    for(const [c,p] of typePresses)if(visible.get(c)?.device===device){
      if(p.down)typeExitDown.add(c);
      clearTypePress(c);
    }
    paintTypeDevice(device);enforcePageBounds(device);
  }
  function armTypePress(context,v,press){
    if(readGap || typePresses.get(context)!==press || visible.get(context)!==v || !sameTypeTarget(press))return false;
    press.armed=true;stopFeedback();screen.reset('TYPE');
    // No hidden parameter adjustments should be applied while TYPE mode is visible.
    for(let i=queue.length-1;i>=0;i--)if(queue[i].op==='turn' && visible.get(queue[i].context)?.device===v.device)queue.splice(i,1);
    paintTypeDevice(v.device);return true;
  }
  function startTypePress(context,v){
    const press={started:monotonic(),down:true,armed:false,twisted:false,gesture:++typeGesture,
      preset:last.preset,slot:last.selected,identity:last.identity,block:last.slots[last.selected],confirmedModel:last.typeAvailable?last.model:null};
    typePresses.set(context,press);
    press.timer=setTimeout(()=>{
      armTypePress(context,v,press);
    },typeHoldMs);
    return press;
  }
  function handle(msg) {
    const {action,event,device,context,payload={}}=msg;
    const gain=action===prefix+'gain';
    const role=gain?'param':action?.slice(prefix.length);
    if(pendingFeedback && (event==='keyUp' || event==='dialUp' || event==='touchTap' ||
       (event==='willDisappear' && context===pendingFeedback.cmd.context)))stopFeedback();
    if (!action?.startsWith(prefix) || !['open','slot','param','back','preset-up','preset-down','tuner'].includes(role)) return false;
    if (event==='keyUp' && ['open','back','preset-up','preset-down','slot'].includes(role) && [...typePresses.keys()].some(c=>visible.get(c)?.device===device)) exitTypeDevice(device);
    if (event==='keyUp' && (role==='preset-up' || role==='preset-down') && steps.length < 32) {
      invalidate('preset button');steps.push(role==='preset-up' ? 1 : -1);
      pump();
    }
    if (role==='tuner') {
      const enqueue = op => { if (queue.length<128) { queue.push({op});pump(); } };
      if (event==='willAppear' || event==='willDisappear') {
        clearTimeout(tunerPresses.get(context)?.timer);
        tunerPresses.delete(context);
        if (event==='willAppear') {
          send('setImage',device,context,{image:tunerImage});
          send('setTitle',device,context,{title:''});
        }
      } else if (event==='keyDown' && !tunerPresses.has(context)) {
        const press={started:require('node:perf_hooks').performance.now(),held:false};
        tunerPresses.set(context,press);
        press.timer=setTimeout(()=>{
          if(tunerPresses.get(context)!==press)return;
          press.held=true;
          enqueue('save');
        },tunerSaveHoldMs);
      } else if (event==='keyUp') {
        const press=tunerPresses.get(context);
        if(press){
          clearTimeout(press.timer);
          tunerPresses.delete(context);
          // A delayed timer must never turn a long hold into a tuner tap.
          if(!press.held)enqueue(require('node:perf_hooks').performance.now()-press.started>=tunerSaveHoldMs?'save':'tuner');
        }
      }
      return true;
    }
    if (event==='keyUp' && role==='open') switchPage(device,0);
    if (event==='keyUp' && role==='back') { parameterPages.delete(device);send('switchToProfile',device,pluginUUID,{}); }
    if (role==='back' && event==='willAppear') {
      // Older bundled layouts also have Back on every page. Upgrade once per
      // device so navigating Back through profile history cannot trap the user.
      if (payload.settings?.navigationLayout !== 3 && !migratedDevices.has(device)) {
        migratedDevices.add(device);
        switchPage(device,0);
      }
      send('setImage',device,context,{image:tile('',false)});
      send('setTitle',device,context,{title:'Back'});
    }
    if (!['param','slot'].includes(role)) return true;
    if (event==='willDisappear') { screen.discard(context,'gone');trace('diagnostic view disappear role='+role+' page='+visible.get(context)?.page+' col='+visible.get(context)?.col);typeExitDown.delete(context);clearTimeout(blockPresses.get(context)?.timer);blockPresses.delete(context);const endedType=clearTypePress(context);visible.delete(context);if(endedType?.armed)paintTypeDevice(device); locateControls(); if (!visible.size) { steps.length=0; pendingPreset=undefined; gainBridge?.watch(false); } }
    if (event==='willAppear') {
      screen.discard(context,'new context');typeExitDown.delete(context);clearTimeout(blockPresses.get(context)?.timer);blockPresses.delete(context);const endedType=clearTypePress(context);if(endedType?.armed)paintTypeDevice(device);
      const col=gain?0:payload.coordinates?.column, page=gain?0:payload.settings?.page;
      if (!Number.isInteger(col)||col<0||col>3||!Number.isInteger(page)||page<0||page>=pageCount) return true;
      if (role==='param') {
        if (col===0) {
          const previous=parameterPages.get(device)?.page;
          parameterPages.set(device,{page,previous});
        }
      }
      trace('diagnostic view appear role='+role+' page='+page+' col='+col);
      visible.set(context,{role,col,page,device,gain,token:++viewToken});
      if(role==='param' && col===0) enforcePageBounds(device);
      paint(context,visible.get(context));pump();
    }
    const v=visible.get(context);
    if (!v || !last) return true;
    if(gain && (event!=='dialRotate'||last.slots[last.selected]!=='AMP'||last.params[0]?.name!=='Gain'))return true;
    if(readGap){
      if(event==='dialUp' && v.col===0){
        typeExitDown.delete(context);const p=typePresses.get(context);
        if(p){clearTimeout(p.timer);p.down=false;if(!p.armed)clearTypePress(context);}
      }
      return true;
    }
    if (role==='slot') {
      const identity = s => String(s?.slotLabels?.[v.col] || '').split(',')[0].trim();
      const enqueueBypass = press => {
        if (!Number.isInteger(press.preset) || visible.get(context)!==v || last?.preset!==press.preset ||
            last?.slots[v.col]!==press.block || identity(last)!==press.identity || queue.length>=128) return;
        queue.push({op:'toggleBypass',revision,slot:v.col,preset:press.preset,block:press.block,identity:press.identity,context,token:v.token});
        pump();
      };
      if (event==='keyDown' && !blockPresses.has(context) && last.slots[v.col] && identity(last)) {
        const press={started:require('node:perf_hooks').performance.now(),held:false,
          preset:last.preset,block:last.slots[v.col],identity:identity(last)};
        blockPresses.set(context,press);
        press.timer=setTimeout(()=>{
          if(blockPresses.get(context)!==press)return;
          press.held=true;
          enqueueBypass(press);
        },blockHoldMs);
      } else if(event==='keyUp') {
        const press=blockPresses.get(context);
        if(press){
          clearTimeout(press.timer);blockPresses.delete(context);
          if(!press.held){
            if(require('node:perf_hooks').performance.now()-press.started>=blockHoldMs)enqueueBypass(press);
            else if(last.preset===press.preset && last.slots[v.col]===press.block && queue.length<128){
              invalidate('block selection');queue.push({op:'select',slot:v.col});pump();
              if(v.page)switchPage(device,0);
            }
          }
        }
      }
    }
    // A short press remains Channel (-). A one-second hold latches TYPE mode;
    // release does not exit it. The next distinct press exits without channel action.
    if(role==='param' && v.col===0 && event==='dialDown') {
      if(typeExitDown.has(context))return true;
      const press=typePresses.get(context);
      if(press?.armed && !press.down){
        typeExitDown.add(context);clearTypePress(context);paintTypeDevice(v.device);enforcePageBounds(v.device);
      } else if(!press)startTypePress(context,v);
      return true;
    }
    if(role==='param' && v.col===0 && event==='dialRotate' && Number.isInteger(payload.ticks) && payload.ticks && (typeExitDown.has(context) || typePresses.has(context) || payload.pressed===true)) {
      if(typeExitDown.has(context))return true;
      const press=typePresses.get(context) || startTypePress(context,v);
      press.twisted=true;
      if(!press.armed && monotonic()-press.started<typeHoldMs)return true;
      if(!sameTypeTarget(press)){trace('typeStep turn skipped: selection changed or unavailable; hint='+last?.hint+' discovery='+last?.typeDiagnostic);return true;}
      if(!press.armed && !armTypePress(context,v,press))return true;
      if(last.selected>=0 && Number.isInteger(last.preset) && last.identity && sameTypeTarget(press)){
        press.error=false;paintTypeDevice(v.device);
        // Bound reload backlog; queued steps expire when TYPE mode exits.
        invalidate('TYPE');
        const outstanding=queue.filter(q=>q.op==='typeStep').length;
        const count=Math.min(Math.abs(payload.ticks),4,Math.max(0,4-outstanding));
        for(let i=0;i<count;i++) queue.push({op:'typeStep',direction:Math.sign(payload.ticks),preset:last.preset,slot:last.selected,identity:last.identity,block:last.slots[last.selected],context,token:v.token,gesture:press.gesture});
        pump();
      }
      return true;
    }
    if(role==='param' && v.col===0 && event==='dialUp') {
      if(typeExitDown.delete(context))return true;
      const press=typePresses.get(context);
      if(!press || !press.down)return true;
      clearTimeout(press.timer);press.down=false;
      if(press.armed)return true;
      if(monotonic()-press.started>=typeHoldMs && armTypePress(context,v,press))return true;
      clearTypePress(context);
      if(press.twisted || !sameTypeTarget(press) || monotonic()-press.started>=typeHoldMs)return true;
    }
    // The strip is modal. Do not adjust hidden parameters, channels, scenes or sections.
    if(role==='param' && activeTypePress(v))return true;
    if (role==='param' && (event==='dialUp' || (event==='touchTap' && !payload.hold))) {
      const tap=event==='touchTap';
      const group=tap ? 'section' : v.col<2 ? 'channel' : 'scene';
      if ((group==='scene' || last.selected>=0) && queue.length<128) {
        const direction=(tap ? v.col<2 : v.col%2===0) ? -1 : 1;
        invalidate(group);queue.push({op:'navigate',group,direction,preset:last.preset,slot:last.selected,
          block:last.slots[last.selected],context});
        pump();
      }
    }
    if (event==='dialRotate' && role==='param' && Number.isInteger(payload.ticks) && payload.ticks) {
      const index=4*v.page+v.col,p=last.params[index];
      if(pendingPreset||steps.length||busy&&['navigate','select','typeStep'].includes(running?.op)||
        queue.some(q=>['navigate','select','typeStep'].includes(q.op))){
        latency.record('rejected_turn',{reason:'transition',ticks:payload.ticks});return true;
      }
      if(!p || p.enabled===false || Math.abs(payload.ticks)>127 || !targetReady(last)){
        latency.record('rejected_turn',{name:p?.name,ticks:payload.ticks,reason:!p?'missing control':p.enabled===false?'disabled':!targetReady(last)?'channel or scene unconfirmed':'tick range'});
        return true;
      }
      {
        const ticks=payload.ticks, now=Date.now(), tail=queue.at(-1), eventMs=latency.now();
        lastMotion=monotonic();
        latency.record('turn_eligible',{context,name:p.name,index,ticks,value:p.value,preset:last.preset,identity:last.identity,model:last.model,section:last.section,queue:queue.length,busy,busyOp:busy?running?.op:null});
        // While Edit validates a turn, combine contiguous motion on the same knob.
        // Send immediately when idle. Keep reversals and navigation in wire order.
        const sameTurn=tail?.op==='turn' && tail!==waitingTurn && tail.context===context && tail.index===index &&
          tail.channel===last.channel && tail.scene===last.scene && tail.revision===revision && tail.id===p.id && tail.name===p.name && tail.preset===last.preset &&
          tail.slot===last.selected && tail.model===last.model && tail.identity===last.identity &&
          tail.section===last.section && tail.token===v.token;
        if (sameTurn && p.kind==='knob' && Math.sign(tail.ticks)===Math.sign(ticks) &&
            now-tail.at<100 && Math.abs(tail.ticks+ticks)<=127) {
          tail.ticks+=ticks;tail.traceLastMs=eventMs;tail.traceCount++;
          latency.record('turn_merge',{turnId:tail.traceId,ticks,combined:tail.ticks,queue:queue.length});
        } else if (queue.length<12) {
          queue.push({op:'turn',revision,channel:last.channel,scene:last.scene,block:last.slots[last.selected],context,token:v.token,at:now,preset:last.preset,slot:last.selected,
            model:last.model,identity:last.identity,section:last.section,index,id:p.id,name:p.name,ticks,traceId:++latencyTurnId,traceFirstMs:eventMs,traceLastMs:eventMs,traceCount:1});
          latency.record('turn_enqueue',{turnId:latencyTurnId,ticks,queue:queue.length});
        }else latency.record('turn_queue_full',{context,ticks,queue:queue.length});
        pump();
      }
    }
    return true;
  }
  function setEnabled(value){
    if(enabled===value)return;
    enabled=value;screen.reset('connection');stopFeedback();feedbackView=undefined;queue.length=0;steps.length=0;pendingPreset=waitingTurn=undefined;
    for(const p of tunerPresses.values())clearTimeout(p.timer);tunerPresses.clear();
    for(const p of blockPresses.values())clearTimeout(p.timer);blockPresses.clear();
    for(const c of typePresses.keys())clearTypePress(c);typeExitDown.clear();
    if(!enabled){
      invalidate('inactive');clearTimeout(workerTimeout);
      gainBridge?.watch(false);last=undefined;signature=undefined;readGap=undefined;
      const child=worker;worker=undefined;busy=false;running=undefined;letters.reset();retryAt=attempt=0;
      if(child){retiring=child;child.kill();}
      for(const v of visible.values()){v.problem=null;v.feedback=undefined;}
    }
    else{signature=undefined;nextLayout=0;lastMotion=-Infinity;deferLogged=false;pump();}
  }
  return {handle,setEnabled,connection,close(){setEnabled(false);clearTimeout(workerTimeout);clearInterval(timer);clearTimeout(peekTimer);for(const press of tunerPresses.values())clearTimeout(press.timer);tunerPresses.clear();for(const press of blockPresses.values())clearTimeout(press.timer);blockPresses.clear();for(const context of typePresses.keys())clearTypePress(context);visible.clear();worker?.kill();}};
}
module.exports = {blockView};

module.exports.idleScanDecision=idleScanDecision;
