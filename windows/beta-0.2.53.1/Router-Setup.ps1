# AM4 Control 0.2.53.1 beta - per-user setup, status, removal. No log files.
[CmdletBinding()]
param([ValidateSet('Install','Status','Remove')][string]$Mode='Install')
$ErrorActionPreference='Stop'
$name='AM4 Control Router'
$root=Join-Path $env:LOCALAPPDATA 'AM4-Control'
$base=Join-Path $root 'PersistentRouter'
$data=Join-Path $root 'Bridge-SDPlus'
$config=Join-Path $data 'ports.txt'
$legacy=Join-Path $root 'Bridge\ports.txt'
$dest=Join-Path $base 'AM4-Bridge-SDPlus.exe'
$runner=Join-Path $base 'Run-Router.ps1'
$installedSetup=Join-Path $base 'Router-Setup.ps1'
$marker=Join-Path $base 'beta-owner.txt'
$owner='AM4-Control-Router-Beta-0.2.53.1'
$expected='896c94a87c55058d429c4a3cac70dc2cdb494035cb16cd7e187e2d876bd46fa3'
$uninstall='HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\AM4ControlRouterBeta'
$ps=Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
function Tasks { @(Get-ScheduledTask -TaskName $name -ErrorAction SilentlyContinue) }
function Owned { (Test-Path -LiteralPath $marker -PathType Leaf) -and ((Get-Content -LiteralPath $marker -Raw).Trim() -eq $owner) }
function IsOwnedTask($t) {
    $actions=@($t.Actions)
    return ($t.TaskPath -eq '\' -and $actions.Count -eq 1 -and $actions[0].Execute -eq $ps -and $actions[0].Arguments.Contains(('"'+$runner+'"')))
}
function InstalledProcesses { @(Get-Process -Name 'AM4-Bridge-SDPlus' -ErrorAction SilentlyContinue | Where-Object {$_.Path -eq $dest}) }
function RemoveEmpty([string]$folder) { if((Test-Path -LiteralPath $folder -PathType Container) -and (@(Get-ChildItem -LiteralPath $folder -Force).Count -eq 0)){Remove-Item -LiteralPath $folder} }
function Status {
    $ts=@(Tasks)
    Write-Host ('Beta ownership marker: '+(Owned))
    if(Test-Path -LiteralPath $dest -PathType Leaf){Write-Host ('Bridge SHA-256 matches no-log beta: '+((Get-FileHash -LiteralPath $dest -Algorithm SHA256).Hash -eq $expected))}else{Write-Host 'Bridge executable not installed.'}
    if($ts.Count){$ts | Select-Object TaskName,TaskPath,State | Format-Table -AutoSize; $ts | Get-ScheduledTaskInfo | Select-Object LastRunTime,LastTaskResult | Format-List}else{Write-Host 'Startup task not installed.'}
    $procs=@(InstalledProcesses)
    if($procs.Count){$procs | Select-Object Id,ProcessName | Format-Table -AutoSize}else{Write-Host 'Installed Bridge is not running.'}
    Write-Host ('Port configuration present: '+(Test-Path -LiteralPath $config -PathType Leaf))
    $logs=@(Get-ChildItem -LiteralPath $data -Filter 'bridge-*.log' -File -ErrorAction SilentlyContinue)
    $logs+=@(Get-ChildItem -LiteralPath $base -Filter '*.log' -File -ErrorAction SilentlyContinue)
    $logs+=@(Get-ChildItem -LiteralPath $env:TEMP -Filter 'AM4-Latency-*.jsonl' -File -ErrorAction SilentlyContinue)
    foreach($old in @((Join-Path $root 'Persistent-Plugin.log'),(Join-Path $env:TEMP 'AM4-Response-Test.log'))){if(Test-Path -LiteralPath $old -PathType Leaf){$logs+=Get-Item -LiteralPath $old}}
    if($logs.Count){Write-Warning 'AM4 log files exist (may be from an earlier build). Compare sizes before and after testing:';$logs | Select-Object FullName,Length,LastWriteTime | Format-Table -AutoSize}else{Write-Host 'No AM4 diagnostic log files found at known locations.'}
}
if($Mode -eq 'Status'){Status;return}
if($Mode -eq 'Remove'){
    if(!(Owned)){throw 'No owned beta installation found. No task, process or file was changed.'}
    $ts=@(Tasks)
    if(@($ts | Where-Object {!(IsOwnedTask $_)}).Count){throw 'A same-named task is not owned by this installation. No changes made.'}
    Write-Host 'Before continuing: remove the AM4 Control plugin in Stream Deck, quit Stream Deck, restore Edit to AM4 MIDI In / AM4 MIDI Out, and close Edit.'
    if((Read-Host 'Type REMOVE to stop and completely remove this beta router') -cne 'REMOVE'){Write-Host 'Cancelled.';return}
    foreach($t in $ts){Stop-ScheduledTask -InputObject $t -ErrorAction SilentlyContinue;Unregister-ScheduledTask -InputObject $t -Confirm:$false}
    foreach($p in @(InstalledProcesses)){if(!$p.HasExited){$p.Kill();if(!$p.WaitForExit(5000)){throw 'Bridge did not stop. Retry removal after it exits.'}}}
    if(@(InstalledProcesses).Count -or @(Tasks).Count){throw 'Router still active or task still registered. Files retained; retry removal.'}
    Set-Location -LiteralPath $env:TEMP
    foreach($f in @($dest,$runner,$installedSetup,$config)){if(Test-Path -LiteralPath $f -PathType Leaf){Remove-Item -LiteralPath $f -Force}}
    if(Test-Path -LiteralPath $uninstall){$entry=Get-ItemProperty -LiteralPath $uninstall;if($entry.InstallLocation -eq $base){Remove-Item -LiteralPath $uninstall -Force}else{Write-Warning 'Unrelated uninstall registration retained.'}}
    Remove-Item -LiteralPath $marker -Force
    RemoveEmpty $data;RemoveEmpty $base;RemoveEmpty $root
    Write-Host 'Beta router removed: task, owned executable, launcher, settings and uninstall registration.'
    Write-Host 'Other AM4 files, old logs, unrelated MIDI endpoints and Stream Deck profiles were not deleted. See guide for optional loopback/profile removal.'
    return
}
# Install is intentionally fresh-only. Refuse to overwrite an existing installation or saved port IDs.
$source=Join-Path $PSScriptRoot 'AM4-Bridge-SDPlus.exe'
if(!(Test-Path -LiteralPath $source -PathType Leaf)){throw 'Extract the full beta ZIP, then run Install-Router.cmd from that folder.'}
if((Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash -ne $expected){throw 'Unexpected executable hash. No installation changes made.'}
if([Environment]::OSVersion.Version.Build -lt 22000){throw 'Windows 11 is required.'}
if(@(Tasks).Count -or (Test-Path -LiteralPath $base) -or (Test-Path -LiteralPath $data) -or (Test-Path -LiteralPath $legacy) -or (Test-Path -LiteralPath $uninstall)){throw 'Existing AM4 router/configuration found. This installer is for a fresh installation; do not overwrite the working router. See the guide.'}
if(@(Get-Process -Name 'AM4-Bridge*' -ErrorAction SilentlyContinue).Count){throw 'Another AM4 Bridge is running. Close it first.'}
if(@(Get-Process -Name 'AM4-Edit' -ErrorAction SilentlyContinue).Count){throw 'Close AM4-Edit before installing the router.'}
$old=@()
foreach($folder in @([Environment]::GetFolderPath('Startup'),[Environment]::GetFolderPath('CommonStartup'))){if($folder){$old+=@(Get-ChildItem -LiteralPath $folder -File -ErrorAction SilentlyContinue | Where-Object {$_.Name -match 'AM4.*(Bridge|Router)|(Bridge|Router).*AM4'})}}
if($old.Count){throw ('Inspect and remove old AM4 router startup shortcut(s) before continuing: '+($old.Name -join ', '))}
$svc=Get-Service -Name MidiSrv -ErrorAction SilentlyContinue
if(!$svc -or $svc.Status -ne 'Running'){throw 'Windows MIDI Services is not running. Install/enable the official MIDI tools and check the service and loopbacks first.'}
Write-Host 'Connect and power on the AM4. Create the persistent AM4 Control A/B loopback pair first.'
if((Read-Host 'Type INSTALL to configure the beta router') -cne 'INSTALL'){Write-Host 'Cancelled.';return}
# Built-in tests validate the modified executable on this Windows machine without connecting to MIDI hardware.
Write-Host 'Running Bridge self-test (no hardware writes)...'
$scratch=Join-Path $env:TEMP ('AM4-Beta-SelfTest-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch | Out-Null
$test=$null
try{
    $testInfo=New-Object Diagnostics.ProcessStartInfo
    $testInfo.FileName=$source;$testInfo.Arguments='--self-test';$testInfo.WorkingDirectory=$scratch
    $testInfo.UseShellExecute=$false;$testInfo.CreateNoWindow=$false
    $testInfo.EnvironmentVariables['TEMP']=$scratch;$testInfo.EnvironmentVariables['TMP']=$scratch
    $test=[Diagnostics.Process]::Start($testInfo)
    if(!$test.WaitForExit(60000)){$test.Kill();[void]$test.WaitForExit(5000);throw 'Bridge self-test timed out. No router installation changes made.'}
    if($test.ExitCode -ne 0){throw ('Bridge self-test failed with exit code '+$test.ExitCode+'. No router installation changes made.')}
    if(@(Get-ChildItem -LiteralPath $scratch -Filter '*.log' -File -Recurse).Count){throw 'Bridge self-test unexpectedly created a log file. No router installation changes made.'}
}finally{if($test){$test.Dispose()};Remove-Item -LiteralPath $scratch -Recurse -Force}
Write-Host 'Bridge self-test passed.'
New-Item -ItemType Directory -Path $base -Force | Out-Null
Set-Content -LiteralPath $marker -Value $owner -Encoding ASCII
Copy-Item -LiteralPath $source -Destination $dest
Copy-Item -LiteralPath $PSCommandPath -Destination $installedSetup
if((Get-FileHash -LiteralPath $dest -Algorithm SHA256).Hash -ne $expected){throw 'Installed executable failed verification. Run Uninstall-Router.cmd to clean up.'}
@'
$ErrorActionPreference='Stop'
$mutex=[Threading.Mutex]::new($false,'Local\AM4-Control-Managed-Bridge')
$locked=$false
try{
    try{$locked=$mutex.WaitOne(0)}catch [Threading.AbandonedMutexException]{$locked=$true}
    if(!$locked){exit 1}
    if(@(Get-Process -Name 'AM4-Bridge*' -ErrorAction SilentlyContinue).Count){exit 1}
    $config=Join-Path $env:LOCALAPPDATA 'AM4-Control\Bridge-SDPlus\ports.txt'
    if(!(Test-Path -LiteralPath $config -PathType Leaf)){exit 1}
    $ids=@(Get-Content -LiteralPath $config)
    if($ids.Count -ne 4 -or @($ids|Where-Object {[string]::IsNullOrWhiteSpace($_)}).Count){exit 1}
    $info=New-Object Diagnostics.ProcessStartInfo
    $info.FileName=Join-Path $PSScriptRoot 'AM4-Bridge-SDPlus.exe'
    $info.Arguments='--streamdeck';$info.WorkingDirectory=$PSScriptRoot;$info.UseShellExecute=$false;$info.CreateNoWindow=$true
    $p=[Diagnostics.Process]::Start($info)
    try{$p.WaitForExit();exit 1}finally{$p.Dispose()}
}catch{exit 1}finally{if($locked){$mutex.ReleaseMutex()};$mutex.Dispose()}
'@ | Set-Content -LiteralPath $runner -Encoding UTF8
try{
    New-Item -Path $uninstall -Force | Out-Null
    $command='"'+$ps+'" -NoProfile -ExecutionPolicy Bypass -File "'+$installedSetup+'" -Mode Remove'
    foreach($kv in (@{DisplayName='AM4 Control Router (Windows beta)';DisplayVersion='0.2.53.1';Publisher='AM4 Control';InstallLocation=$base;UninstallString=$command;DisplayIcon=$dest}).GetEnumerator()) {New-ItemProperty -LiteralPath $uninstall -Name $kv.Key -Value $kv.Value -PropertyType String -Force | Out-Null}
    New-ItemProperty -LiteralPath $uninstall -Name NoModify -Value 1 -PropertyType DWord -Force | Out-Null
    New-ItemProperty -LiteralPath $uninstall -Name NoRepair -Value 1 -PropertyType DWord -Force | Out-Null
    Write-Host 'A separate Bridge setup console will open. Select the four ports in this exact order:'
    Write-Host 'AM4 MIDI In, AM4 MIDI Out, AM4 Control (B) input, AM4 Control (B) output.'
    Write-Host 'If each prompt offers the correct default in brackets, press Enter. Otherwise type its port number.'
    Write-Host 'When Connected appears, press Ctrl+C IN THAT BRIDGE WINDOW to finish configuration.'
    $setup=Start-Process -FilePath $dest -ArgumentList @('--setup','--streamdeck') -WorkingDirectory $base -Wait -PassThru
    if($setup.ExitCode -ne 0){throw ('Bridge setup returned exit code '+$setup.ExitCode+'.')}
    if(!(Test-Path -LiteralPath $config -PathType Leaf)){throw 'Port configuration was not saved.'}
    $ids=@(Get-Content -LiteralPath $config)
    if($ids.Count -ne 4 -or @($ids|Where-Object {[string]::IsNullOrWhiteSpace($_)}).Count -or $ids[0] -match 'MIDIU_LOOP_' -or $ids[1] -match 'MIDIU_LOOP_' -or $ids[2] -notmatch 'MIDIU_LOOP_B_' -or $ids[3] -notmatch 'MIDIU_LOOP_B_'){throw 'Port configuration does not match physical hardware and loopback side B. Verify the four ports.'}
    $hwIn=[regex]::Match($ids[0],'(?i)MIDIU_KSA_(.+?)_0_(\d+)#');$hwOut=[regex]::Match($ids[1],'(?i)MIDIU_KSA_(.+?)_1_(\d+)#')
    if(!$hwIn.Success -or !$hwOut.Success -or $hwIn.Groups[1].Value -ne $hwOut.Groups[1].Value -or $hwIn.Groups[2].Value -ne $hwOut.Groups[2].Value){throw 'Hardware input/output must be the same Windows MIDI Services KSA device; choose the actual AM4 MIDI In and AM4 MIDI Out.'}
    $bIn=[regex]::Match($ids[2],'(?i)MIDIU_LOOP_B_([0-9a-f]+)');$bOut=[regex]::Match($ids[3],'(?i)MIDIU_LOOP_B_([0-9a-f]+)')
    if(!$bIn.Success -or !$bOut.Success -or $bIn.Groups[1].Value -ne $bOut.Groups[1].Value){throw 'Editor input/output do not match the same loopback B endpoint.'}
    if(@(Get-Process -Name 'AM4-Bridge*' -ErrorAction SilentlyContinue).Count){throw 'A Bridge is still running. Close its window and remove this partial installation before retrying.'}
    $user=[Security.Principal.WindowsIdentity]::GetCurrent().Name
    $action=New-ScheduledTaskAction -Execute $ps -Argument ('-NoLogo -NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -File "'+$runner+'"') -WorkingDirectory $base
    $trigger=New-ScheduledTaskTrigger -AtLogOn -User $user
    $principal=New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited
    $settings=New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -ExecutionTimeLimit ([TimeSpan]::Zero) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1)
    Register-ScheduledTask -TaskName $name -TaskPath '\' -Action $action -Trigger $trigger -Principal $principal -Settings $settings -Description 'AM4 Control Windows beta persistent no-file-log router.' | Out-Null
    Start-ScheduledTask -TaskName $name -TaskPath '\'
    Start-Sleep -Seconds 3
    Status
    if(!@(InstalledProcesses).Count){Write-Warning 'Startup task registered, but Bridge process not yet confirmed. Use Router-Status.cmd and troubleshooting in the guide.'}else{Write-Host 'Router process is running. Configure Edit side A and install the plugin next.'}
}catch{Write-Warning 'Setup did not finish. Use Uninstall-Router.cmd to remove the owned partial installation before retrying.';throw}
