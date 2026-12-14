$ErrorActionPreference='Stop'
$plugin=(Resolve-Path 'build\extracted\com.ibanman555.am4-control-direct-test.sdPlugin').Path
foreach ($script in @("$plugin\editor.ps1") + @(Get-ChildItem mapper\*.ps1 | ForEach-Object FullName) + @(Get-ChildItem kit\*.ps1 | ForEach-Object FullName)) {
    $issues=$null
    [void][Management.Automation.Language.Parser]::ParseFile($script,[ref]$null,[ref]$issues)
    if ($issues) { throw ($issues | Out-String) }
}
$answer='{"op":"read"}' | powershell.exe -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File "$plugin\editor.ps1" -OwnerPid $PID
if ($LASTEXITCODE -or ($answer[-1] | ConvertFrom-Json).hint -ne 'Open AM4-Edit') { throw "Worker smoke failure $answer" }
if (($answer[0..4] | ForEach-Object { ($_ | ConvertFrom-Json).stage }) -join ',' -ne 'script,uia,helper,catalog,ready') { throw "Bad readiness sequence" }
Write-Output 'PASS PowerShell 5.1 parser, UIA assembly loading, compiled helper, missing Edit response and worker EOF'
$demo=Join-Path $env:TEMP ([guid]::NewGuid().ToString('N'))
$prior=$env:LOCALAPPDATA
try {
    $env:LOCALAPPDATA=$demo
    $desktop=New-Item -Type Directory -Path "$demo\Desktop"
    $collector=[scriptblock]::Create((Get-Content kit\Diagnostics.ps1 -Raw).Replace("[Environment]::GetFolderPath('DesktopDirectory')",'$desktop.FullName'))
    & $collector -Mode Off
    if (!(Test-Path "$demo\AM4-Control\DirectTest\logging.off")) {throw 'Logging off failed'}
    & $collector -Mode On
    if (Test-Path "$demo\AM4-Control\DirectTest\logging.off") {throw 'Logging on failed'}
    foreach($file in 'plugin','engine','extra'){Set-Content "$demo\AM4-Control\DirectTest\$file.jsonl" -Value '{}' -Encoding ASCII}
    & $collector
    & $collector
    if (@(Get-ChildItem $desktop.FullName -Filter '*.zip').Count -ne 1) {throw 'Collector created more than one ZIP'}
    $z=[IO.Compression.ZipFile]::OpenRead("$demo\Desktop\AM4-Direct-Test-Logs.zip")
    try { if($z.Entries.Count -ne 2 -or $z.GetEntry('extra.jsonl')) {throw 'Unexpected contents'} } finally {$z.Dispose()}
    Write-Output 'PASS privacy scope, disable and enable, combined archive and replacement'
} finally {
    $env:LOCALAPPDATA=$prior
    if(Test-Path $demo){Remove-Item $demo -Recurse -Force}
}
