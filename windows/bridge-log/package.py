"""Assemble the Windows download from the new Bridge and the verified beta 1 plugin."""
from hashlib import sha256
from pathlib import Path
from sys import argv
from zipfile import ZIP_DEFLATED, ZipFile

source_zip, bridge, output = map(Path, argv[1:])
plugin = 'AM4-Control-0.2.53-Windows-Beta.streamDeckPlugin'
if sha256(source_zip.read_bytes()).hexdigest() != 'b1a01713a5d78f70057d43cfbd13758b8e468e31af0ec87551b0e64c366835ba':
    raise ValueError('Unexpected beta 1 package hash')
with ZipFile(source_zip) as prev:
    files = {plugin: prev.read(plugin)}
files['AM4-Bridge-SDPlus.exe'] = bridge.read_bytes()
digest = sha256(files['AM4-Bridge-SDPlus.exe']).hexdigest().encode()
for path in Path(__file__).with_name('package').iterdir():
    data = path.read_bytes()
    if path.name == 'Router-Setup.ps1':
        assert data.count(b'@BRIDGE_SHA256@') == 1
        data = data.replace(b'@BRIDGE_SHA256@', digest)
    files[path.name] = data
files['SHA256SUMS.txt'] = ''.join(
    f'{sha256(data).hexdigest()}  {name}\r\n' for name, data in sorted(files.items())
).encode()
with ZipFile(output, 'w', compression=ZIP_DEFLATED) as archive:
    for name, data in sorted(files.items()):
        archive.writestr(name, data)
with ZipFile(output) as archive:
    assert archive.testzip() is None
print(f'{sha256(output.read_bytes()).hexdigest()}  {output.name}')
