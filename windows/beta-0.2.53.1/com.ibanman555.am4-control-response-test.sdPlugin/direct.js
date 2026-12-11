const amps = require('./amp-controls.json');
const choices = require('./amp-choices.json');
const effects = require('./effect-controls.json');
const catalog = require('./display-catalog.json');
const discovery = require('./discovery-mappings.json');
const {tile} = require('./tiles');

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

// The editor groups Cab and GEQ under the Amp tile; their visible labels alone
// are insufficient to choose the wire address. Keep this context local to the
// selected panel and fail closed for unverified Cab 2/master controls.
// Amp GEQ band addresses are positional (62..69), not frequency-specific.
// Match the whole visible layout: e.g. Mid is a different band in 3/5-band
// passive EQ, and Bass/Mid/Treble/Presence must not hit the amp tone stack.
const geqLayouts = [
  ['low','mid','high'],                         // 3 Band Console / Passive
  ['bass','mid','treble','presence'],            // 4 Band JMPre-1
  ['low','lowmid','highmid','high'],              // 4 Band Passive
  ['80','240','750','2200','6600'],               // 5 Band (Mark)
  ['200','400','800','1600','3200'],              // 5 Band Const Q
  ['low','lowmid','mid','highmid','high'],        // 5 Band Passive
  ['100','200','400','800','1600','3200','6400'],  // 7 Band Const / Var Q
  ['62','125','250','500','1000','2000','4000','8000'] // 8 Band Const / Var Q
];
const geqKey = name => normalize(name).replace(/hz$/,'').replace(/^(\d+)k$/,(_,n)=>String(Number(n)*1000));
function geqLayout(s,panelKeys) {
  const explicit=normalize(s.ampSection)==='geq';
  const hasSwitch=panelKeys.includes('offon') || panelKeys.includes('eqonoff');
  if (!explicit && !hasSwitch) return undefined;
  const controls=new Set(panelKeys.filter(k=>!['offon','eqonoff','level','bypass','type','geqtype','zeroall'].includes(k)).map(geqKey));
  return geqLayouts.find(layout=>layout.length===controls.size && layout.every(k=>controls.has(k)));
}
const cab1 = {
  pan:[16,'amp.pan'], lowcut:[53,'amp.cab_1_low_cut'], highcut:[55,'amp.cab1_high_cut'],
  micdistance:[18,'amp.align_distance_1'], proximity:[20,'amp.proximity_1'],
  m:[22,'amp.cab_mute_1'], blend:[75,'amp.cab_1_blend'],
  position:[69,'amp.dynacab'], distance:[71,'amp.cab_dynacab_z_1']
};
// Model-scoped aliases from the December 7 discovery reports, tied to the
// existing address/range catalog. These are candidates pending hardware replay.
const discoveryAliases = Object.fromEntries(Object.entries(discovery.aliases).map(([b,ms])=>
  [b,new Map(Object.entries(ms).map(([m,ps])=>[m.toLowerCase().trim(),index(ps)]))]));
