"""Add the Cab Extras controls to the hardware-tested 0.2.20 plugin."""
import json
import sys
from pathlib import PurePosixPath
from zipfile import ZipFile, ZIP_DEFLATED

with ZipFile(sys.argv[1]) as src, ZipFile(sys.argv[2], 'w', ZIP_DEFLATED) as dst:
    for entry in src.infolist():
        data = src.read(entry)
        name = PurePosixPath(entry.filename).name
        if name == 'manifest.json':
            manifest = json.loads(data)
            assert manifest['Version'] == '0.2.20.0'
            manifest['Version'] = '0.2.22.0'
            data = json.dumps(manifest, separators=(',', ':')).encode()
        elif name == 'direct.js':
            source = data.decode()
            anchor = '  const alias=labels[block]?.get(key);'
            assert source.count(anchor) == 1
            source = source.replace(anchor, '''  // Extras is displayed inside Amp 1, but its Room controls address Cab 1.
  // Cab Master Level is Cab 1 parameter 0 in the isolated Brit Silver capture.
  if (slot==='AMP' && key==='cabmasterlevel')
    return {block:62,address:0,range:catalog.ranges['amp.level']};
  if (slot==='AMP' && (key==='roomlevel' || key==='roomsize')) {
    const cab = labels[62]?.get(key);
    if (cab) return {block:62,address:cab[0],range:catalog.ranges[cab[1]]};
  }
''' + anchor)
            data = source.encode()
        elif name == 'blocks.js':
            data = data.replace(b'AM4 Control 0.2.20 started', b'AM4 Control 0.2.22 started')
        dst.writestr(entry, data)
