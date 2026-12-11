"""Package the verified 0.1.1 diagnostic runtime with the public quick start."""
from hashlib import sha256
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

guides = Path(__file__).resolve().parent
kits = guides.parent / "kits"
original = "AM4-Control-Mac-Beta-0.1.1"
public = "AM4-Control-0.1.1-macOS-Diagnostic-Quick-Start"
volunteer_kit = kits / f"{original}-Volunteer-Kit.zip"
if sha256(volunteer_kit.read_bytes()).hexdigest() != "d63abd590e08ddb242242c686f9733ee85eb822f4e05477f49451dc5904d4b35":
    raise SystemExit("Unexpected volunteer kit checksum.")

with ZipFile(volunteer_kit) as archive:
    runtime = [
        f"{original}.streamDeckPlugin", "Build.sh", "Run-Router.sh",
        "Router-Service.sh", "Capture-AX.sh", "Collect-Results.sh",
        "Test-Report-Template.txt", "src/router.c", "src/ax-probe.m",
    ]
    files = {name: archive.read(f"{original}/{name}") for name in runtime}

for name in ("START-HERE.txt", "DETAILED-INSTRUCTIONS.txt"):
    files[name] = (guides / name).read_bytes()
files["SHA256SUMS.txt"] = "".join(
    f"{sha256(data).hexdigest()}  {name}\n" for name, data in sorted(files.items())
).encode()

with ZipFile(kits / f"{public}.zip", "w") as archive:
    for name, data in sorted(files.items()):
        entry = ZipInfo(f"{public}/{name}")
        entry.create_system = 3
        entry.external_attr = (0o100755 if name.endswith(".sh") else 0o100644) << 16
        archive.writestr(entry, data, compress_type=ZIP_DEFLATED, compresslevel=9)
