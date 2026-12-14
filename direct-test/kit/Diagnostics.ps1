[CmdletBinding()]
param([ValidateSet('Collect','Off','On')][string]$Mode='Collect')
$ErrorActionPreference='Stop'
$folder=Join-Path $env:LOCALAPPDATA 'AM4-Control\DirectTest'
$flag=Join-Path $folder 'logging.off'
if(Get-Process -Name 'AM4-Direct-Engine' -ErrorAction SilentlyContinue) {
    throw 'Press Back in Direct Test first. Wait for AM4-Direct-Engine to exit, then run this again.'
}
if($Mode -eq 'Off'){
    [void][IO.Directory]::CreateDirectory($folder)
    [IO.File]::WriteAllText($flag,'')
    Write-Output 'Logging disabled. Existing files are untouched.'
    return
}
if($Mode -eq 'On'){
    if(Test-Path -LiteralPath $flag){Remove-Item -LiteralPath $flag}
    Write-Output 'Logging enabled for the next Direct Test session.'
    return
}
if(Test-Path -LiteralPath $flag) { Write-Warning 'Logging is disabled. These files may be from an earlier session.' }
$files=@('engine.jsonl','plugin.jsonl') | ForEach-Object {
    $p=Join-Path $folder $_
    if(Test-Path -LiteralPath $p -PathType Leaf){Get-Item -LiteralPath $p}
}
if (!$files) { throw 'No Direct Test session found. Enable logging, open the test profile, then press Back.' }
if (@($files).Count -ne 2) { Write-Warning 'One of the session files is missing.' }
foreach($f in $files) {
    $cap=if($f.Name -eq 'engine.jsonl'){320000000}else{180000000}
    if($f.Length -gt $cap){throw "Unexpected size for $($f.Name)"}
}
if (($files | Measure-Object Length -Sum).Sum -gt 500000000) { throw 'Unexpected log size. Check your installation.' }
$zip=Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'AM4-Direct-Test-Logs.zip'
$tmp=Join-Path ([IO.Path]::GetTempPath()) ('AM4-direct-'+[guid]::NewGuid().ToString('N')+'.zip')
try {
    Compress-Archive -LiteralPath @($files.FullName) -DestinationPath $tmp -CompressionLevel Optimal
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $check=[IO.Compression.ZipFile]::OpenRead($tmp)
    try {
        if($check.Entries.Count -ne @($files).Count){throw 'Archive incomplete'}
        foreach($f in $files){if($check.GetEntry($f.Name).Length -ne $f.Length){throw 'Archive size mismatch'}}
    } finally { $check.Dispose() }
    [IO.File]::Copy($tmp,$zip,$true)
} finally { if(Test-Path -LiteralPath $tmp){Remove-Item -LiteralPath $tmp} }
Write-Output "Saved $zip"
Write-Output 'Only the Direct Test session is included. Review MIDI data before sharing. Nothing was uploaded.'
