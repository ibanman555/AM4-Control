import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import vm from 'node:vm';
import {EventEmitter} from 'node:events';
import {PassThrough} from 'node:stream';
import readline from 'node:readline';
import path from 'node:path';
import tiles from '../streamdeck/com.ibanman555.am4-control.sdPlugin/tiles.js';
test('launch, live slots and second-bank dial bind to AM4-Edit state',()=>{
  const child=new EventEmitter(), out=[], requests=[];
  child.stdout=new PassThrough();child.stdin=new EventEmitter();
  child.stdin.write=line=>requests.push(JSON.parse(line));
  const sandbox={module:{exports:{}},__dirname:'.', process:{env:{SystemRoot:'Windows'}},setInterval(){},clearInterval(){},
    require:id=>({'node:child_process':{spawn:()=>child},'node:path':path,'node:readline':readline,'./tiles':tiles}[id])};
  vm.runInNewContext(readFileSync(new URL('../streamdeck/com.ibanman555.am4-control.sdPlugin/blocks.js',import.meta.url),'utf8'),sandbox);
  const turns=[];
  const view=sandbox.module.exports.blockView({send:s=>out.push(JSON.parse(s))},'plugin',{watch(){},send(cmd){requests.push(cmd);return true;}},()=>({observe(){},label(s,p){return p.value;},turn(s,p,ticks){turns.push(ticks);}}));
  function event(role,event,col=0,page=0,ticks=0){view.handle({action:'com.ibanman555.am4-control.'+role,
    event,context:role+col,device:'deck',payload:{coordinates:{column:col},settings:{page},ticks}});}
  event('open','keyUp');assert.equal(out.at(-1).payload.profile,'am4-tuner');
  out.length=0;
  event('back','willAppear');event('back','willAppear');
  assert.equal(out.filter(e=>e.event==='switchToProfile' && e.payload.profile==='am4-tuner').length,1);
  view.handle({action:'com.ibanman555.am4-control.back',event:'willAppear',device:'other',context:'b',payload:{settings:{navigationLayout:2}}});
  assert.equal(out.filter(e=>e.device==='other' && e.event==='switchToProfile').length,0);
  event('slot','willAppear',2);
  const state={slots:['AMP','CHO','DLY','REV'],selected:0,hint:'',params:['Gain','Bass','Treble','Presence','Depth','Master','Bright','Level'].map((name,i)=>({name,id:String(i),value:'5.00'}))};
  child.stdout.write(JSON.stringify(state)+'\n');assert.equal(out.at(-1).payload.title,'');
  assert.equal(out.findLast(e=>e.event==='setImage').payload.image,tiles.tile('DLY',false));
  event('param','willAppear',0,1);assert.equal(out.at(-1).payload.caption,'Depth');
  child.stdout.write(JSON.stringify(state)+'\n');event('param','dialRotate',0,1,-1);
  assert.deepEqual(requests.at(-1),{op:'turn',slot:0,index:4,id:'4',name:'Depth',ticks:-1});
  child.stdout.write(JSON.stringify({...state,turnIndex:0,turnTicks:-2})+'\n');assert.deepEqual(turns,[-2]);
  event('slot','keyUp',2);assert.deepEqual(requests.at(-1),{op:'select',slot:2});
  for (const [gesture,col,group,direction] of [
    ['touchTap',0,'section',-1],['touchTap',1,'section',-1],['touchTap',2,'section',1],['touchTap',3,'section',1],
    ['dialUp',0,'channel',-1],['dialUp',1,'channel',1],['dialUp',2,'scene',-1],['dialUp',3,'scene',1]
  ]) {
    event('param','willAppear',col);
    child.stdout.write(JSON.stringify({...state,preset:89})+'\n');
    event('param',gesture,col);
    assert.deepEqual(requests.at(-1),{op:'navigate',group,direction,preset:89,slot:0,block:'AMP',context:'param'+col});
  }
  child.stdout.write(JSON.stringify(state)+'\n');
  for(let i=0;i<2;i++){
    event('tuner','keyDown',3);event('tuner','keyUp',3);
    child.stdout.write(JSON.stringify(state)+'\n');
  }
  assert.equal(requests.filter(r=>r.op==='tuner').length,2);
  const empty={slots:['','','',''],selected:-1,params:[],preset:91};
  const read=s=>child.stdout.write(JSON.stringify(s)+'\n');
  read(empty);
  assert.equal(out.findLast(e=>e.event==='setImage').payload.image,tiles.tile('',false));
  event('preset-up','keyUp');read(empty);
  assert.ok(requests.includes('PRESET 92'));
  event('preset-up','keyUp');read(empty);read({...empty,preset:92});
  assert.ok(requests.includes('PRESET 93'));
  event('preset-down','keyUp');read({...empty,preset:98});
  assert.ok(requests.includes('PRESET 97'));
  event('preset-up','keyUp');read({...empty,preset:103});
  event('preset-down','keyUp');read({...empty,preset:0});
  assert.ok(!requests.includes('PRESET 104') && !requests.includes('PRESET -1'));
});

