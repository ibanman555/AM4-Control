"""Rebuild, audit and validate private kits. No publishing or upload step."""
import json,os,platform,subprocess,sys,shutil,struct,zipfile,zlib
from pathlib import Path
from package import root,base,digest,exe,stage,dist,installer,zip_add,raw
assert __debug__ and sys.version_info>=(3,11)
sys.stdout.reconfigure(encoding='utf-8',errors='replace')
version='0.2.54.3'
source=f'AM4-Control-Direct-Test-{version}-Source.zip'
kit=f'AM4-Control-Direct-Test-{version}-Windows-x64.zip'
mapper='AM4-Parameter-Mapper-0.2.0-Regression-Only-'+version+'.zip'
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
def content(path):
    path=Path(path)
    data=raw(path)
    if path.suffix.lower() in ('.js','.cjs','.md','.json','.txt','.py','.config','.cs','.csproj','.props','.ps1','.cmd','.yml') or path.name in ('.gitattributes','.gitignore','LICENSE','NOTICE'):
        data=data.replace(b'\r\n',b'\n')
        if path.suffix.lower()=='.cmd':data=data.replace(b'\n',b'\r\n')
    return data
def sources():
    paths=[f for folder in ('client','tests','native','helper','mapper','audit','kit') for f in Path(folder).iterdir() if f.is_file()]
    paths+=[Path(f) for f in ['README.md','baseline.json','analyse.py','verify.py','package.py','.gitignore','.gitattributes','global.json','Directory.Build.props','NuGet.Config']]
    with zipfile.ZipFile(dist/source,'w') as z:
        for f in sorted(paths,key=lambda f:f.as_posix()):
            assert f.suffix.lower() not in ('.exe','.dll','.zip','.log','.jsonl','.streamdeckplugin')
            zip_add(z,'direct-test/'+f.as_posix(),content(f))
        original=base.relative_to(root.parent)
        for rel in json.loads(raw('baseline.json')):
            zip_add(z,(original/rel).as_posix(),content(base/rel))
        workflow='.github/workflows/direct-test.yml'
        if Path('..',workflow).exists():zip_add(z,workflow,content(Path('..',workflow)))
    with zipfile.ZipFile(dist/source) as z:assert z.testzip() is None
def files(folder):
    return {f.relative_to(folder).as_posix():f for f in sorted(Path(folder).rglob('*'),key=lambda f:f.relative_to(folder).as_posix()) if f.is_file()}
def bundle(name,items):
    print('Checking',name,flush=True)
    sums=''.join(f'{digest(content(f))}  {path}\n' for path,f in sorted(items.items()))
    with zipfile.ZipFile(dist/name,'w') as z:
        for path,f in sorted(items.items()):zip_add(z,path,content(f))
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
    for name in ['INSTALLER-CONTENTS.sha256','VALIDATION.txt',source]:
        print(digest(raw(dist/name)),name)
    docs={**files('kit'),source:dist/source,'VALIDATION.txt':dist/'VALIDATION.txt'}
    for k,v in files('build/audit').items():docs['Audit/'+k]=v
    bundle(kit,{**docs,installer:dist/installer,'analyse.py':Path('analyse.py'),'INSTALLER-CONTENTS.sha256':dist/'INSTALLER-CONTENTS.sha256'})
    charts={k:v for k,v in docs.items()if not k.endswith(('.cmd','.ps1')) and k not in ('START-HERE.txt','TEST-AND-RESTORE.txt')}
    charts['START-HERE.txt']=Path('mapper/START-HERE.txt')
    bundle(mapper,{**charts,**{'Mapper/'+k:v for k,v in files('build/mapper').items()}})
    (dist/'CHECKSUMS.txt').write_text(''.join(f'{digest(raw(dist/name))}  {name}\n' for name in (kit,mapper,installer,source)),encoding='ascii',newline='\n')
    print((dist/'CHECKSUMS.txt').read_text())
    # Fingerprint members independently of ZIP metadata and host compression.
    # Only hashes and public filenames appear in the workflow log.
    if os.environ.get('GITHUB_ACTIONS')=='true' or '--inventory' in sys.argv:
        for code,name in (('I',installer),('S',source),('M',mapper),('K',kit)):
            with zipfile.ZipFile(dist/name) as z:
                for entry in z.infolist():
                    print('MEMBER',code,digest(z.read(entry)),entry.compress_size,entry.filename)
