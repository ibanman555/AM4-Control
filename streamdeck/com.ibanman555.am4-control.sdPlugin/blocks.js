const {spawn} = require('node:child_process');
const path = require('node:path');
const readline = require('node:readline');

const {tile,symbols}=require('./tiles');
const prefix = 'com.ibanman555.am4-control.';
const profile = 'am4-tuner';
const pageCount = 32;

function blockView(host, pluginUUID, gainBridge, makeDials) {
  const visible = new Map();
  const migratedDevices = new Set();
  const queue = [];
  const steps = [];
  let pendingPreset;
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
      send('setFeedback',device,c,{caption:p?.name || (col===0 ? s?.hint || '' : ''),
        value:p?.value ?? '', indicator:{value:level ?? 0,enabled:level!=null}});
    }
  }
  function refresh(s) {
    const key = JSON.stringify(s);
    if (key === signature) return;
    signature = key;
    last = s;
    for (const [c,v] of visible) paint(c,v);
  }
  function pump() {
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
          gainBridge?.watch(visible.size>0);
          presetStep(state);

          if (state.turnTicks && state.params[state.turnIndex]) {
            dials?.turn(state,state.params[state.turnIndex],state.turnTicks);
            delete state.turnIndex;
            delete state.turnTicks;
          }
          const sectionView=visible.get(state.sectionContext);
          delete state.sectionContext;
          refresh(state);
          if (sectionView?.page) switchPage(sectionView.device,0);
        } catch { refresh({slots:[],params:[],selected:-1,hint:'Editor read error'}); }
        busy=false;
        if (queue.length) pump();
      });
      child.stdin.on('error',()=>child.kill());
      child.on('error',()=>{});
      child.on('close',()=>{
        worker=undefined; busy=false;queue.length=0;
        refresh({slots:[],params:[],selected:-1,hint:'Editor helper offline'});
      });
    }
    busy=true;
    worker.stdin.write(JSON.stringify(queue.shift() || {op:'read'})+'\n');
  }
  const timer=setInterval(pump,450);
  function handle(msg) {
    const {action,event,device,context,payload={}}=msg;
    const role=action?.slice(prefix.length);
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
    if (event==='willDisappear') { visible.delete(context); if (!visible.size) { steps.length=0; pendingPreset=undefined; gainBridge?.watch(false); } }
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
        queue.push({op:'turn',slot:last.selected,model:last.model,identity:last.identity,index,id:p.id,name:p.name,ticks:payload.ticks});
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
  return {handle,close(){clearInterval(timer);visible.clear();worker?.kill();}};
}
module.exports = {blockView};
