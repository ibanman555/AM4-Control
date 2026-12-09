[CmdletBinding()]
param([ValidateSet('Install','Status','Remove')][string]$Mode='Install')
$ErrorActionPreference='Stop'
$name='AM4 Control Router'
$base=Join-Path $env:LOCALAPPDATA 'AM4-Control\PersistentRouter'
$dest=Join-Path $base 'AM4-Bridge-SDPlus.exe'
$source=Join-Path $env:APPDATA 'Elgato\StreamDeck\Plugins\com.ibanman555.am4-control-response-test.sdPlugin\AM4-Bridge-SDPlus.exe'
$expected='b2012bf7530d3110d6216bc201e738be47999aae4513fb559ed5407b9ae1fb86'
$task=Get-ScheduledTask -TaskName $name -ErrorAction SilentlyContinue
if($Mode -eq 'Status'){
    if($task){$task | Select-Object TaskName,State; Get-ScheduledTaskInfo -TaskName $name | Select-Object LastRunTime,LastTaskResult}
    else{Write-Host 'Router task not installed.'}
    Get-Process -Name 'AM4-Bridge*' -ErrorAction SilentlyContinue | Select-Object Id,ProcessName,Path
    return
}
if($Mode -eq 'Remove'){
    if($task){Stop-ScheduledTask -TaskName $name -ErrorAction SilentlyContinue; Unregister-ScheduledTask -TaskName $name -Confirm:$false}
    # Only stop the installed persistent-router copy, never unrelated Bridge executables.
    Get-Process -Name 'AM4-Bridge-SDPlus' -ErrorAction SilentlyContinue | Where-Object {$_.Path -eq $dest} | ForEach-Object {if(!$_.HasExited){$_.Kill();[void]$_.WaitForExit(5000)}}
    Write-Host 'Router task removed. Restore physical AM4 MIDI ports in Edit before reverting to 0.2.48. Router files retained for rollback.'
    return
}
if(!(Test-Path -LiteralPath $source -PathType Leaf)){throw 'Install AM4 Control 0.2.51 first. The embedded Bridge was not found.'}
$manifest=Get-Content -LiteralPath (Join-Path (Split-Path -Parent $source) 'manifest.json') -Raw | ConvertFrom-Json
if($manifest.Version -ne '0.2.51.0'){throw 'Install AM4 Control 0.2.51 first.'}
$hash=(Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash.ToLowerInvariant()
if($hash -ne $expected){throw 'Unexpected Bridge binary. No startup changes made.'}
if($task){throw 'Router task already exists. Use -Mode Status to inspect, or -Mode Remove before reinstalling.'}
if(@(Get-Process -Name 'AM4-Bridge*' -ErrorAction SilentlyContinue).Count){throw 'Another Bridge is running. Press Back in 0.2.50, or close the standalone Bridge, and retry.'}
$startup=[Environment]::GetFolderPath('Startup')
$old=@(Get-ChildItem -LiteralPath $startup -File -ErrorAction SilentlyContinue | Where-Object {$_.Name -match 'AM4|Bridge'})
if($old.Count){Write-Warning ('Inspect and remove any old Bridge autostart shortcut before continuing: '+($old.Name -join ', '));throw 'Potential duplicate startup entry; no startup changes made.'}
New-Item -ItemType Directory -Path $base -Force | Out-Null
Copy-Item -LiteralPath $source -Destination $dest -Force
if((Get-FileHash -LiteralPath $dest -Algorithm SHA256).Hash.ToLowerInvariant() -ne $expected){throw 'Bridge copy failed verification.'}
# A hidden supervisor lives in the interactive user session, independent of Stream Deck.
$runner=Join-Path $base 'Run-Router.ps1'
@'
$ErrorActionPreference='Stop'
$log=Join-Path $PSScriptRoot 'Router.log'
function Log($s){Add-Content -LiteralPath $log -Value ('{0:o} {1}' -f (Get-Date),$s)}
$mutex=[Threading.Mutex]::new($false,'Local\AM4-Control-Managed-Bridge')
$locked=$false
try{
    try{$locked=$mutex.WaitOne(0)}catch [Threading.AbandonedMutexException]{$locked=$true}
    if(!$locked){throw 'Another managed Bridge is active.'}
    if(@(Get-Process -Name 'AM4-Bridge*' -ErrorAction SilentlyContinue).Count){throw 'Another Bridge is running; refusing duplicate.'}
    $info=New-Object Diagnostics.ProcessStartInfo
    $info.FileName=Join-Path $PSScriptRoot 'AM4-Bridge-SDPlus.exe'
    $info.Arguments='--streamdeck';$info.WorkingDirectory=$PSScriptRoot;$info.UseShellExecute=$false;$info.CreateNoWindow=$true
    $p=[Diagnostics.Process]::Start($info)
    try{Log "Started PID=$($p.Id)";$p.WaitForExit();Log "Exited code=$($p.ExitCode)";exit 1}finally{$p.Dispose()}
}catch{Log $_.Exception.Message;exit 1}finally{if($locked){$mutex.ReleaseMutex()};$mutex.Dispose()}
'@ | Set-Content -LiteralPath $runner -Encoding UTF8
$user=[Security.Principal.WindowsIdentity]::GetCurrent().Name
$ps=Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
$action=New-ScheduledTaskAction -Execute $ps -Argument ('-NoLogo -NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -File "'+$runner+'"') -WorkingDirectory $base
$trigger=New-ScheduledTaskTrigger -AtLogOn -User $user
$principal=New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited
$settings=New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -ExecutionTimeLimit ([TimeSpan]::Zero) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1)
Register-ScheduledTask -TaskName $name -Action $action -Trigger $trigger -Principal $principal -Settings $settings -Description 'AM4 Control persistent MIDI router for the current user.' | Out-Null
Start-ScheduledTask -TaskName $name
Write-Host 'Router task registered and start requested. Keep Edit MIDI In and Out on AM4 Control (A). Check the task and Bridge connection before use.'