test('Windows PowerShell loads the editor helper and reports an absent editor', {skip:process.platform!=='win32'}, async()=>{
  const {execFileSync}=await import('node:child_process');
  const {fileURLToPath}=await import('node:url');
  const helper=fileURLToPath(new URL('../streamdeck/com.ibanman555.am4-control.sdPlugin/editor.ps1',import.meta.url));
  const output=execFileSync('powershell.exe',['-NoProfile','-NonInteractive','-ExecutionPolicy','Bypass','-File',helper],{input:'{"op":"read"}\n',encoding:'utf8',timeout:20000});
  const state=JSON.parse(output.trim());
  assert.equal(state.selected,-1);
  assert.equal(state.hint,'Open AM4-Edit');
});

test('Shiver Clean editor captions retain values and units', {skip:process.platform!=='win32'}, async()=>{
  const {execFileSync}=await import('node:child_process');
  const {fileURLToPath}=await import('node:url');
  const helper=fileURLToPath(new URL('../streamdeck/com.ibanman555.am4-control.sdPlugin/editor.ps1',import.meta.url));
  const script=`
    . $env:AM4_TEST_HELPER
    $rows = foreach ($caption in 'Gain: 4.96, Modifier Disabled','Presence: 5.00','Bright: On, Modifier Disabled','Level: 0.0 dB') {
      Read-ControlCaption $caption
    }
    ConvertTo-Json -InputObject $rows -Compress
  `;
  const output=execFileSync('powershell.exe',['-NoProfile','-NonInteractive','-ExecutionPolicy','Bypass','-Command',script],
    {input:'',encoding:'utf8',timeout:20000,env:{...process.env,AM4_TEST_HELPER:helper}});
  assert.deepEqual(JSON.parse(output),[
    {name:'Gain',value:'4.96'},{name:'Presence',value:'5.00'},
    {name:'Bright',value:'On'},{name:'Level',value:'0.0 dB'}
  ]);
});

test('amp knob addresses follow the selected model',()=>{
  const map=JSON.parse(readFileSync(new URL('../streamdeck/com.ibanman555.am4-control.sdPlugin/amp-controls.json',import.meta.url)));
  assert.equal(Object.keys(map).length,251);
  assert.equal(map['Shiver Clean'].Gain,11);
  assert.equal(map['Shiver Clean'].Bass,12);
  assert.equal(map['Shiver Clean'].Level,0);
  assert.equal(map['JMPre-1 Clean1'].Presence,65);
  assert.equal(map['JMPre-1 Clean1']['P.A. Presence'],30);
  assert.equal(map['JS410 Crunch'].Master,145);
  assert.equal(map['JS410 Crunch']['Ch Master'],15);
});

test('Wah editor labels resolve to the styled WAH key', {skip:process.platform!=='win32'}, async()=>{
  const {execFileSync}=await import('node:child_process');
  const {fileURLToPath}=await import('node:url');
  const helper=fileURLToPath(new URL('../streamdeck/com.ibanman555.am4-control.sdPlugin/editor.ps1',import.meta.url));
  const script=". $env:AM4_TEST_HELPER; 'Wahwah 1A, Bypassed','Wah 1B, Active','Wah-Wah 1D, Active' | ForEach-Object { Read-BlockName $_ }";
  const output=execFileSync('powershell.exe',['-NoProfile','-NonInteractive','-ExecutionPolicy','Bypass','-Command',script],
    {input:'',encoding:'utf8',timeout:20000,env:{...process.env,AM4_TEST_HELPER:helper}});
  assert.deepEqual(output.trim().split(/\r?\n/),['WAH','WAH','WAH']);
});

test('editor click reaches an inline tuner overlay on the second press', {skip:process.platform!=='win32'}, async()=>{
  const {execFileSync}=await import('node:child_process');
  const {fileURLToPath}=await import('node:url');
  const helper=fileURLToPath(new URL('../streamdeck/com.ibanman555.am4-control.sdPlugin/TunerMouse.cs',import.meta.url));
  const script=`
    $ErrorActionPreference='Stop'
    Add-Type -AssemblyName System.Windows.Forms
    Add-Type -Path $env:AM4_MOUSE
    $form=New-Object Windows.Forms.Form
    $button=New-Object Windows.Forms.Button
    $overlay=New-Object Windows.Forms.Panel
    $form.Controls.Add($button)
    $form.Controls.Add($overlay)
    $overlay.Dock='Fill'
    $overlay.Hide()
    $button.Add_Click({$overlay.Show();$overlay.BringToFront()})
    $overlay.Add_MouseDown({$overlay.Hide()})
    $form.Show()
    [Windows.Forms.Application]::DoEvents()
    $p=New-Object AM4TunerMouse+Point
    $p.X=15
    $p.Y=12
    foreach($expected in $true,$false) {
      [AM4TunerMouse]::Click($form.Handle,$p,$PID)
      [Windows.Forms.Application]::DoEvents()
      if ($overlay.Visible -ne $expected) {throw "Unexpected tuner overlay state"}
    }
    $form.Dispose()
  `;
  execFileSync('powershell.exe',['-STA','-NoProfile','-NonInteractive','-Command',script],
    {env:{...process.env,AM4_MOUSE:helper},timeout:20000});
});
