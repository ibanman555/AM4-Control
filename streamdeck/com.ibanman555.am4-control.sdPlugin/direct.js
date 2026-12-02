const amps = require('./amp-controls.json');
const choices = require('./amp-choices.json');
const effects = require('./effect-controls.json');
const catalog = require('./display-catalog.json');
const colors = require('./colors.json');

const normalize = text => String(text ?? '').toLowerCase().replace(/[^a-z0-9]/g,'');
const index = obj => new Map(Object.entries(obj).map(([key,value])=>[normalize(key),value]));
const models = new Map(Object.entries(amps).map(([m,params])=>[m.toLowerCase().trim(),index(params)]));
const blocks = Object.fromEntries(Object.entries(effects).map(([k,v])=>[k,{block:v.block,params:index(v.params)}]));
const labels = Object.fromEntries(Object.entries(catalog.labels).map(([b,ls])=>{
  const table=new Map();
  for (const [name,entry] of Object.entries(ls)) {
    const k=normalize(name), previous=table.get(k);
    if (!table.has(k)) table.set(k,entry);
    else if (previous?.[0]!==entry[0]) table.set(k,null);
  }
  return [b,table];
}));

function resolve(s,p) {
  const slot=s.slots[s.selected], key=normalize(p.name);
  if (!/\b1[A-D]?$/i.test(s.identity?.trim() || '')) return {};
  const block=slot==='AMP'?58:blocks[slot]?.block;
  if (block==null) return {};
  const alias=labels[block]?.get(key);
  let address, modelName=s.model;
  const model=models.get(String(modelName??'').toLowerCase().trim());
  const panelNames=s.params.map(x=>normalize(x.name));
  const modelPanel=model && panelNames.every(n=>model.has(n));
  if (slot==='AMP' && (s.ampPage!==false || modelPanel)) {
    if (model) address=model.get(key);
    else {
      // A missing TYPE caption can still be resolved where every compatible layout agrees.
      const possible=[...models.values()].filter(m=>panelNames.every(n=>m.has(n)));
      const addresses=new Set(possible.map(m=>m.get(key)));
      if (addresses.size===1) address=[...addresses][0];
    }
  } else if (slot!=='AMP') address=blocks[slot]?.params.get(key);
  if (address==null && (slot!=='AMP' || s.ampPage===false)) address=alias?.[0];
  if (key==='bypass') address=3;
  const range=alias && alias[0]===address ? catalog.ranges[alias[1]] : undefined;
  return {block,address,range,options:choices[modelName]?.[p.name]};
}

function meter(p,t) {
  if (!p) return 0;
  const value=String(p.value).trim();
  if (/^(on|bypassed|true)$/i.test(value)) return 100;
  if (/^(off|engaged|active|false)$/i.test(value)) return 0;
  const opts=t.options || (t.range?.enumValues && Object.values(t.range.enumValues));
  const pos=opts?.findIndex(v=>normalize(v)===normalize(value));
  if (pos>=0 && opts.length>1) return Math.round(100*pos/(opts.length-1));
  const match=/^([+-]?\d+(?:[.,]\d+)?)\s*(.*)$/.exec(value);
  if (!match) return null;
  let n=Number(match[1].replace(',','.')),unit=match[2].toLowerCase();
  let lo=t.range?.displayMin,hi=t.range?.displayMax;
  if (unit==='khz' && t.range?.unit==='hz') n*=1000;
  if (unit==='s' && t.range?.unit==='ms') n*=1000;
  if (Number.isFinite(p.min) && Number.isFinite(p.max)) {lo=p.min;hi=p.max;}
  if (!(hi>lo)) {
    if (unit==='%') {lo=0;hi=100;}
    else if (t.block===58 && [62,63,64,65].includes(t.address)) {lo=-12;hi=12;}
    else if (t.block===58 && !unit) {lo=0;hi=10;}
    else return null;
  }
  const log=t.range?.scaling==='log10' && lo>0;
  const fraction=log?Math.log(Math.max(lo,n)/lo)/Math.log(hi/lo):(n-lo)/(hi-lo);
  return Math.round(100*Math.max(0,Math.min(1,fraction)));
}

function directDials(bridge) {
  let togglePending;
  function turn(s,p,ticks) {
    const {block,address}=resolve(s,p);
    if (!Number.isInteger(address)) return;
    let command;
    if (block===58 && (address===11 || address===12)) command=(address===11?'TURN ':'BASS TURN ')+ticks;
    else if (p.name==='Bypass') {
      const key=[s.identity,s.model,p.id,p.value].join('|');
      if (togglePending?.key===key && Date.now()<togglePending.until) return;
      if (/^(on|bypassed|true|1)$/i.test(p.value) === (ticks>0)) return;
      command='DIRECT '+block+' '+address+' 7 1';
      togglePending={key,until:Date.now()+800};
    } else if (p.kind==='toggle' && /^(on|off)$/i.test(p.value)) command='DIRECT '+block+' '+address+' 2 '+(ticks>0?1:0);
    else if (block===58 && [0,13,14,15,26,29,30,31,62,63,64,65,81,138,140,145].includes(address) && ['range','knob','number'].includes(p.kind))
      command='AMP '+address+' TURN '+ticks;
    else command='DIRECT '+block+' '+address+' '+(ticks>0?3:5)+' '+Math.min(Math.abs(ticks),127);
    bridge.send(command);
  }
  return {turn, meter:(s,p)=>meter(p,resolve(s,p))};
}
function tile(name,selected) {
  const hex=colors[name] || '#000000';
  const color=selected ? '#'+hex.slice(1).match(/../g).map(v=>Math.round(parseInt(v,16)*0.82+46).toString(16).padStart(2,'0')).join('') : hex;
  return 'data:image/svg+xml;base64,'+Buffer.from('<svg xmlns="http://www.w3.org/2000/svg" width="144" height="144"><rect width="144" height="144" fill="'+color+'"/></svg>').toString('base64');
}
module.exports={directDials,meter,resolve,tile};
