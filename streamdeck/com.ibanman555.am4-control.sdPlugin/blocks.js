const {spawn} = require('node:child_process');
const path = require('node:path');
const readline = require('node:readline');

const {tile,symbols}=require('./tiles');
const prefix = 'com.ibanman555.am4-control.';
const profile = 'am4-blocks';
const pageCount = 32;

function blockView(host, pluginUUID, gainBridge, makeDials) {
  const visible = new Map();
  const queue = [];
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
          gainBridge?.watch(visible.size>0 && state.selected>=0);

          if (state.turnTicks && state.params[state.turnIndex]) {
            dials?.turn(state,state.params[state.turnIndex],state.turnTicks);
            delete state.turnIndex;
            delete state.turnTicks;
          }
          refresh(state);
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
    if (!action?.startsWith(prefix) || !['open','slot','param','back'].includes(role)) return false;
    if (event==='keyUp' && role==='open') switchPage(device,0);
    if (event==='keyUp' && role==='back') send('switchToProfile',device,pluginUUID,{});
    if (role==='back' && event==='willAppear') {
      send('setImage',device,context,{image:tile('',false)});
      send('setTitle',device,context,{title:'Back'});
    }
    if (!['param','slot'].includes(role)) return true;
    if (event==='willDisappear') { visible.delete(context); if (!visible.size) gainBridge?.watch(false); }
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
