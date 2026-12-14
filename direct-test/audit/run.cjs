// Control identity is panel-scoped. The same address on different pages
// is not a collision. No live MIDI, no changes to the production files.
'use strict';
const fs=require('fs'),path=require('path'),assert=require('assert/strict');
const P=path.resolve('build/com.ibanman555.am4-control-direct-test.sdPlugin');
const base=require(P+'/direct'),current=require(P+'/controls'),{motion,parse}=require(P+'/motion');
const data=require('./panels.json'),out='build/audit';
const failed=new Set(['NoAmp Bass Pre|Config|Bypass','NoAmp Bass Pre|Config|Drive','SV Bass 1|Amp|Bright',
 ...['Legend 100','JMPre-1 Clean1','SV Bass 1','Shiver Clean'].map(x=>x+'|Amp|Bypass')]);
const stats={raw:data.raw,hidden:data.hidden,malformed:data.invalid,panels:data.panels.length,
  controls:0,physicalVerified:0,failed541:0,unverified:0,unmapped:0,unavailable:0,blocked:0,collisionGroups:0,
  conflictingHistoricalAddresses:0,historyChanged:0,repeatedObservations:0,rangeMetadata:0,changesVs53:0};
const counts={},rows=[],lookup=[],commands=[],csv=(v)=>'"'+String(v??'').replaceAll('"','""')+'"';
for(const [b,m,section,ps] of data.panels){
 const params=ps.map(([name,kind,cabSide,prior,unit,seen],id)=>({name,kind,cabSide,prior,id:String(id),seen,
    enabled:true,value:kind==='toggle'?'Off':'5.00 '+unit}));
 const identity=b+' 1A';
 const s={model:m,section,params,selected:0,identity,channel:'A',scene:'S1',preset:89,
   slotLabels:[identity+', Active','','',''],slots:[b,'','',''],ampSection:b==='AMP'?section:null,
   ampPage:b==='AMP'&&(section==='Amp'||params.some(p=>['Gain','Treble'].includes(p.name)))};
 const list=[],dest=new Map();
 const family=counts[b]??={models:new Set(),controls:0,failed541:0,unmapped:0,unavailable:0,unverified:0};
 family.models.add(m);
 for(const p of params){
   family.controls++;stats.controls++;stats.repeatedObservations+=p.seen-1;
   const old=base.resolve(s,p),t=current.resolve(s,p),label=v=>Number.isInteger(v.address)?v.block+'/'+v.address:'';
   const target=label(t),baseline=label(old);
   if(target!==baseline){stats.changesVs53++;assert.ok(b==='DRV'&&m==='NoAmp Bass Pre'&&p.name==='Drive');}
   if(p.prior.filter(Boolean).length>1)stats.conflictingHistoricalAddresses++;
   if(p.prior.some(x=>x&&x!==baseline))stats.historyChanged++;
   const failure=failed.has([m,section,p.name].join('|'));
   const unavailable=section==='Cab'&&p.kind==='choice'&&/^\d+$/.test(p.name)||b==='DRV'&&p.kind==='toggle'&&p.name==='Tone';
   const status=unavailable?'unavailable':failure?'failed541':target?'unverified':'unmapped';
   stats[status]++;family[status]++;if(!target&&baseline)stats.blocked++;
   if(target){if(!dest.has(target))dest.set(target,[]);dest.get(target).push(p.name);}
   let wire=[];
   for(const dir of [1,-1]){
     const item={...p,value:p.kind==='toggle'?(dir>0?'Off':'On'):p.value};
     let command,cmd;
     const dial=current.directDials({send:x=>{command=x;return true;}});
     assert.equal(dial.turn(s,{...item,enabled:false},dir),'disabled');
     assert.equal(dial.turn({...s,channel:'B'},item,dir),'unconfirmed');
     assert.equal(command,undefined);
     const r=dial.turn(s,item,dir);
     if(!target){assert.equal(r,'unmapped');assert.equal(command,undefined);continue;}
     assert.equal(r,'sent');
     const cache=motion(()=>10);cache.observe(s);cmd=cache.prepare(command,1,item);
     const v=parse(cmd);assert.equal(v.block,t.block);assert.equal(v.address,t.address);
     assert.ok(v.action===7?p.name==='Bypass'&&v.address===3:v.action===2?v.count===(dir>0?1:0):v.action===(dir>0?3:5));
     wire.push(cmd);commands.push([t.block,t.address,v.action,cmd].join('\t'));
   }
   const {displayMin:min,displayMax:max,unit}=t.range||{};
   if(min!=null&&max!=null){
     stats.rangeMetadata++;
     for(const value of [min,(min+max)/2,max]){
       const n=base.meter({...p,value:String(value)},t);
       assert.ok(Number.isFinite(n)&&n>=-100&&n<=100,JSON.stringify([b,m,p.name,n,min,max]));
     }
   }
   list.push({b,m,section,p,target,baseline,status,min,max,unit,wire,options:t.options});
 }
 for(const values of dest.values())if(values.length>1)stats.collisionGroups++;
 for(const {p,target,baseline,status,min,max,unit,wire,options} of list){
   const shared=(dest.get(target)||[]).filter(x=>x!==p.name).join(' | ');
   const key=[b,m,section,p.name,p.kind,p.cabSide].join('|');
   rows.push([b,m,section,p.name,p.kind,p.cabSide,p.prior.join(' | '),baseline,target,status,shared,min,max,unit,JSON.stringify(options),...wire,p.seen].map(csv).join(','));
   if(target&&status!=='unavailable'&&!shared&&(section==='Cab'||p.prior.filter(Boolean).every(x=>x===target)))
     lookup.push({key,target,plus:wire[0],minus:wire[1],min,max,unit,options,layout:params.filter(x=>!(section==='Cab'&&x.kind==='choice'&&/^\d+$/.test(x.name))).map(x=>x.name+'#'+x.cabSide)});
 }
}
for(const f of Object.values(counts))f.models=f.models.size;
assert.equal(new Set(lookup.map(x=>x.key.toLowerCase())).size,lookup.length,'ambiguous case');
fs.mkdirSync(out,{recursive:true});
fs.writeFileSync(out+'/catalog.csv','Block,Model,Section,Name,Kind,Side,Historical,Resolver53,Resolver542,Evidence,AlsoAtAddress,Min,Max,Unit,Choices,Positive,Negative,Observations\n'+rows.join('\n')+'\n');
fs.writeFileSync('build/allow.json',JSON.stringify(lookup));
fs.writeFileSync('build/commands.tsv',commands.join('\n')+'\n');
stats.mapperEntries=lookup.length;stats.commandTests=commands.length;
fs.writeFileSync(out+'/coverage.json',JSON.stringify({stats,counts},null,2)+'\n');
console.log('Offline panel audit',stats);
