"""Rebuild, audit and validate private kits. No publishing or upload step."""
import json,os,platform,subprocess,sys,shutil,struct,zipfile
from pathlib import Path
from package import root,base,digest,exe,stage,dist,installer,zip_add,raw
assert __debug__ and sys.version_info>=(3,11)
sys.stdout.reconfigure(encoding='utf-8',errors='replace')
version='0.2.54.2'
source=f'AM4-Control-Direct-Test-{version}-Source.zip'
kit=f'AM4-Control-Direct-Test-{version}-Windows-x64.zip'
mapper='AM4-Parameter-Mapper-0.2.0-Windows-x64.zip'
win=sys.platform=='win32'
report=['AM4 Control Direct Test '+version+' and Parameter Mapper 0.2.0','Automated validation only',platform.platform(),sys.version]
def run(*args):
    print('>',*args,flush=True)
    r=subprocess.run(args,stdout=subprocess.PIPE,stderr=subprocess.STDOUT)
    data=r.stdout.decode('utf8',errors='replace').replace('\r\n','\n')
    print(data,flush=True)
    if r.returncode:raise RuntimeError(args)
    clean=data.replace(str(root),'[project]').replace(str(Path.home()),'[user]')
    report.append('$ '+' '.join(args).replace(sys.executable,'python')+'\n'+clean)
def sources():
    paths=[f for folder in ('client','tests','native','helper','mapper','audit','kit') for f in Path(folder).iterdir() if f.is_file()]
    paths+=[Path(f) for f in ['README.md','baseline.json','analyse.py','verify.py','package.py','.gitignore','.gitattributes','global.json','Directory.Build.props','NuGet.Config']]
    with zipfile.ZipFile(dist/source,'w') as z:
        for f in sorted(paths):
            assert f.suffix.lower() not in ('.exe','.dll','.zip','.log','.jsonl','.streamdeckplugin')
            zip_add(z,'direct-test/'+f.as_posix(),raw(f))
        original=base.relative_to(root.parent)
        for rel in json.loads(raw('baseline.json')):
            zip_add(z,(original/rel).as_posix(),raw(base/rel))
        workflow='.github/workflows/direct-test.yml'
        if Path('..',workflow).exists():zip_add(z,workflow,raw(Path('..',workflow)))
    with zipfile.ZipFile(dist/source) as z:assert z.testzip() is None
def files(folder):
    return {f.relative_to(folder).as_posix():f for f in sorted(Path(folder).rglob('*')) if f.is_file()}
def bundle(name,items):
    print('Checking',name,flush=True)
    sums=''.join(f'{digest(raw(f))}  {path}\n' for path,f in sorted(items.items()))
    with zipfile.ZipFile(dist/name,'w') as z:
        for path,f in sorted(items.items()):zip_add(z,path,raw(f))
        zip_add(z,'SHA256SUMS.txt',sums.encode('ascii'))
    with zipfile.ZipFile(dist/name) as z:
        assert z.testzip() is None and len(z.namelist())==len(items)+1
        for s in z.read('SHA256SUMS.txt').decode().splitlines():
            h,p=s.split('  ');assert digest(z.read(p))==h
    print('PASS all entries, CRC and SHA-256',digest(raw(dist/name)),flush=True)
def pack():
    sources()
    inventory=''.join(f'{digest(raw(v))}  {k}\n' for k,v in files(stage).items())
    (dist/'INSTALLER-CONTENTS.sha256').write_text(inventory,encoding='ascii',newline='\n')
    docs={**files('kit'),source:dist/source,'VALIDATION.txt':dist/'VALIDATION.txt'}
    for k,v in files('build/audit').items():docs['Audit/'+k]=v
    bundle(kit,{**docs,installer:dist/installer,'analyse.py':Path('analyse.py'),'INSTALLER-CONTENTS.sha256':dist/'INSTALLER-CONTENTS.sha256'})
    charts={k:v for k,v in docs.items()if not k.endswith(('.cmd','.ps1')) and k not in ('START-HERE.txt','TEST-AND-RESTORE.txt')}
    charts['START-HERE.txt']=Path('mapper/START-HERE.txt')
    bundle(mapper,{**charts,**{'Mapper/'+k:v for k,v in files('build/mapper').items()}})
    (dist/'CHECKSUMS.txt').write_text(''.join(f'{digest(raw(dist/name))}  {name}\n' for name in (kit,mapper,installer,source)),encoding='ascii',newline='\n')
    print((dist/'CHECKSUMS.txt').read_text())
