$ErrorActionPreference='Stop'
$plugin=(Resolve-Path 'build\extracted\com.ibanman555.am4-control-direct-test.sdPlugin').Path
foreach ($script in @("$plugin\editor.ps1") + @(Get-ChildItem kit\*.ps1 | ForEach-Object FullName)) {
    $issues=$null
    [void][Management.Automation.Language.Parser]::ParseFile($script,[ref]$null,[ref]$issues)
    if ($issues) { throw ($issues | Out-String) }
}
$answer='{"op":"read"}' | powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "$plugin\editor.ps1" -OwnerPid $PID
if ($LASTEXITCODE -or ($answer | ConvertFrom-Json).hint -ne 'Open AM4-Edit') { throw "Worker smoke failure $answer" }
Write-Output 'PASS PowerShell 5.1 parser, UIA assembly loading, compiled helper, missing Edit response and worker EOF'
