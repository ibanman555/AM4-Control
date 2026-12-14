"""Build only from the frozen production assets + the Direct Test overlay."""
import base64,hashlib,json,os,shutil,struct,subprocess,sys,uuid,zipfile
from pathlib import Path

root=Path(__file__).resolve().parent
os.chdir(root)
old='com.ibanman555.am4-control-response-test'
new='com.ibanman555.am4-control-direct-test'
base=root.parent/'streamdeck'/(old+'.sdPlugin')
name='AM4 Control Direct Test'
profile='am4-control-direct-054'
stage=root/'build'/(new+'.sdPlugin')
dist=root/'dist'
installer='AM4-Control-Direct-Test-0.2.54.2.streamDeckPlugin'
exe='engine/AM4-Direct-Engine.exe'
def digest(data):return hashlib.sha256(data).hexdigest()
def raw(f):return Path(f).read_bytes()
def encode(x):return json.dumps(x,separators=(',',':'),ensure_ascii=False).encode()
def new_id(uid):return str(uuid.uuid5(uuid.NAMESPACE_URL,new+'/'+uid))
def page_path(uid):return base64.b32hexencode(uuid.UUID(uid).bytes).decode().rstrip('=').translate(str.maketrans('UV','VW'))+'Z'
def zip_add(z,path,contents):
    info=zipfile.ZipInfo(str(path).replace('\\','/'),date_time=(2026,12,13,0,0,0))
    info.create_system=0
    info.external_attr=32
    z.writestr(info,contents,compress_type=zipfile.ZIP_DEFLATED,compresslevel=6)
def make_profile():
    previous=set()
    with zipfile.ZipFile(next(base.glob('*.streamDeckProfile'))) as z:
        prefix=z.namelist()[0].split('/')[0]
        meta=json.loads(z.read(prefix+'/manifest.json'))
        old_ids=meta['Pages']['Pages']
        assert len(old_ids)==32 and len(set(old_ids))==32
        ids=[new_id(uid) for uid in old_ids]
        docs={}
        for index,(before,after) in enumerate(zip(old_ids,ids)):
            page=json.loads(z.read(prefix+'/Profiles/'+page_path(before)+'/manifest.json'))
            for panel in page['Controllers']:
                for key,action in panel['Actions'].items():
                    previous.add(action['ActionID'])
                    action['ActionID']=new_id(action['ActionID'])
                    assert action['UUID'].startswith(old+'.')
                    action['UUID']=action['UUID'].replace(old,new)
            docs['Profiles/'+page_path(after)+'/manifest.json']=page
        meta.update(Name=name,Pages={'Current':ids[0],'Default':ids[0],'Pages':ids})
    top=new_id(prefix).upper()+'.sdProfile/'
    with zipfile.ZipFile(stage/(profile+'.streamDeckProfile'),'w') as z:
        zip_add(z,top+'manifest.json',encode(meta))
        for path,page in docs.items():zip_add(z,top+path,encode(page))
    return previous|set(old_ids)
def stage_files(local):
    if stage.exists():shutil.rmtree(stage)
    stage.mkdir(parents=True)
    for rel,expected in json.loads(raw('baseline.json')).items():
        data=raw(base/rel)
        if rel.endswith(('.js','.json','.txt','.ps1','.cs')) or rel.startswith('notices/'):
            data=data.replace(b'\r\n',b'\n')
        assert digest(data)==expected,rel
        dest=stage/rel
        dest.parent.mkdir(parents=True,exist_ok=True)
        if rel=='manifest.json':
            m=json.loads(data.replace(old.encode(),new.encode()))
            m.update(Name=name,Category=name,Version='0.2.54.2',Description='Experimental Windows profile with an embedded physical AM4 MIDI engine. Stop the standalone router first.')
            m['Profiles'][0]['Name']=profile
            for a in m['Actions']:
                if a['UUID'].endswith('.open'):
                    a.update(Name='Open AM4 Control Direct Test',Tooltip='Open Direct Test. Back releases the embedded engine.')
                if a['UUID'].endswith('.gain'):
                    a.update(Name='AMP Gain (Direct Test)',Tooltip='Companion dial for the selected Amp page. Open the Direct Test profile to start MIDI.')
            dest.write_text(json.dumps(m,indent=2)+'\n',encoding='utf8',newline='\n')
        elif rel.endswith('.streamDeckProfile'):pass
        else:dest.write_bytes(data)
    for f in Path('client').iterdir():
        if f.is_file() and f.suffix!='.cs':(stage/f.name).write_bytes(raw(f).replace(b'\r\n',b'\n'))
    ids=make_profile()
    if not local:
        f=Path('build')/exe
        data=raw(f)
        pe=struct.unpack_from('<I',data,60)[0]
        assert data[:2]==b'MZ' and data[pe:pe+6]==b'PE\x00\x00d\x86' and len(data)>40000
        shutil.copytree(f.parent,stage/'engine',ignore=shutil.ignore_patterns('createdump.exe','*.pdb'))
        shutil.copyfile('build/helper/AM4.Editor.dll',stage/'AM4.Editor.dll')
        assert (stage/'engine/AM4-Direct-Engine.dll').is_file()
    verify(ids,local)
