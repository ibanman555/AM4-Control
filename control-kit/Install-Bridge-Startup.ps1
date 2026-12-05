$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot 'AM4-Bridge-SDPlus.exe'
if (!(Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'Extract the entire ZIP to a permanent folder first.' }
$startup = [Environment]::GetFolderPath('Startup')
$link = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path $startup 'AM4 Control Bridge.lnk'))
$link.TargetPath = $exe
$link.Arguments = '--streamdeck'
$link.WorkingDirectory = $PSScriptRoot
$link.WindowStyle = 7
$link.Description = 'Start the AM4 Control loopback Bridge at Windows sign-in'
$link.Save()
Write-Host 'AM4 Control Bridge startup enabled for this Windows user.'
$running = @(Get-Process -Name 'AM4-Bridge*' -ErrorAction SilentlyContinue)
if ($running.Count -eq 0) {
    Start-Process -FilePath $exe -ArgumentList '--streamdeck' -WorkingDirectory $PSScriptRoot -WindowStyle Minimized
    Write-Host 'Bridge started.'
} else { Write-Host 'A Bridge is already running. The startup shortcut takes effect at next sign-in.' }
