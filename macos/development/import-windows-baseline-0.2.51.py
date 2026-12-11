#!/usr/bin/env python3
"""Stage verified Windows 0.2.51 reference assets; no repo modification. Python 3 stdlib.
Usage: python3 tools/import-windows-baseline.py /path/to/AM4-Control-0.2.51.streamDeckPlugin /empty/staging-dir
The exact archive is required from the previous Windows Work handoff. An older GitHub map is not a substitute.
"""
import hashlib, json, sys, zipfile
from pathlib import Path, PurePosixPath
if len(sys.argv)!=3: raise SystemExit(__doc__)
archive=Path(sys.argv[1]); out=Path(sys.argv[2]); prefix='com.ibanman555.am4-control-response-test.sdPlugin/'
bridge_sha='b2012bf7530d3110d6216bc201e738be47999aae4513fb559ed5407b9ae1fb86'
required=['amp-controls.json','amp-choices.json','effect-controls.json','display-catalog.json','discovery-mappings.json','direct.js','blocks.js','plugin.js','managed.js','editor.ps1','manifest.json','am4-control-layout-3.streamDeckProfile','AM4-Bridge-SDPlus.exe','AM4-Control-Router-Setup.ps1']
if out.exists() and any(out.iterdir()): raise SystemExit('Use an empty staging directory; refusing overwrite.')
with zipfile.ZipFile(archive) as z:
    if z.testzip() is not None: raise SystemExit('Corrupt installer')
    entries=z.namelist(); m=json.loads(z.read(prefix+'manifest.json'))
    if m.get('Version')!='0.2.51.0' or m.get('UUID')!='com.ibanman555.am4-control-response-test': raise SystemExit('Wrong Windows build/UUID')
    for name in required:
        if prefix+name not in entries: raise SystemExit('Missing baseline entry '+name)
    if hashlib.sha256(z.read(prefix+'AM4-Bridge-SDPlus.exe')).hexdigest()!=bridge_sha: raise SystemExit('Unexpected Bridge hash; do not substitute')
    # Check exact installer SHA against the prior Windows handoff SHA256SUMS.txt separately.
    for name in required[:5]: json.loads(z.read(prefix+name))
    hashes={}
    for n in entries:
        if n.endswith('/'): continue
        p=PurePosixPath(n)
        if p.is_absolute() or '..' in p.parts or not n.startswith(prefix): raise SystemExit('Unexpected archive path: '+n)
        data=z.read(n); hashes[n]=hashlib.sha256(data).hexdigest()
        if n.endswith('/AM4-Bridge-SDPlus.exe'): continue # Windows binary not usable on Mac; original archive is retained by Work
        target=out/n; target.parent.mkdir(parents=True,exist_ok=True);target.write_bytes(data)
    (out/'REFERENCE-ONLY.json').write_text(json.dumps({'version':m['Version'],'uuid':m['UUID'],'archive_sha256':hashlib.sha256(archive.read_bytes()).hexdigest(),'entry_sha256':hashes,'warning':'Windows reference only. Check archive SHA against previous handoff. Do not run Windows-specific files on Mac.'},indent=2)+'\n')
print('Staged exact source/mappings/profile/assets as Windows reference at',out)
