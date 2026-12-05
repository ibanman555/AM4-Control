$ErrorActionPreference='Stop'
$helper=(Resolve-Path 'unpacked/com.ibanman555.am4-control-response-test.sdPlugin/editor.ps1').Path
$script:cmd=$null
# Load the packaged UIA helpers with stdin at EOF in this test process.
. $helper
function Pattern($e,$id) { return @{Current=@{IsSelected=$true}} }
$script:layout=@{preset=88;selected=1;identity='Amp 1A';model='Shiver Clean';slotLabels=@('','Amp 1A, Active');
 params=@(@{value='2.50'},@{value='3.70'})}
$script:presetElement=@{Current=@{Name='W1:'}}
$script:modelElement=@{Current=@{Name='Shiver Clean';IsOffscreen=$false}}
$script:tiles=@($null,@{Current=@{IsOffscreen=$false;Name='Grid row 0 column 1: Amp 1A, Active'}})
$script:items=@(
 @{id='a';name='Gain';kind='knob';element=@{Current=@{IsEnabled=$true;IsOffscreen=$false;Name='Gain: 5.15, Modifier Disabled'}}}
 @{id='b';name='Bass';kind='knob';element=@{Current=@{IsEnabled=$true;IsOffscreen=$false;Name='Bass: 7.42, Modifier Disabled'}}}
)
$view=@{slot=1;preset=88;identity='Amp 1A';model='Shiver Clean'}
$layout=Active-Layout $view
if (!$layout) { throw 'Visible layout not recognized' }
foreach($i in 0,1) {
 $item=$script:items[$i]
 $active=Read-ActiveControl @{index=$i;id=$item.id;name=$item.name} $layout
 if(!$active -or $active.params[$i].value -ne @('5.15','7.42')[$i]) {throw 'Missing numeric feedback'}
}
$script:presetElement.Current.Name='W2:'
if (Active-Layout $view) {throw 'Obsolete preset still active'}
Write-Host 'PASS packaged helper checks live captions and rejects obsolete preset'
