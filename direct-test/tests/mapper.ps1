$ErrorActionPreference='Stop'
. "$PSScriptRoot\..\build\mapper\Mapper.ps1" -TestOnly
if($families.Count -ne 19 -or !(Same-Direction '1.20 dB' '1.25 dB' '1.30 dB') -or (Same-Direction '1' '2' '0')){throw 'Mapper discovery smoke test failed'}
$s=@{preset=89;slots=@('AMP','','','');slotLabels=@('Amp 1A, Active','','','');selected=0;scene='S1';channel='A';identity='Amp 1A';section='Amp';model='Shiver Clean';params=@(@{name='Bypass';kind='toggle';value='Off';id='4.2';enabled=$true;cabSide=0})}
$p=$s.params[0]
if((CatalogKey $s $p) -cne 'AMP|Shiver Clean|Amp|Bypass|toggle|0'){throw 'Catalog key changed'}
$e=[pscustomobject]@{Current=@{IsEnabled=$true;IsOffscreen=$false;Name='Bypass'}}
$e | Add-Member ScriptMethod GetRuntimeId {return @(4,2)}
$script:items=@(@{id='4.2';element=$e;name='Bypass';kind='toggle';enabled=$true;toggle=@{Current=@{ToggleState='On'}}})
$cmd=@{id='4.2';name='Bypass';index=0}
$result=Read-ActiveControl $cmd $s
if(!$result -or $s.params[0].value -cne 'On'){throw 'Fast toggle read failed'}
$script:items[0].toggle.Current.ToggleState='Off'
if(!(Read-ActiveControl $cmd $s) -or $s.params[0].value -cne 'Off'){throw 'Reverse read failed'}
$e.Current.Name='Wrong target'
if(Read-ActiveControl $cmd $s){throw 'Wrong toggle accepted'}
$e.Current.Name='Bypass'
$script:items[0].id='stale'
if(Read-ActiveControl $cmd $s){throw 'Stale id accepted'}
$folder=Join-Path $env:TEMP ([guid]::NewGuid().ToString('N'))
try{
    $rootDir=$folder;$script:fw='test-only';$script:editVersion='stub'
    $counts=[pscustomobject]@{Text=''}
    function Note($text) {}
    Initialize-Checkpoint 'Full'
    Record ([ordered]@{key='one';status='unresolved'})
    Record ([ordered]@{key='one';status='verified'})
    Record ([ordered]@{key='two';status='failed'})
    Initialize-Checkpoint 'Resume'
    Export-Results
    $read=Get-Content "$folder\verified.json" -Raw | ConvertFrom-Json
    if($read.mappings.Count -ne 1 -or $read.mappings[0].key -ne 'one' -or $script:failed -ne 1){throw 'Verification filter failed'}
}finally{if(Test-Path $folder){Remove-Item -LiteralPath $folder -Recurse -Force}}
Write-Output 'PASS mapper runtime load, W2 Bypass live toggle, stale ID, checkpoints and filtered export with simulated UI Automation data'
