[CmdletBinding()]
param([string]$BridgeExe)
$ErrorActionPreference = 'Stop'

if (!$BridgeExe) {
    $processes = @(Get-Process -Name AM4-Bridge -ErrorAction SilentlyContinue)
    if ($processes.Count -eq 1) { $BridgeExe = $processes[0].Path }
}
if (!$BridgeExe) { $BridgeExe = Read-Host 'Enter the full path of the working AM4-Bridge.exe' }
$exe = Get-Item -LiteralPath ($BridgeExe.Trim('"'))
$deck = Join-Path $env:APPDATA 'Elgato\StreamDeck'
$plugin = Join-Path $deck 'Plugins\com.ibanman555.am4-control.sdPlugin'
$manifest = Get-Content -LiteralPath (Join-Path $plugin 'manifest.json') -Raw | ConvertFrom-Json
$ports = Get-Item -LiteralPath (Join-Path $env:LOCALAPPDATA 'AM4-Control\Bridge\ports.txt')
$profiles = @(Get-ChildItem -Path $deck -Directory -Filter 'Profiles*')
$midi = @(Get-ChildItem -LiteralPath (Join-Path $env:ProgramData 'Microsoft\MIDI') -Filter '*.midiconfig.json' -Recurse -File)
if (!$midi.Count) { throw 'Could not locate the saved Windows MIDI Services profile. Check its location in Windows MIDI Settings before proceeding.' }
if (!$profiles.Count) { throw 'Could not locate the Stream Deck profile folders.' }
$backup = Join-Path ([Environment]::GetFolderPath('MyDocuments')) ('AM4-Baseline-' + (Get-Date -Format yyyyMMdd-HHmmss) + '-' + [Guid]::NewGuid().ToString('N').Substring(0,8))
New-Item -ItemType Directory -Path $backup | Out-Null
Copy-Item -LiteralPath $exe.FullName,$ports.FullName -Destination $backup
Copy-Item -LiteralPath $plugin -Destination $backup -Recurse
foreach ($dir in $profiles) { Copy-Item -LiteralPath $dir.FullName -Destination $backup -Recurse }
$midiRoot = Join-Path $env:ProgramData 'Microsoft\MIDI'
foreach ($file in $midi) {
    $relative = $file.FullName.Substring($midiRoot.Length).TrimStart('\')
    $destination = Join-Path (Join-Path $backup 'MIDI') $relative
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination)) | Out-Null
    Copy-Item -LiteralPath $file.FullName -Destination $destination
}
$pluginVersion = [string]$manifest.Version
if ($pluginVersion -notmatch '^\d+\.\d+\.\d+\.0$') { throw "Unexpected plugin version $pluginVersion. Check the installed manifest." }
$packageVersion = $pluginVersion.Substring(0,$pluginVersion.Length-2)
$installer = "AM4-Control-$packageVersion.streamDeckPlugin"
$url = "https://raw.githubusercontent.com/ibanman555/AM4-Control/8ec5619419a91fc8a52de4a69dbdf89a82834335/downloads/$installer"
Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile (Join-Path $backup $installer)
if ((Get-FileHash -LiteralPath $exe.FullName).Hash -ne (Get-FileHash -LiteralPath (Join-Path $backup $exe.Name)).Hash) { throw 'Bridge copy did not match the original.' }
$summary = @("Bridge version: $($exe.VersionInfo.ProductVersion)", "Bridge SHA256: $((Get-FileHash -LiteralPath $exe.FullName).Hash)", "Plugin version: $pluginVersion", "Installer SHA256: $((Get-FileHash -LiteralPath (Join-Path $backup $installer)).Hash)", "Backup: $backup")
$summary | Set-Content -LiteralPath (Join-Path $backup 'versions.txt')
$checksums = @(Get-ChildItem -LiteralPath $backup -File -Recurse | ForEach-Object { Get-FileHash -LiteralPath $_.FullName } | Select-Object Hash,Path)
$checksums | Export-Csv -NoTypeInformation -LiteralPath (Join-Path $backup 'SHA256.csv')
$summary
