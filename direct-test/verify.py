"""Create the test kit only after validating the exact staged installer on Windows."""
import os,platform,subprocess,sys,zipfile
from pathlib import Path
from package import root,base,digest,exe,stage,dist,installer,zip_add,raw
assert __debug__
sys.stdout.reconfigure(encoding='utf-8',errors='replace')
source='AM4-Control-Direct-Test-0.2.54.1-Source.zip'
kit='AM4-Control-Direct-Test-0.2.54.1-Windows-x64.zip'
def checked(args):
    print('Running',args,flush=True)
    r=subprocess.run(args,stdout=subprocess.PIPE,stderr=subprocess.STDOUT)
    text=r.stdout.decode('utf8',errors='replace')
    text=text.replace('\r\n','\n')
    text=''.join('Saved isolated test archive\n' if line.startswith('Saved ') else line for line in text.splitlines(keepends=True))
    print(text,flush=True)
    if r.returncode:raise RuntimeError(args)
    return text
def source_zip():
    paths=[f for folder in ('client','tests','native','kit') for f in Path(folder).iterdir() if f.is_file()]
    paths+=[Path(f) for f in ['README.md','baseline.json','analyse.py','verify.py','package.py','.gitignore','.gitattributes']]
    with zipfile.ZipFile(dist/source,'w') as z:
        for f in sorted(paths):zip_add(z,'direct-test/'+f.as_posix(),raw(f))
        original=base.relative_to(root.parent)
        for rel in __import__('json').loads(raw('baseline.json')):
            zip_add(z,(original/rel).as_posix(),raw(base/rel))
        workflow='.github/workflows/direct-test.yml'
        if Path('..',workflow).exists():zip_add(z,workflow,raw(Path('..',workflow)))
    with zipfile.ZipFile(dist/source) as z:assert z.testzip() is None
def bundle(report):
    source_zip()
    files={installer:raw(dist/installer),source:raw(dist/source),'VALIDATION.txt':report.encode('utf8'),
           'analyse.py':raw('analyse.py')}
    for path in Path('kit').iterdir():
        if path.is_file():files[path.name]=raw(path)
    hashes=''.join(f'{digest(data)}  {key}\n' for key,data in sorted(files.items()))
    files['SHA256SUMS.txt']=hashes.encode('ascii')
    out=dist/kit
    with zipfile.ZipFile(out,'w') as z:
        for rel,data in sorted(files.items()):zip_add(z,rel,data)
    with zipfile.ZipFile(out) as z:
        assert z.testzip() is None and set(z.namelist())==set(files)
        for line in z.read('SHA256SUMS.txt').decode().splitlines():
            sha,rel=line.split('  ');assert digest(z.read(rel))==sha
    sums=digest(raw(out))+'  '+kit+'\n'+hashes
    (dist/'CHECKSUMS.txt').write_text(sums,encoding='ascii',newline='\n')
    print('PASS outer ZIP and all SHA256SUMS.txt entries\n'+sums)
if __name__=='__main__':
    assert sys.platform=='win32'
    rev=os.getenv('GITHUB_SHA','local')
    job=os.getenv('GITHUB_RUN_ID','local')
    report=f"""AM4 CONTROL DIRECT TEST 0.2.54.1  |  AUTOMATED VALIDATION
Source revision {rev}
Windows job https://github.com/ibanman555/AM4-Control/actions/runs/{job}
Environment {platform.platform()} / Python {platform.python_version()}
"""
    report+='Build SDK '+checked(['dotnet','--version'])+'Node '+checked(['node','--version'])
    report+=checked([sys.executable,'package.py'])
    report+=checked(['powershell.exe','-NoProfile','-NonInteractive','-ExecutionPolicy','Bypass','-File','tests/worker.ps1'])
    report+=checked(['node','--test','--test-concurrency=1','--test-reporter=spec','tests/core.cjs','tests/windows.cjs'])
    report+=checked([sys.executable,'tests/analysis.py'])
    report+='\nSHA-256 of installer and embedded engine\n'
    for f in (dist/installer,stage/exe):report+=digest(raw(f))+'  '+f.name+'\n'
    report+="""
These are automated passes on the Windows runner, including the extracted
self-contained engine, actual child processes and simulated device events.
The scheduling assertions exercise the 400 ms idle boundary and recovery.
The mapping assertions compare the runtime resolver and catalogs. They do
not certify every address or model on firmware. Visual feedback and most
editor navigation use a simulated host and accessibility replies. A Windows
PowerShell 5.1 process compiled the scoped toolbar/owner helper, loaded the
UIA assemblies and exercised the missing-Edit path. The collector ran twice
in an isolated folder. Limit tests filled both byte budgets independently.
The combined limit is 50,000,000 bytes. The desktop export is a separate copy.

Additional development checks (private inputs, outside CI)
The original 0.2.53.0 handoff SHA256 list and source tree were verified.
Its 717 eligible events (2 merged) replayed as 715 identical resolved input
commands before adaptation for direct MIDI, with net signed ticks -23.
Breakdown included 512 Gain, 64 Bass and 139 Delay Time. The handoff logs
are intentionally excluded from the source package. See tests/replay.cjs.

The prior Direct Test trace was also processed offline with the updated
analyzer and the new timing rule. In the unchanged trace, 50 of 539 turns
began inside qualifying display sweeps. Eight overlapped the sweeps preceding
long display gaps. The trace is private and excluded. See TIMING.md for
limitations. Those numbers do not measure this build on an AM4.

PENDING ON WINDOWS 11 HARDWARE
Real Stream Deck installation, profile import, page swipes and physical dials.
Shared AM4 MIDI In/Out with Edit running, disconnect and reconnect with USB.
All three directions, encoder acceleration and continuous reversals under load.
Minimized Gain, model picker access, scene, channel, bypass, Tuner and SAVE.
Real display and audio latency, equivalence to 0.2.53, idle performance,
sleep/restart, coexisting original installation and end-to-end rollback.
No hardware pass is claimed. See TEST-AND-RESTORE.txt.
"""
    bundle(report)