const effectGeq = new Map(Object.entries(discovery.geq).map(([m,bs])=>[m.toLowerCase().trim(),bs.map(normalize)]));
const cab2 = {
  pan:[17,'amp.pan_2'], lowcut:[54,'amp.cab2_low_cut'], highcut:[56,'amp.cab2_high_cut'],
  micdistance:[19,'amp.align_distance_2'], proximity:[21,'amp.cab_proximity_2'], m:[23,'amp.cab_mute_2'], blend:[76,'amp.cab_2_blend'],
  position:[70,'amp.dynacab_2'], distance:[72,'amp.cab_dynacab_z_2']
};
const cabMaster = {lowcut:[31,'amp.master_low_cut'],highcut:[32,'amp.cab_master_high_cut']};
function resolve(s,p) {
  const slot=s.slots[s.selected], key=normalize(p.name);
  if (!/\b1[A-D]?$/i.test(s.identity?.trim() || '')) return {};
  const block=slot==='AMP'?58:blocks[slot]?.block;
  if (block==null) return {};
  const panelKeys=s.params.map(x=>normalize(x.name));
  // Pitch addresses were isolated in actual Edit->HW writes. Use only exact
  // labels; the unnumbered single-voice controls and other model-specific
  // controls have not been verified. Never guess their address.
  if (slot==='PIT') {
    const type=normalize(s.model);
    if (/^shift[1-4]$/.test(key) && type.startsWith('intelligent')) return {};
    if (/^harmony[1-4]$/.test(key) && !type.startsWith('intelligent')) return {};
    const address=blocks.PIT.params.get(key);
    if (!Number.isInteger(address)) return {block:110};
    const alias=labels[110]?.get(key);
    return {block:110,address,range:alias && catalog.ranges[alias[1]],relative:true};
  }
  const modelKey=String(s.model??'').toLowerCase().trim();
  if (slot==='GEQ' && !['balance','mix','level','bypass','masterq','type','bypassmode'].includes(key)) {
    const bands=effectGeq.get(modelKey);
    const visible=panelKeys.filter(k=>!['balance','mix','level','bypass','masterq','type','bypassmode'].includes(k));
    // Never use the old frequency-global map on an unknown or partial layout.
    if (!bands || bands.length!==visible.length || bands.some(k=>!visible.includes(k))) return {};
    const i=bands.indexOf(key);
    return i<0 ? {} : {block:50,address:10+i,range:catalog.ranges['geq.band_'+(i+1)],relative:true};
  }
  // The Echo types with separate Verb Time and echo Time must not write the
  // reverb decay address from the echo-delay knob. Its address remains pending.
  if (slot==='REV' && key==='time' && panelKeys.includes('verbtime')) return {};
  // A Tone switch is distinct from the Tone knob; do not dispatch address 12.
  if (slot==='DRV' && key==='tone' && p.kind==='toggle') return {};
  const discovered=discoveryAliases[slot]?.get(modelKey)?.get(key);
  if (discovered) return {block,address:discovered[0],range:catalog.ranges[discovered[1]],relative:true};
  const layout=slot==='AMP' ? geqLayout(s,panelKeys) : undefined;
  const bandIndex=layout?.indexOf(geqKey(p.name)) ?? -1;
  if (bandIndex>=0) return {block:58,address:62+bandIndex,
    range:catalog.ranges['amp.geq_band_'+(bandIndex+1)],relative:true};
  if (layout && (key==='offon' || key==='eqonoff'))
    return {block:58,address:133,range:catalog.ranges['amp.eq_onoff']};
  // An incomplete GEQ discovery must not fall through to amp tone controls.
  if (slot==='AMP' && normalize(s.ampSection)==='geq' && !layout &&
      !['level','bypass','offon','eqonoff','type','geqtype'].includes(key)) return {};
  if (slot==='DLY' && key==='time' && normalize(s.model)==='digitalmono')
    return {block:70,address:12,range:catalog.ranges['delay.time'],relative:true};
  const isCab=slot==='AMP' && (s.ampSection==='Cab' || panelKeys.includes('micdistance') && panelKeys.includes('pan') && panelKeys.includes('highcut'));
  if (isCab) {
    // Explicit Cab side labels (e.g. Cab 1 Blend) and repeated short captions
    // address the CAB block. Confirmed by Dec 8 isolated editor writes.
    const explicit=/^cab([12])(blend|position|distance)$/.exec(key);
    const side=explicit ? Number(explicit[1]) : p.cabSide;
    const shortKey=explicit ? explicit[2] : key;
    if (explicit && p.cabSide && p.cabSide!==side) return {};
    if (Object.hasOwn(cab1,shortKey)) {
      // The Dyna-Cab Distance is in cm; never reuse it for an IR alignment
      // control with a different unit. Require Position on the same panel.
      if (['position','distance'].includes(shortKey) &&
          (!panelKeys.some(k=>/^(?:cab[12])?position$/.test(k)) ||
           (shortKey==='distance' && !/\bcm\s*$/i.test(String(p.value))))) return {};
      const entry=(side===1 ? cab1 : side===2 ? cab2 : cabMaster)[shortKey];
      if (!entry) return {};
      const [address,rangeKey]=entry;
      return {block:62,address,range:catalog.ranges[rangeKey],relative:true};
    }
    // Cabinet/IR and microphone selections are deliberately not controllable.
    if (p.kind==='choice' && (/^\d+$/.test(key) || /^(?:cab[12]?|mic[12]?|(?:dynacab)?[12]?(?:cab|mic)|cab[12](?:cab|mic)|ir[12]?)$/.test(key) || /^(?:condenser|ribbon|dynamic[12])$/.test(normalize(p.value)))) return {};
  }
  // Extras is displayed inside Amp 1, but its Room controls address Cab 1.
  // Cab Master Level is Cab 1 parameter 0 in the isolated Brit Silver capture.
  if (slot==='AMP' && key==='cabmasterlevel')
    return {block:62,address:0,range:catalog.ranges['amp.level']};
  if (slot==='AMP' && (key==='roomlevel' || key==='roomsize')) {
    const cab = labels[62]?.get(key);
    if (cab) return {block:62,address:cab[0],range:catalog.ranges[cab[1]]};
  }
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

// GEQ bands are bipolar gain controls, even when UI Automation reports
// an unsigned slider range. The visible value is in dB, so use the
// parameter catalog's dB limits rather than the raw slider limits.
function isGeqBand(t) {
  return Number.isInteger(t.address) && (
    t.block===58 && t.address>=62 && t.address<=69 ||
    t.block===118 && t.address>=29 && t.address<=38 ||
    t.block===50 && t.address>=10 && t.address<=19);
}
function meter(p,t) {
  if (!p) return 0;
  const value=String(p.value).trim().replace(/^−/,'-');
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
  if (isGeqBand(t)) {
    // Signed percentage: zero is neutral; either extreme fills its half.
    const band = t.block===58 ? 'amp.geq_band_'+(t.address-61)
      : t.block===118 ? 'drive.geq_band_'+(t.address-28)
      : 'geq.band_'+(t.address-9);
    const limits=catalog.ranges[band];
    lo=limits?.displayMin; hi=limits?.displayMax;
    if (!(lo<0 && hi>0)) return null;
    const fraction=n<0 ? n/Math.abs(lo) : n/hi;
    return Math.round(100*Math.max(-1,Math.min(1,fraction))) || 0;
  }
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

function meterFeedback(p,t) {
  const level=p && p.enabled!==false ? meter(p,t) : null;
  const bipolar=!!p && isGeqBand(t) && level!=null;
  return {
    indicator:{value:!bipolar ? level ?? 0 : 0,enabled:!bipolar && level!=null},
    // The left bar has reversed foreground/background colors, so lowering
    // its value reveals the fill from the center toward the left edge.
    geqNegative:{value:bipolar ? 100+Math.min(0,level) : 100,enabled:bipolar},
    geqPositive:{value:bipolar ? Math.max(0,level) : 0,enabled:bipolar}
  };
}

// A block-button hold uses the same direct toggle operation as the Bypass dial.
// Resolve by the target slot, never by the currently selected parameter panel.
function blockBypassCommand(s, cmd) {
  if (!Number.isInteger(cmd?.slot) || cmd.slot<0 || cmd.slot>3 ||
      !Number.isInteger(cmd.preset) || s?.preset!==cmd.preset ||
      s.slots?.[cmd.slot]!==cmd.block) return null;
  const identity=String(s.slotLabels?.[cmd.slot] || '').split(',')[0].trim();
  if (identity!==cmd.identity || !/\b1[A-D]?$/i.test(identity)) return null;
  const block=cmd.block==='AMP'?58:blocks[cmd.block]?.block;
  if (!Number.isInteger(block)) return null;
  // All mapped effect block instances here are instance 1.
  return 'DIRECT '+block+' 3 7 1';
}

function directDials(bridge) {
  let togglePending;
  function turn(s,p,ticks) {
    if (!p || p.enabled===false) return 'disabled';
    const {block,address,relative}=resolve(s,p);
    if (!Number.isInteger(address)) return 'unmapped';
    let command;
    if (block===58 && (address===11 || address===12)) command=(address===11?'TURN ':'BASS TURN ')+ticks;
    else if (p.name==='Bypass') {
      const key=[s.identity,s.model,p.id,p.value].join('|');
      if (togglePending?.key===key && Date.now()<togglePending.until) return;
      if (/^(on|bypassed|true|1)$/i.test(p.value) === (ticks>0)) return;
      command='DIRECT '+block+' '+address+' 7 1';
      togglePending={key,until:Date.now()+800};
    } else if (p.kind==='toggle' && /^(on|off)$/i.test(p.value)) command='DIRECT '+block+' '+address+' 2 '+(ticks>0?1:0);
    else if (!relative && block===58 && [0,13,14,15,26,29,30,31,62,63,64,65,81,138,140,145].includes(address) && ['range','knob','number'].includes(p.kind))
      command='AMP '+address+' TURN '+ticks;
    else command='DIRECT '+block+' '+address+' '+(ticks>0?3:5)+' '+Math.min(Math.abs(ticks),127);
    return bridge.send(command) ? 'sent' : 'offline';
  }
  return {turn, meter:(s,p)=>meter(p,resolve(s,p)),
    feedback:(s,p)=>meterFeedback(p,p ? resolve(s,p) : {})};
}
module.exports={directDials,meter,resolve,tile,meterFeedback,blockBypassCommand};