def restore(project):
    run('dotnet','restore',project,'--locked-mode','--configfile','NuGet.Config')
def normalize_manifest(path):
    data=json.loads(raw(path))
    # Cross-publishing on Linux reports 0.0.0.0 for native Win32 file versions.
    # Use the unique VS_FIXEDFILEINFO in each pinned runtime pack PE. Fail if
    # its layout changes or the SDK reports a different nonzero version.
    marker='VS_VERSION_INFO\0'.encode('utf-16-le')+b'\0\0'+struct.pack('<II',0xfeef04bd,0x10000)
    for packages in data.get('targets',{}).values():
        for group in packages.values():
            native=group.get('native',{})
            native.pop('createdump.exe',None)  # excluded from both distributions
            for filename,meta in native.items():
                assert Path(filename).name==filename and filename.endswith('.dll')
                image=raw(path.parent/filename)
                assert image.startswith(b'MZ') and image.count(marker)==1,filename
                ms,ls=struct.unpack_from('<II',image,image.index(marker)+len(marker))
                version=f'{ms>>16}.{ms&65535}.{ls>>16}.{ls&65535}'
                assert meta['fileVersion'] in ('0.0.0.0',version),filename
                meta['fileVersion']=version
    path.write_bytes(json.dumps(data,separators=(',',':'),sort_keys=True).encode('utf-8'))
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
        for manifest in Path('build',comp).glob('*.json'):
            normalize_manifest(manifest)
        for notice in ('LICENSE.TXT','THIRD-PARTY-NOTICES.TXT'):shutil.copyfile(runtime/notice,Path('build',comp,notice))
    m=Path('build/mapper')
    (m/'createdump.exe').unlink(missing_ok=True)
    for path in ['mapper/Mapper.ps1','client/editor.ps1','build/helper/AM4.Editor.dll','build/allow.json',stage/'amp-controls.json']:
        (m/Path(path).name).write_bytes(content(path))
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
    print('Zlib',zlib.ZLIB_RUNTIME_VERSION)
    (dist/'HOST-TEST-RESULTS.txt').write_text('\n'.join(report)+'\n',encoding='utf8',newline='\n')
    # Keep system names, paths and elapsed times outside the sealed archives.
    facts=['AM4 Direct Test 0.2.54.3 / Mapper 0.2.0    Automated package results',
           'Security hold. No operating-system or hardware acceptance is implied.',
           'PASS baseline SHA-256, JavaScript syntax and profile checks (8 actions, 32 pages, 384 action instances).',
           'PASS Node portable regression suite, cold startup, channel confidence, stale turns, switch and direction tests.',
           'PASS both long refresh tails, interrupted idle read, revalidation, active generation and hardware readback guards.',
           'PASS engine frame checksums, parser, physical-port filter, known captures, negative tests and log bounds.',
           'PASS 320 MB engine and 180 MB client limits, repeat sessions and logging disabled.',
           'PASS independent mapper evidence, wrong target, ambiguous candidates and restoration checks with synthetic samples.',
           'PASS cross-process analyzer fixtures, refresh scheduling and partial response association.',
           'PASS catalog replay with disabled and mismatched channel rejection. See Audit/catalog.csv and AUDIT.md.',
           'Windows verification also runs PowerShell 5.1, UI construction and lookup, owner exit, duplicate refusal,',
           'profile lifecycle, collector and disconnect simulation. See the separate run evidence for the actual host tests.',
           'Hardware, live Edit, full mapper coverage, Defender disposition and cold performance remain open.',
           'Full host timings are available separately under dist/HOST-TEST-RESULTS.txt after a build.',
           '', 'Mapping counts', raw('build/audit/coverage.json').decode('utf8').strip(),'', 'SHA-256']
    for f in (dist/installer,stage/exe,stage/'AM4.Editor.dll',stage/'engine/AM4-Direct-Engine.dll',app,m/'AM4-Parameter-Mapper.dll',m/'allow.json',m/'Mapper.ps1'):
        facts.append(digest(raw(f))+'  '+f.name)
    (dist/'VALIDATION.txt').write_text('\n'.join(facts)+'\n',encoding='utf8',newline='\n')
    if '--test-only' not in sys.argv:pack()
if __name__=='__main__':main()
