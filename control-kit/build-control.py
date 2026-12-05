"""Build AM4 Control from the installer verified on a physical Stream Deck +."""
import io
import json
import sys
import uuid
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile

def encode(obj):
    return json.dumps(obj, ensure_ascii=False, separators=(',', ':')).encode()

def profile(data):
    output = io.BytesIO()
    pages = 0
    with ZipFile(io.BytesIO(data)) as original, ZipFile(output, 'w', ZIP_DEFLATED) as target:
        for path in original.namelist():
            root, relative = path.split('/', 1)
            dest = str(uuid.uuid5(uuid.NAMESPACE_URL, 'am4-control-sdplus-layout-3')).upper() + '.sdProfile/' + relative
            obj = json.loads(original.read(path))
            if relative == 'manifest.json':
                obj['Name'] = 'AM4 Control'
            else:
                keys = next(c for c in obj['Controllers'] if c['Type']=='Keypad')['Actions']
                assert keys['1,1']['UUID'].endswith('.preset-up') and keys['2,1']['UUID'].endswith('.preset-down')
                keys['1,1'], keys['2,1'] = keys['2,1'], keys['1,1']
                keys['0,1']['Settings']['navigationLayout'] = 3
                pages += 1
            target.writestr(dest, encode(obj))
    assert pages == 32
    return output.getvalue()

with ZipFile(sys.argv[1]) as original, ZipFile(sys.argv[2], 'w', ZIP_DEFLATED) as target:
    for path in original.namelist():
        name = Path(path).name
        data = original.read(path)
        if name == 'manifest.json':
            obj = json.loads(data)
            assert obj['Version'] == '0.2.19.0'
            obj.update(Name='AM4 Control', Category='AM4 Control', Version='0.2.20.0')
            obj['Profiles'][0]['Name'] = 'am4-control-layout-3'
            next(a for a in obj['Actions'] if a['UUID'].endswith('.open'))['Name'] = 'Open AM4 Control'
            data = encode(obj)
        elif name.endswith('.streamDeckProfile'):
            data = profile(data)
            path = path.replace(name, 'am4-control-layout-3.streamDeckProfile')
        elif name == 'dial-layout.json':
            obj = json.loads(data)
            items = {i['key']:i for i in obj['items']}
            for key, rect in [('caption',[2,0,196,25]),('value',[2,25,196,32]),('indicator',[14,60,172,7])]:
                items[key]['rect'] = rect
            obj['items'].append(dict(key='pushLabel',type='text',alignment='center',font=dict(size=16,weight=600),rect=[2,71,196,26],value=''))
            data = encode(obj)
        elif name == 'blocks.js':
            s = data.decode()
            for old,new in [("const profile = 'am4-response-test';","const profile = 'am4-control-layout-3';\nconst pushLabels = ['Channel (-)', 'Channel (+)', 'Scene (-)', 'Scene (+)'];"),('navigationLayout !== 2','navigationLayout !== 3'),('const feedback={caption:', 'const feedback={pushLabel:pushLabels[col],caption:'),('SD Plus Response Test 6 started','AM4 Control 0.2.20 started')]:
                assert s.count(old)==1, old
                s = s.replace(old,new)
            data = s.encode()
        target.writestr(path,data)