def verify(prior,local):
    m=json.loads(raw(stage/'manifest.json'))
    assert m['UUID']==new and m['Name']==name and m['Version']=='0.2.54.2'
    assert m['Nodejs']['Version']=='24' and (stage/m['CodePath']).is_file()
    assert m['Profiles']==[dict(Name=profile,DeviceType=7,Readonly=True,DontAutoSwitchWhenInstalled=True,AutoInstall=True)]
    roles={'open','gain','slot','back','param','tuner','preset-down','preset-up'}
    assert {a['UUID'] for a in m['Actions']}=={new+'.'+r for r in roles} and len(m['Actions'])==8
    for a in m['Actions']:
        for icon in [a['Icon']]+[s['Image'] for s in a['States']]:
            assert (stage/(icon+'.png')).is_file()
        if 'Encoder' in a:assert (stage/a['Encoder']['layout']).is_file()
    found=set()
    with zipfile.ZipFile(stage/(profile+'.streamDeckProfile')) as z:
        assert not z.testzip() and len(z.namelist())==33
        top=z.namelist()[0].split('/')[0]+'/'
        doc=json.loads(z.read(top+'manifest.json'))
        pages=doc['Pages']
        assert pages['Default']==pages['Current']==pages['Pages'][0]
        for i,uid in enumerate(pages['Pages']):
            assert uid not in prior
            page=json.loads(z.read(top+'Profiles/'+page_path(uid)+'/manifest.json'))
            for ctl in page['Controllers']:
                expected=['slot']*4+['back','preset-down','preset-up','tuner'] if ctl['Type']=='Keypad' else ['param']*4
                for n,role in enumerate(expected):
                    a=ctl['Actions'][f'{n%4},{n//4}']
                    assert a['UUID']==new+'.'+role and a['Settings']['page']==i
                    assert a['ActionID'] not in prior
                    found.add(a['ActionID'])
        assert len(found)==384
    assert len(list(stage.rglob('*.exe')))==(0 if local else 1)
    for f in stage.glob('*.js'):subprocess.run(['node','--check',str(f)],check=True)
    for f in stage.glob('*.json'):json.loads(raw(f))
    for f in stage.iterdir():
        if f.suffix in ('.js','.ps1','.cs','.json'):
            data=raw(f)
            for forbidden in [old,'SendInput','SetCursorPos','SetForegroundWindow','schtasks.exe','PersistentRouter','AM4-Control-Gain-v1','SendKeys','AM4 Control (A)','AM4 Control (B)']:
                assert forbidden.encode() not in data,(f,forbidden)
    print('PASS frozen assets and resolver SHA-256, 8 action IDs, 32 pages, 384 unique instances, page folders, JS syntax, no production pipe or input injection APIs')
def package():
    dist.mkdir(exist_ok=True)
    dest=dist/installer
    with zipfile.ZipFile(dest,'w') as z:
        for f in sorted(stage.rglob('*'),key=lambda p:p.relative_to(stage).as_posix()):
            if f.is_file():zip_add(z,f.relative_to(stage.parent).as_posix(),raw(f))
    with zipfile.ZipFile(dest) as z:
        assert not z.testzip()
        assert len(z.namelist())==len(set(z.namelist()))
        assert all(p.startswith(stage.name+'/') for p in z.namelist())
        for f in z.namelist():assert z.read(f)==raw(stage.parent/f)
        shutil.rmtree('build/extracted',ignore_errors=True)
        z.extractall('build/extracted')
    if sys.platform=="win32":subprocess.run([str(Path('build/extracted')/stage.name/exe),'--self-test'],check=True)
    print('PASS exact packaged PE AMD64, extracted files, ZIP integrity',digest(raw(dest)))
if __name__=='__main__':
    assert __debug__,'Use Python without -O'
    local='--local' in sys.argv
    stage_files(local)
    if not local:package()