def restore(project):
    run('dotnet','restore',project,'--locked-mode','--configfile','NuGet.Config')
def main():
    dist.mkdir(exist_ok=True)
    for d in ['build/engine','build/helper','build/mapper','build/audit','build/extracted']:
        if Path(d).is_dir():shutil.rmtree(d)
    run('dotnet','--version');run('node','--version')
    assert subprocess.check_output(['node','-p','process.version']).startswith(b'v24.')
    run(sys.executable,'package.py','--local')
    run('node','audit/run.cjs')
    Path('build/Catalog.cs').write_text('internal static class Catalog { public const string Hash="'+digest(raw('build/allow.json')).upper()+'"; }\n',encoding='ascii',newline='\n')
    for proj,folder in [('native/Direct','engine'),('helper/Helper','helper'),('mapper/Mapper','mapper')]:
        project=proj+'.csproj';restore(project)
        run('dotnet','build' if folder=='helper' else 'publish',project,'--no-restore','-c','Release','-o','build/'+folder)
    assets=json.loads(raw('native/obj/project.assets.json'))
    runtime=next(Path(f)/'microsoft.netcore.app.runtime.win-x64/8.0.34' for f in assets['packageFolders'] if (Path(f)/'microsoft.netcore.app.runtime.win-x64/8.0.34/LICENSE.TXT').is_file())
    for comp in ['engine','mapper']:
        for notice in ('LICENSE.TXT','THIRD-PARTY-NOTICES.TXT'):shutil.copyfile(runtime/notice,Path('build',comp,notice))
    m=Path('build/mapper')
    (m/'createdump.exe').unlink(missing_ok=True)
    for path in ['mapper/Mapper.ps1','client/editor.ps1','build/helper/AM4.Editor.dll','build/allow.json',stage/'amp-controls.json']:
        shutil.copyfile(path,m/Path(path).name)
    app=m/'AM4-Parameter-Mapper.exe';pe=raw(app)
    assert pe[:2]==b'MZ' and pe[struct.unpack_from('<I',pe,60)[0]+4:][:2]==b'd\x86'
    assert list(m.glob('*.exe'))==[app]
    restore('tests/Protocol.csproj')
    run('dotnet','run','--no-restore','-c','Release','--project','tests/Protocol.csproj','--','build/commands.tsv')
    run(sys.executable,'package.py')
    run(sys.executable,'tests/analysis.py')
    tests=['tests/core.cjs']
    if win:
        run(str(app),'--self-test')
        run('powershell.exe','-NoProfile','-STA','-NonInteractive','-ExecutionPolicy','RemoteSigned','-File',str(m/'Mapper.ps1'),'-FormTest')
        run(str(app),'--ui-smoke')
        for f in ['worker','mapper']:
            run('powershell.exe','-NoProfile','-STA','-NonInteractive','-ExecutionPolicy','RemoteSigned','-File','tests/'+f+'.ps1')
        tests.append('tests/windows.cjs')
    else:
        report.append('This invocation cross-compiled the x64 Windows binaries. Windows lifecycle, WinRT, PowerShell 5.1 and host integration require a separate Windows run.')
    run('node','--test','--test-concurrency=1','--test-reporter=spec',*tests)
    for f in (dist/installer,stage/exe,stage/'AM4.Editor.dll',stage/'engine/AM4-Direct-Engine.dll',app,m/'AM4-Parameter-Mapper.dll',m/'allow.json'):
        report.append(digest(raw(f))+'  '+f.name)
        print(report[-1])
    report.append('No real hardware, Elgato application, AM4-Edit, Defender verdict or physical acceptance is represented by these results.')
    (dist/'VALIDATION.txt').write_text('\n'.join(report)+'\n',encoding='utf8',newline='\n')
    if '--test-only' not in sys.argv:pack()
if __name__=='__main__':main()
