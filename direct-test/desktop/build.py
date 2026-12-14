"""Compile and validate the private desktop app. No downloads are published."""
import sys,shutil,subprocess,json,zipfile,struct,re
from xml.etree import ElementTree
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
from verify import run,restore,normalize_manifest,content,files,bundle,raw,digest,stage,dist,win
assert __debug__
archive='AM4-Parameter-Mapper-0.2.10-Windows-x64.zip'
appname='AM4-Parameter-Mapper'
catalog='92dd2d816e7eeeaaa319e1aea6325aef15ec95b20378b872f8def86693c74a1a'
amp='11547e80301c1601a0a61a6e74e3df211275d2c5107695bbdb910f62aa747e5e'
out=Path('build/desktop')
extract=Path('build/Mapper package check')

def desktop_versions(assets):
    # Cross-publish infers two file versions from managed metadata differently
    # from the Windows SDK. Use the runtime pack's own file list. Never edit DLLs.
    name='Microsoft.WindowsDesktop.App.Runtime.win-x64/8.0.34'
    rel=name.lower()+'/data/RuntimeList.xml'
    source=next(Path(f)/rel for f in assets['packageFolders'] if (Path(f)/rel).is_file())
    entries={Path(f.get('Path')).name:f for f in ElementTree.parse(source).iter('File') if f.get('Type')=='Managed'}
    path=out/(appname+'.deps.json')
    data=json.loads(raw(path))
    target=data['targets'][data['runtimeTarget']['name']]['runtimepack.'+name]['runtime']
    exceptions={'Accessibility.dll':'4.0.0.0','System.Diagnostics.EventLog.Messages.dll':'8.0.3426.52217'}
    for dll,meta in target.items():
        entry=entries[dll]
        assert meta['assemblyVersion']==entry.get('AssemblyVersion')
        expected=entry.get('FileVersion')
        assert expected and meta['fileVersion'] in (expected,exceptions.get(dll)),dll
        meta['fileVersion']=expected
    path.write_bytes(json.dumps(data,separators=(',',':'),sort_keys=True).encode('utf8'))

def audit(app):
    tree=files(app)
    assert all(p.lower().endswith(('.dll','.exe','.json','.txt')) for p in tree)
    assert [p for p in tree if p.lower().endswith('.exe')]==[appname+'.exe']
    assert not any('powershell' in p.lower() or 'system.management.automation' in p.lower() for p in tree)
    assert {'System.Windows.Forms.dll','UIAutomationClient.dll','UIAutomationTypes.dll','WindowsBase.dll',
            'hostfxr.dll','coreclr.dll','Microsoft.Windows.SDK.NET.dll','hostpolicy.dll','System.Private.CoreLib.dll'}<=tree.keys()
    data=raw(tree[appname+'.exe'])
    pos=struct.unpack_from('<I',data,0x3c)[0]
    assert data.startswith(b'MZ') and data[pos:pos+6]==b'PE\0\0d\x86'
    assert struct.unpack_from('<H',data,pos+24+68)[0]==2 # Windows GUI subsystem
    assert digest(raw(app/'allow.json'))==catalog and digest(raw(app/'amp-controls.json'))==amp
    runtime=json.loads(raw(app/(appname+'.runtimeconfig.json')))['runtimeOptions']
    assert not runtime['configProperties'].get('System.Runtime.Serialization.EnableUnsafeBinaryFormatterSerialization')
    assert {r['name']:r['version'] for r in runtime['includedFrameworks']}=={
        'Microsoft.NETCore.App':'8.0.34','Microsoft.WindowsDesktop.App':'8.0.34'}
    own=raw(tree[appname+'.dll'])
    for pattern in ['powershell','executionpolicy','system.management.automation','.ps1','cmd.exe','wscript.exe','cscript.exe']:
        assert all(pattern.encode(enc) not in own.lower() for enc in ['utf-8','utf-16-le'])
    print('PASS x64 WinExe, self-contained Desktop, GUI and UIA assemblies, both catalog hashes, no script host or scripts')
    for p in (appname+'.exe',appname+'.dll'):
        print('DESKTOP',digest(raw(tree[p])),p)

def check(exe,flag,expect=0):
    result=subprocess.run([str(exe.resolve()),flag],capture_output=True,timeout=55,cwd=exe.parent.parent)
    if result.returncode!=expect:
        print((result.stdout+result.stderr).decode('utf8',errors='replace'))
        raise RuntimeError(f'{flag} exited {result.returncode}, expected {expect}')

