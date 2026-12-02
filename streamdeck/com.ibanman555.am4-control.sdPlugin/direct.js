const fs = require('node:fs');
const path = require('node:path');

function directDials(bridge, repaint) {
  const directory = path.join(process.env.LOCALAPPDATA, 'AM4-Control');
  const file = path.join(directory, 'learned-controls.json');
  let learned;
  if (fs.existsSync(file)) learned = JSON.parse(fs.readFileSync(file, 'utf8'));
  else learned = {};
  let armed, status, togglePending;
  const key = (s,p) => JSON.stringify([s.identity,s.model,s.params.map(x=>x.name),p.name]);
  function target(s,p) {
    return learned[key(s,p)] || (Number.isInteger(p.address) ? {block:p.block,address:p.address} : null);
  }
  function message(k,text) {
    status={k,text,until:Date.now()+3500};
    repaint();
  }
  function label(s,p) {
    const k=key(s,p);
    if (armed?.k===k && Date.now()<armed.until) return armed.ready?'Edit, then press':'Arming';
    if (status?.k===k && Date.now()<status.until) return status.text;
    return target(s,p) ? p.value : 'Press to map';
  }
  function learn(s,p) {
    const k=key(s,p);
    if (armed?.k===k && armed.ready && Date.now()<armed.until) {
      const session=armed;
      armed=null;
      if (p.value===session.value || !session.changed || session.conflict) return message(k,'Retry one edit');
      bridge.request('LEARN END',reply=>{
        const m=/^LEARN FOUND (\d+) (\d+) ([1-7])$/.exec(reply);
        if (!m || (Number.isInteger(p.block) && Number(m[1])!==p.block)) return message(k,'Retry one edit');
        const next={...learned,[k]:{block:Number(m[1]),address:Number(m[2]),toggle:Number(m[3])===7}};
        try {
          fs.mkdirSync(directory,{recursive:true});
          fs.writeFileSync(file+'.tmp',JSON.stringify(next));
          fs.renameSync(file+'.tmp',file);
          learned=next; message(k,'Mapped');
        } catch { message(k,'Save failed'); }
      });
      return;
    }
    if (target(s,p)) return;
    const session={k,value:p.value,values:s.params.map(x=>x.value),index:s.params.indexOf(p),until:Date.now()+30000};
    armed=session;
    bridge.request('LEARN START',reply=>{
      if (armed!==session) return;
      if (reply==='LEARN READY') {session.ready=true;repaint();}
      else {armed=null;message(k,'Bridge offline');}
    });
  }
  function observe(s) {
    if (!armed) return;
    const p=s.params?.[armed.index];
    if (!p || key(s,p)!==armed.k || Date.now()>=armed.until) {armed=null;return;}
    if (armed.ready) {
      armed.changed ||= p.value!==armed.value;
      armed.conflict ||= s.params.some((x,i)=>i!==armed.index && x.value!==armed.values[i]);
    }
  }
  function turn(s,p,ticks) {
    const t=target(s,p);
    if (!t || armed) return;
    let command;
    if (t.block===58 && (t.address===11 || t.address===12) && !t.toggle) {
      command=(t.address===11?'TURN ':'BASS TURN ')+ticks;
    } else if (t.toggle || p.name==='Bypass') {
      const k=key(s,p);
      if (togglePending?.k===k && togglePending.value===p.value && Date.now()<togglePending.until) return;
      const on=/^(on|bypassed|true|1)$/i.test(p.value);
      const off=/^(off|engaged|false|0|active)$/i.test(p.value);
      if ((on && ticks>0) || (off && ticks<0)) return;
      togglePending={k,value:p.value,until:Date.now()+800};
      command='DIRECT '+t.block+' '+t.address+' 7 1';
    } else if (p.kind==='toggle' && /^(on|off)$/i.test(p.value)) {
      command='DIRECT '+t.block+' '+t.address+' 2 '+(ticks>0?1:0);
    } else {
      command='DIRECT '+t.block+' '+t.address+' '+(ticks>0?3:5)+' '+Math.min(Math.abs(ticks),127);
    }
    if (!bridge.send(command)) message(key(s,p),'Bridge offline');
  }
  return {label,learn,observe,turn,cancel(){armed=null;}};
}
module.exports={directDials};
