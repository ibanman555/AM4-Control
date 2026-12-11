#!/usr/bin/env python3
"""Opt-in per-user pass-through service. No MIDI injection, no root."""
import argparse, os, pathlib, plistlib, secrets, shutil, subprocess, sys
LABEL='com.ibanman555.am4-control-mac-development'
HOME=pathlib.Path.home(); STATE=HOME/'Library/Application Support/AM4-Control-Mac-Beta'
PLIST=HOME/'Library/LaunchAgents'/f'{LABEL}.plist'; DOMAIN=f'gui/{os.getuid()}'
def call(*args,check=True): return subprocess.run(['launchctl',*args],check=check)
def main():
    if sys.platform!='darwin' or os.getuid()==0: raise SystemExit('Run as the logged-in Mac user, never sudo.')
    os.umask(0o077)
    p=argparse.ArgumentParser(); sp=p.add_subparsers(dest='action',required=True)
    install=sp.add_parser('install'); install.add_argument('source',type=int); install.add_argument('destination',type=int)
    sp.add_parser('status'); sp.add_parser('remove'); a=p.parse_args()
    if a.action=='status': return call('print',f'{DOMAIN}/{LABEL}',check=False).returncode
    if a.action=='remove':
        r=call('bootout',f'{DOMAIN}/{LABEL}',check=False)
        if r.returncode and call('print',f'{DOMAIN}/{LABEL}',check=False).returncode==0: raise SystemExit('Service still loaded; not removing plist.')
        PLIST.unlink(missing_ok=True); print('Restore original physical ports in Edit. State/logs retained.'); return 0
    if PLIST.exists() or call('print',f'{DOMAIN}/{LABEL}',check=False).returncode==0: raise SystemExit('Existing service; remove explicitly first.')
    for v in (a.source,a.destination):
        if not -(2**31)<=v<2**31 or not v: raise SystemExit('Invalid endpoint ID')
    binary=pathlib.Path(__file__).resolve().parent/'build/am4-dev-router'
    if not binary.is_file(): raise SystemExit('Run bash Build.sh first.')
    print('Close AM4-Edit and the 0.1.0 router; disconnect other controllers. This enables per-user login startup.')
    if input('Type INSTALL to consent: ')!='INSTALL': return 1
    STATE.mkdir(parents=True,exist_ok=True); PLIST.parent.mkdir(parents=True,exist_ok=True)
    if STATE.is_symlink() or STATE.stat().st_uid!=os.getuid(): raise SystemExit('Unsafe state directory')
    STATE.chmod(0o700); dest=STATE/'am4-dev-router'; shutil.copyfile(binary,dest); dest.chmod(0o700)
    ids=set()
    while len(ids)<2:
        v=-1-secrets.randbelow(2**30)
        if v not in (a.source,a.destination): ids.add(v)
    src, dst=sorted(ids)
    config={'Label':LABEL,'ProgramArguments':[str(dest),str(STATE),str(a.source),str(a.destination),str(src),str(dst)],'RunAtLoad':True,'KeepAlive':True,'ThrottleInterval':5,'StandardOutPath':str(STATE/'development-router.log'),'StandardErrorPath':str(STATE/'development-router-error.log')}
    with PLIST.open('xb') as f: plistlib.dump(config,f)
    try: call('bootstrap',DOMAIN,str(PLIST))
    except subprocess.CalledProcessError: PLIST.unlink(missing_ok=True); raise
    print('Installed development service. Verify stable endpoint identity/reappearance, not just matching names.')
    return 0
if __name__=='__main__': sys.exit(main())