def main():
    assert subprocess.check_output(['dotnet','--version']).strip()==b'8.0.428'
    if '--reuse-catalog' not in sys.argv:
        run(sys.executable,'package.py','--local')
        run('node','audit/run.cjs')
    assert digest(raw('build/allow.json'))==catalog and len(json.loads(raw('build/allow.json')))==13572
    assert digest(raw(stage/'amp-controls.json'))==amp
    Path('build/Catalog.cs').write_text('internal static class Catalog { public const string Hash="'+catalog.upper()+'"; }\n',encoding='ascii',newline='\n')
    for d in [out,extract]:
        if d.is_dir():shutil.rmtree(d)
    dist.mkdir(exist_ok=True)
    proj='desktop/Desktop.csproj'
    restore(proj)
    run('dotnet','publish',proj,'-c','Release','--no-restore','-o',str(out),'-warnaserror')
    (out/'createdump.exe').unlink(missing_ok=True)
    for f in out.glob('*.json'):normalize_manifest(f)
    assets=json.loads(raw('desktop/obj/project.assets.json'))
    desktop_versions(assets)
    for name,src,dst in [('netcore','LICENSE.TXT','LICENSE.txt'),('netcore','THIRD-PARTY-NOTICES.TXT','THIRD-PARTY-NOTICES.txt'),
                         ('windowsdesktop','LICENSE','LICENSE-WindowsDesktop.txt')]:
        rel=f'microsoft.{name}.app.runtime.win-x64/8.0.34/{src}'
        source=next(Path(root)/rel for root in assets['packageFolders'] if (Path(root)/rel).exists())
        (out/dst).write_bytes(raw(source).replace(b'\r\n',b'\n'))
    for f in [Path('build/allow.json'),stage/'amp-controls.json']:shutil.copyfile(f,out/f.name)
    for f in [Path('mapper/Session.cs'),Path('mapper/Evidence.cs'),*Path('desktop').glob('*.cs')]:
        assert not re.search(r'\.ps1|powershell|executionpolicy|cmd\.exe|system\.management\.automation|sendinput|setcursorpos|setforegroundwindow',f.read_text(encoding='utf8'),re.I),f
    items={'Mapper/'+k:v for k,v in files(out).items()}
    items.update({'START-HERE.txt':Path('desktop/START-HERE.txt'),'MAPPER.md':Path('desktop/README.md')})
    bundle(archive,items)
    with zipfile.ZipFile(dist/archive) as z:
        assert set(z.namelist())==set(items)|{'SHA256SUMS.txt'}
        assert all('..' not in Path(n).parts and ':' not in n and not n.startswith(('/','\\')) for n in z.namelist())
        z.extractall(extract)
    for s in (extract/'SHA256SUMS.txt').read_text().splitlines():
        h,p=s.split('  ');assert digest(raw(extract/p))==h
    audit(extract/'Mapper')
    if win:
        app=extract/'Mapper'/(appname+'.exe')
        check(app,'--self-test')
        print('PASS 0.2.10 transient Edit recovery, permanent loss and changed target rejection, flat and nested item ownership, cross-window and stale item rejection, AMP catalog switch checks and restoration, padded and nonuniform lists, shifted item rejection, reconstructed 251-item TYPE list and scrolling, incomplete and ambiguous list rejection, guarded Low Cut midpoint, wheel replies, independent fine step and reverse, limited display reads, missing baseline retry, Boolean payloads, endpoint direction, stale channel, conflicting feedback and delayed Edit')
        print('PASS 5F1 panel sizes, delayed and missing replies, stale frame, wrong address, layout rejection, pending counts, live errors and zero-verification stop')
        print('PASS extracted desktop app, 19 block labels, W2 Bypass reversible probe, missing readback, ambiguity, stale control, stop, failed restore, hidden slot, checkpoint, resume and review export')
        print('PASS loaded AMP checkpoint before TYPE, refused uncertain picker to CHO transition, unobstructed fallback, selected-only scan, 19-family order, scratch-only menu guard, grid clipping and filtered cells')
        check(app,'--ui-smoke')
        print('PASS native Windows Forms shown, 12 controls, live UIA read on MTA, mute and firmware gates, idle close, no MIDI opened, no script files')
        check(app,'--unexpected',2)
        print('PASS unrecognized arguments rejected')
    else:
        print('Cross-build only. GUI and self-tests require Windows.')
    print('DESKTOP',digest(raw(dist/archive)),archive,flush=True)
    if '--inventory' in sys.argv or win:
        for k,v in files(extract).items():print('DESKTOP-MEMBER',digest(raw(v)),k)
if __name__=='__main__':main()
