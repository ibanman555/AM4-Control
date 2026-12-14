using namespace System.Windows.Automation
param([int]$ParentId,[switch]$TestOnly,[switch]$Smoke,[switch]$FormTest)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[Console]::SetIn([IO.StreamReader]::new([Console]::OpenStandardInput(),[Text.Encoding]::UTF8))
. "$PSScriptRoot\editor.ps1" -Mapper -OwnerPid $ParentId
$rootDir=Join-Path $env:LOCALAPPDATA 'AM4-Control\ParameterMapper'
$utf8=New-Object Text.UTF8Encoding($false)
$families=[ordered]@{AMP='Amp';CHO='Chorus';CMP='Compressor';DLY='Delay';DRV='Drive';ENH='Enhancer';FIL='Filter';FLG='Flanger';GTE='Gate/Expander';GEQ='Graphic EQ';NAM='NAM';PEQ='Parametric EQ';PHR='Phaser';PIT='Pitch';REV='Reverb';ROT='Rotary';TRM='Tremolo/Panner';VOL='Volume/Pan';WAH='Wahwah'}
$script:running=$false;$script:stop=$false;$script:pause=$false
$script:rows=@{};$script:verified=0;$script:failed=0;$script:pending=0
function Rpc($op,$fields=@{}) {
    $fields.op=$op
    [Console]::WriteLine((ConvertTo-Json -InputObject $fields -Depth 8 -Compress));[Console]::Out.Flush()
    $line=[Console]::ReadLine()
    if(!$line){throw 'MIDI worker exited'}
    $response=ConvertFrom-Json -InputObject $line
    if(!$response.ok){throw $response.error}
    return $response
}
function Wait-UI([int]$ms=200) {
    $timer=[Diagnostics.Stopwatch]::StartNew()
    do { [System.Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 20 } while($timer.ElapsedMilliseconds -lt $ms)
}
function Note($text) {
    if($console.TextLength -gt 24000){$console.Clear()}
    $console.AppendText("$text`r`n");[System.Windows.Forms.Application]::DoEvents()
}
function Boundary {
    [System.Windows.Forms.Application]::DoEvents()
    while($script:pause -and !$script:stop){Wait-UI 80}
    if(!$ack.Checked){$script:stop=$true}
    if($script:stop){throw 'Stopped at a restoration boundary'}
}
function SlotIdentity($s){
    return (@($s.preset,$s.scene,$s.selected,$s.identity,$s.model,$s.channel,$s.section) -join '|')
}
function ParamKey($p){return "$($p.name)|$($p.kind)|$([int]$p.cabSide)"}
function CatalogKey($s,$p){return (@($s.slots[$s.selected],$s.model,$s.section,(ParamKey $p)) -join '|')}
function Read-Panel([switch]$Loose) {
    $s=Snapshot
    if((Is-Minimized) -or !$script:navAnchor -or $null -eq $s.preset -or $s.preset -ne $script:presetLock -or
       $script:editorRoot.Current.ProcessId -ne $script:editLock -or $s.scene -ne $script:sceneLock -or
       @($script:tiles | Where-Object {$_}).Count -ne 4){throw 'Edit, scene, preset or grid changed'}
    for($i=0;$i -lt 4;$i++){if($i -ne $script:slot -and $s.slots[$i]){throw 'Another block appeared in the scratch preset'}}
    if(!$Loose -and ($s.selected -ne $script:slot -or !$s.slots[$script:slot] -or $s.channel -cnotmatch '^[A-D]$' -or
        $s.identity -cnotmatch ('1'+$s.channel+'$') -or !$s.section)){throw 'Unconfirmed channel, selection or page'}
    return $s
}
function Read-Locked($ref) {
    $s=Read-Panel
    if((SlotIdentity $s) -cne (SlotIdentity $ref)){throw 'Target changed. Reload the disposable preset before continuing.'}
    return $s
}
function Find-Control($p) {
    $v=@($script:items | Where-Object { (ParamKey $_) -ceq (ParamKey $p) })
    if($v.Count -ne 1 -or !$v[0].element -or !$v[0].enabled -or !$v[0].element.Current.IsEnabled -or
        $v[0].element.Current.ProcessId -ne $script:editLock){throw 'Control missing, ambiguous or disabled'}
    return $v[0]
}
function Target-Message($op,$element,[int]$direction=0) {
    $c=$element.Current;$rect=$c.BoundingRectangle
    if($c.ProcessId -ne $script:editLock -or !$c.IsEnabled -or $c.IsOffscreen -or $rect.IsEmpty){throw 'Target unavailable'}
    $x=[int]($rect.Left+$rect.Width/2);$y=[int]($rect.Top+$rect.Height/2)
    $node=[System.Windows.Automation.AutomationElement]::FromPoint([System.Windows.Point]::new($x,$y))
    $id=($element.GetRuntimeId() -join '.')
    for($h=0;$h -lt 12 -and $node;$h++){
        if(($node.GetRuntimeId() -join '.') -ceq $id){
            [void](Rpc $op @{x=$x;y=$y;direction=$direction;pid=$script:editLock});return
        }
        $node=[System.Windows.Automation.TreeWalker]::RawViewWalker.GetParent($node)
    }
    throw 'Keep the target visible and unobstructed'
}
function Select-Item($e) {
    if($e.Current.ProcessId -ne $script:editLock -or !$e.Current.IsEnabled){throw 'Unconfirmed choice'}
    if($e.Current.IsOffscreen){
        $scroll=Pattern $e ([System.Windows.Automation.ScrollItemPattern]::Pattern)
        if(!$scroll){throw 'Offscreen item has no ScrollItem pattern'}
        $scroll.ScrollIntoView();Wait-UI 90
    }
    $selection=Pattern $e ([System.Windows.Automation.SelectionItemPattern]::Pattern);$invoke=Pattern $e ([System.Windows.Automation.InvokePattern]::Pattern)
    if($selection){$selection.Select()}elseif($invoke){$invoke.Invoke()}else{throw 'No supported selection pattern'}
}
# Reuse the mapper's process-scoped popup enumeration and peer identities.
function Popup-Rows {
    $condition=[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$script:editLock)
    foreach($win in [System.Windows.Automation.AutomationElement]::RootElement.FindAll([System.Windows.Automation.TreeScope]::Children,$condition)){
        foreach($e in $win.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition)){
            try{
                $c=$e.Current
                if($c.ControlType -in [System.Windows.Automation.ControlType]::ListItem,[System.Windows.Automation.ControlType]::MenuItem,[System.Windows.Automation.ControlType]::RadioButton,[System.Windows.Automation.ControlType]::DataItem,[System.Windows.Automation.ControlType]::Button -and $c.Name -and $c.IsEnabled){
                    [pscustomobject]@{id=($e.GetRuntimeId() -join '.');name=$c.Name;node=$e;kind=$c.ControlType}
                }
            }catch{}
        }
    }
}
function Get-Menu($target,[string]$current,[switch]$Block){
    $known=@{};foreach($r in Popup-Rows){$known[$r.id]=1}
    if($Block){Target-Message 'menu' $target}
    else{
        $expand=Pattern $target ([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
        $invoke=Pattern $target ([System.Windows.Automation.InvokePattern]::Pattern)
        if($expand){$expand.Expand()}elseif($invoke){$invoke.Invoke()}else{throw 'No selector pattern'}
    }
    Wait-UI 380
    $new=@(Popup-Rows | Where-Object {!$known.ContainsKey($_.id)})
    if($Block){
        $names=@($new | ForEach-Object name)
        if(@($families.Values | Where-Object {$_ -cin $names}).Count -lt 2){throw 'Unrecognized block menu'}
        return $new
    }
    $match=@($new | Where-Object {$_.name -ceq $current})
    if($match.Count -ne 1){throw 'Current choice was not unique in picker'}
    $walker=[System.Windows.Automation.TreeWalker]::ControlViewWalker
    $parentId=$walker.GetParent($match[0].node).GetRuntimeId() -join '.'
    return @($new | Where-Object {$_.kind -eq $match[0].kind -and ($walker.GetParent($_.node).GetRuntimeId() -join '.') -ceq $parentId})
}
function Choose-Row($menu,$name) {
    $rowsForName=@($menu | Where-Object {$_.name -ceq $name})
    if($rowsForName.Count -ne 1){throw "Missing or ambiguous menu entry '$name'"}
    Select-Item $rowsForName[0].node
    Wait-UI 480
}
function Section-Buttons {
    $a=$script:navAnchor;if(!$a){return}
    foreach($b in $script:navButtons){
        $c=$b.Current;$r=$c.BoundingRectangle
        if(!$c.IsEnabled -or $c.IsOffscreen -or $r.Top -lt $a.Bottom -or $r.Left -gt $a.Left -or $r.Right -le $a.Left){continue}
        if((Pattern $b ([System.Windows.Automation.TogglePattern]::Pattern)) -and (Pattern $b ([System.Windows.Automation.InvokePattern]::Pattern))){$b}
    }
}
function Select-Page($s,$page) {
    $now=Read-Panel
    if($now.identity -cne $s.identity -or $now.model -cne $s.model){throw 'Model changed during page selection'}
    if($now.section -cne $page){
        $tab=@(Section-Buttons | Where-Object {$_.Current.Name -ceq $page})
        if($tab.Count -ne 1){throw "Page unavailable $page"}
        (Pattern $tab[0] ([System.Windows.Automation.InvokePattern]::Pattern)).Invoke();Wait-UI
        $now=Read-Panel
    }
    if($now.section -cne $page -or $now.identity -cne $s.identity -or ($now.model -and $now.model -cne $s.model)){throw 'Page did not settle'}
    return $now
}
function Select-Family($name) {
    $s=Read-Panel -Loose
    if(!$s.slots[$script:slot]){
        # An empty slot may expose a second grid below FX Edit.
        Select-Item $script:tiles[$script:slot];Wait-UI 280
        $s=Read-Panel -Loose
        $picker=@(foreach($e in $script:editorRoot.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition)){
            $c=$e.Current
            if($c.IsOffscreen -or !$c.IsEnabled -or $c.BoundingRectangle.Top -lt $script:navAnchor.Bottom){continue}
            if($c.ControlType -eq [System.Windows.Automation.ControlType]::RadioButton -and $c.Name -match '^Grid row [0-9]+ column [0-9]+: *(.+)$'){
                $blockName=Read-BlockName $Matches[1]
                if($families.Contains($blockName)){[pscustomobject]@{name=$blockName;node=$e}}
            }
        })
        $pick=@($picker|Where-Object name -eq $name)
        if($picker.Count -ge 2 -and $pick.Count -eq 1){
            Select-Item $pick[0].node;Wait-UI 500
            $s=Read-Panel -Loose
            if($s.slots[$script:slot] -ne $name){throw 'Empty slot selection was not confirmed'}
        }
    }
    if($s.slots[$script:slot] -ne $name){
        $menu=@(Get-Menu $script:tiles[$script:slot] '' -Block)
        $script:menuNames=@($menu|ForEach-Object name)
        $label=$families[$name]
        if($label -cnotin $script:menuNames){
            if($s.slots[$script:slot]){Choose-Row $menu $families[$s.slots[$script:slot]]}
            throw "Family $label not found"
        }
        Choose-Row $menu $label
    }
    $s=Read-Panel -Loose
    if($s.slots[$script:slot] -ne $name){throw 'Block replacement did not settle'}
    if($s.selected -ne $script:slot){Select-Item $script:tiles[$script:slot];Wait-UI}
    return Read-Panel
}
function Set-Type($name) {
    $s=Read-Panel
    if($s.model -cne $name) {
        if(!$script:modelElement){throw 'Missing TYPE selector'}
        $menu=@(Get-Menu $script:modelElement $s.model)
        Choose-Row $menu $name
        $result=Read-Panel
        if($s.identity -cne $result.identity -or $result.model -cne $name){throw 'TYPE selection did not settle'}
        return $result
    }
    return $s
}
function List-Types($s) {
    if(!$script:modelElement -or !$s.model){return}
    $menu=@(Get-Menu $script:modelElement $s.model)
    $names=@($menu|ForEach-Object name)
    Choose-Row $menu $s.model
    return $names
}
function Read-Choices($v) {
    $el=$v.element
    $children=@($el.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition) | Where-Object {$_.Current.ControlType -eq [System.Windows.Automation.ControlType]::ListItem -and $_.Current.IsEnabled})
    if($children.Count){return @($children|ForEach-Object {$_.Current.Name})}
}
function Set-Step($v,$step,$restore=$null) {
    if($restore -and $v.value -ceq $restore.value){return}
    if($v.kind -eq 'toggle' -and $v.toggle){$v.toggle.Toggle();return}
    if($v.range -and !$v.range.Current.IsReadOnly){
        $r=$v.range.Current
        $goal=if($restore){$restore.raw}else{
            $delta=if($r.SmallChange -gt 0 -and $r.SmallChange -le ($r.Maximum-$r.Minimum)/10){$r.SmallChange}else{($r.Maximum-$r.Minimum)/1000}
            [math]::Max($r.Minimum,[math]::Min($r.Maximum,$r.Value+$step*$delta))
        }
        $v.range.SetValue($goal);return
    }
    if($v.kind -eq 'number' -and $v.vp -and !$v.vp.Current.IsReadOnly){
        $text=if($restore){$restore.value}else{([double]::Parse($v.value,$inv)+$step*0.01).ToString('0.##',$inv)}
        $v.vp.SetValue([string]$text);return
    }
    if($v.kind -eq 'choice'){
        $choices=@(Read-Choices $v)
        if($choices.Count){
            $at=[array]::IndexOf($choices,$v.value)
            if($at -lt 0){throw 'Unknown current enum value'}
            $next=if($restore){$restore.value}else{$choices[[math]::Max(0,[math]::Min($choices.Count-1,($at+$step)))]}
            $entry=@($v.element.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition) | Where-Object {$_.Current.ControlType -eq [System.Windows.Automation.ControlType]::ListItem -and $_.Current.Name -ceq $next})
            if($entry.Count -ne 1){throw 'No unique enum selection'}
            Select-Item $entry[0];return
        }
    }
    if($v.kind -in 'choice','knob'){Target-Message 'wheel' $v.element $step;return}
    throw 'No safe single step exposed by Edit'
}
function Digest($s) {
    $hash=[Security.Cryptography.SHA256]::Create()
    try{return ([BitConverter]::ToString($hash.ComputeHash($utf8.GetBytes($s)))).Replace('-','')}finally{$hash.Dispose()}
}
function Atomic($file,$text) {
    $tmp=$file+'.new'
    [IO.File]::WriteAllText($tmp,$text,$utf8)
    if([IO.File]::Exists($file)){[IO.File]::Replace($tmp,$file,($file+'.bak'));[IO.File]::Delete($file+'.bak')}else{[IO.File]::Move($tmp,$file)}
}
function Count-Row($r,[int]$delta) {
    switch($r.status){
        'verified' {$script:verified+=$delta}
        'failed' {$script:failed+=$delta}
        default {$script:pending+=$delta}
    }
}
function Record($r) {
    $id=Digest $r.key
    $file=Join-Path $script:checkpoint "$id.json"
    Atomic $file (ConvertTo-Json -InputObject $r -Depth 14 -Compress)
    if($script:rows[$id]){Count-Row $script:rows[$id] -1}
    $script:rows[$id]=$r;Count-Row $r 1
    $counts.Text="Verified $verified     Failed $failed     Unresolved or unavailable $pending"
}
function Gap($key,$reason){
    Note "$key   $reason"
    Record ([ordered]@{key="gap|$key";status='unresolved';firmware=$script:fw;editVersion=$script:editVersion;reason=$reason})
}
function Export-Results {
    $all=@($script:rows.Values|Sort-Object key)
    $valid=@($all|Where-Object status -eq 'verified')
    $export=[ordered]@{schema='AM4-review-1';firmware=$script:fw;editVersion=$script:editVersion;approval='pending';mappings=$valid}
    Atomic "$rootDir\verified.json" (ConvertTo-Json -InputObject $export -Depth 15)
    Atomic "$rootDir\results.json" (ConvertTo-Json -InputObject $all -Depth 15)
    $lines=@($all|Select-Object status,key,block,model,page,name,identifier,side,kind,channel,scene,value,min,max,units,conditional,expected,address,encoding,reason,firmware,editVersion,@{n='choices';e={$_.choices -join ' | '}}|ConvertTo-Csv -NoTypeInformation)
    Atomic "$rootDir\results.csv" ($lines -join "`r`n")
    $summary=@("AM4 Parameter Mapper 0.2.0   $script:fw   Edit $script:editVersion","Verified $verified   Failed $failed   Other $pending","Verification covers sampled directions with Edit and hardware readback. No deck is attached to this test.","Pending AM4 Control review. No mappings installed.","")
    $summary+=@($all|ForEach-Object {"$($_.status)   $($_.key)   $($_.address)   $($_.reason)"})
    Atomic "$rootDir\summary.txt" ($summary -join "`r`n")
    Note "Local reports written to $rootDir"
}
function Restore-Step($s,$p,$original,$step) {
    $check=Read-Locked $s;$v=Find-Control $p
    if($v.value -cne $original.value){
        Set-Step $v (-$step) $original;Wait-UI 410
        $check=Read-Locked $s;$v=Find-Control $p
    }
    if($v.value -cne $original.value){throw "Restoration failed for $($p.name)  $($original.value) vs $($v.value)"}
    if($null -ne $original.raw -and [math]::Abs([double]$v.range.Current.Value-$original.raw) -gt 0.000001){throw 'Raw value did not restore'}
}
function Probe($s,$p,$r,[int]$tryIndex) {
    $now=Read-Locked $s;$v=Find-Control $p
    $original=@{value=$v.value;raw=$null}
    if($v.range){$original.raw=$v.range.Current.Value}
    $r.value=$v.value;$r.identifier=$v.id;$r.choices=@(Read-Choices $v)
    $dir=if($v.value -match '^(On|True|Bypassed)$' -or ($v.range -and $v.range.Current.Value -ge $v.range.Current.Maximum)){-1}else{1}
    if($tryIndex -eq 2 -and $v.kind -ne 'toggle'){$dir=-$dir}
    $r.direction=$dir
    [void](Rpc 'start');Wait-UI 450
    $now=Read-Locked $s;$v=Find-Control $p
    if($v.value -cne $original.value -or $v.id -cne $r.identifier){throw 'Control changed before probe'}
    [void](Rpc 'change');$after=$null
    try{
        Set-Step $v $dir;Wait-UI 420
        $during=Read-Locked $s;$after=(Find-Control $p).value
        if($after -ceq $original.value){throw 'Edit did not move for this single step'}
        $r.alternate=$after
        $r.alternateLayout=@($during.params|Where-Object enabled|ForEach-Object {ParamKey $_})
        $r.alternatePages=@(Section-Buttons|ForEach-Object {$_.Current.Name})
    }finally{
        try{
            try{[void](Rpc 'undo')}finally{Restore-Step $s $p $original $dir}
        }catch{$script:unsafe=$true;throw}
    }
    Wait-UI 370
    $now=Read-Locked $s;$v=Find-Control $p
    if($v.value -cne $original.value){$script:unsafe=$true;throw 'Edit value shifted after restoration'}
    $allowWrite=!$script:stop -and !$r.conditional -and $ack.Checked
    $fields=@{key=(CatalogKey $now $p);before=$original.value;after=$after;direction=$dir;write=$allowWrite;
        layout=@($now.params|ForEach-Object {"$($_.name)#$([int]$_.cabSide)"})}
    $proof=$null;$r.probe=$null
    try{
        $proof=Rpc 'probe' $fields
        $r.probe=$proof;$r.expected=$proof.expected;$r.address=$proof.candidates -join ','
        if(!$proof.cmd){
            if($proof.candidates.Count -eq 1 -and $proof.expected -and $proof.expected -ne $proof.candidates[0]){
                $r.status='failed';$r.reason='A-B-A conflicts with existing address. Write inhibited.'
            }else{
                $r.status='unresolved'
                $r.reason=if(!$proof.candidates.Count){'No isolated hardware A-B-A'}elseif($proof.candidates.Count -gt 1){'Multiple candidate addresses'}else{'Candidate only. Missing exact command, layout or verified context.'}
            }
            return
        }
        $r.encoding=if($proof.cmd -match ' 7 1$'){'toggle 7'}elseif($proof.cmd -match ' 2 [01]$'){'packed float32 Boolean'}else{'relative 3/5 one detent'}
        Wait-UI 480
        $testState=Read-Locked $s;$directValue=(Find-Control $p).value
        $r.directValue=$directValue
        $r.response=Rpc 'confirm' @{value=$directValue}
        if($directValue -cne $original.value -and $r.response.verified -and
           ($directValue -ceq $after -or ($p.kind -in 'knob','number','range' -and (Same-Direction $original.value $after $directValue)))) {
            $r.status='verified';$r.reason='Edit step, restoration, independent command, same-direction Edit and physical display response'
        }else{$r.status='failed';$r.reason='Direct command did not match both Edit and hardware readback'}
    }catch{
        if(!$proof){$script:unsafe=$true}
        throw
    }finally{
        if(!$proof -or $proof.cmd){
            try {
                try{[void](Rpc 'undo')}finally{Restore-Step $s $p $original $dir}
                Wait-UI 410
                $r.restored=Rpc 'restored'
                if(!$r.restored.verified){throw 'Original hardware value was not confirmed after direct write'}
                $restoredState=Read-Locked $s
                if((Find-Control $p).value -cne $original.value){throw 'Late change after restore'}
            }catch{$script:unsafe=$true;throw}
        }
    }
}
function Same-Direction($a,$b,$c) {
    $values=@(foreach($n in @($a,$b,$c)){
        if($n -notmatch '^\s*([+-]?\d+(?:[.,]\d+)?)'){return $false}
        [double]::Parse($Matches[1].Replace(',','.'),$inv)
    })
    return (($values[1]-$values[0])*($values[2]-$values[0]) -gt 0)
}
function Scan-Parameter($s,$p,$condition='') {
    Boundary
    $key=(CatalogKey $s $p)+'|'+$s.channel+'|'+$s.scene+'|'+$condition
    $old=$script:rows[(Digest $key)]
    $caption.Text="$($s.slots[$s.selected])   $($s.model)   /   $($s.section)   /   $($p.name)   $condition"
    if($old -and $script:mode -in 'Resume','Retry' -and ($old.status -eq 'verified' -or ($script:mode -eq 'Resume' -and $old.status -eq 'disabled'))){return}
    if($script:mode -eq 'Retry' -and !$old){return}
    $r=[ordered]@{key=$key;status='unresolved';block=$s.slots[$s.selected];model=$s.model;page=$s.section;name=$p.name;identifier=$p.id;
       kind=$p.kind;side=$p.cabSide;channel=$s.channel;scene=$s.scene;value=$p.value;min=$p.min;max=$p.max;units=($p.value -replace '^[ +-]?[0-9.,]+\s*','');
       conditional=$condition;choices=@();firmware=$script:fw;editVersion=$script:editVersion;utc=[DateTime]::UtcNow.ToString('o')}
    $recipe=(Rpc 'lookup' @{key=(CatalogKey $s $p)}).entry
    $r.expected=$recipe.target;$r.catalogMin=$recipe.min;$r.catalogMax=$recipe.max
    $r.catalogUnit=$recipe.unit;$r.catalogChoices=$recipe.options
    if($script:mode -eq 'Validate' -and !$recipe){
        $r.reason='No eligible existing recipe. No write attempted.';Record $r;return
    }
    if(!$p.enabled){$r.status='disabled';$r.reason='Inactive in this context';Record $r;return}
    for($attempt=1;$attempt -le 2;$attempt++){
        $r.attempt=$attempt
        try{Probe $s $p $r $attempt}
        catch{$r.status='failed';$r.reason=$_.Exception.Message}
        Record $r
        if($script:unsafe){throw "STOPPED. $($r.reason). Discard the scratch edit without saving."}
        if($script:stop -or $r.status -eq 'verified' -or $r.probe.cmd -or $r.probe.candidates.Count){break}
        Wait-UI 330
    }
    Boundary
    if(!$condition -and $p.kind -in 'toggle','choice' -and $r.alternate -and $r.alternate -cne $r.value){
        $before=@($s.params | Where-Object enabled | ForEach-Object {ParamKey $_})
        $extra=@($r.alternateLayout | Where-Object {$_ -notin $before})
        $now=Read-Locked $s
        $oldPages=@(Section-Buttons|ForEach-Object {$_.Current.Name})
        $newPages=@($r.alternatePages|Where-Object {$_ -notin $oldPages})
        if(!$extra.Count -and !$newPages.Count -and $p.name -notmatch 'mode|stack|type|voicing'){return}
        $v=Find-Control $p;$original=@{value=$v.value}
        $cond="$($p.name)=$($r.alternate)"
        try{
            Set-Step $v $r.direction;Wait-UI 400
            $alt=Read-Locked $s
            if((Find-Control $p).value -cne $r.alternate){throw 'Conditional state did not match'}
            foreach($q in $alt.params){
                if(!$q.enabled -or (ParamKey $q) -eq (ParamKey $p)){continue}
                if((ParamKey $q) -in $extra -or $p.name -match 'mode|stack|type|voicing'){Scan-Parameter $alt $q $cond}
            }
            foreach($tab in $newPages){
                $panel=Select-Page $alt $tab
                foreach($q in $panel.params){Scan-Parameter $panel $q $cond}
            }
        }finally{
            try{
                if($newPages.Count){$now=Select-Page $alt $s.section}
                Restore-Step $s $p $original $r.direction
            }catch{$script:unsafe=$true;throw}
        }
    }
}
function Run-Model($s) {
    $pageList=New-Object Collections.ArrayList
    [void]$pageList.Add($s.section)
    for($pi=0;$pi -lt $pageList.Count -and $pi -lt 64;$pi++){
        Boundary
        $now=Select-Page $s $pageList[$pi]
        foreach($tab in Section-Buttons){if(!$pageList.Contains($tab.Current.Name)){[void]$pageList.Add($tab.Current.Name)}}
        if(!$now.params.Count){Gap (SlotIdentity $now) 'No accessible controls';continue}
        foreach($p in $now.params){
            try{Scan-Parameter $now $p}
            catch{if($script:stop -or $script:unsafe){throw};Gap ((CatalogKey $now $p)+'|conditional') $_.Exception.Message}
        }
    }
    if($pageList.Count -gt 64){Gap (SlotIdentity $s) 'More than 64 pages'}
    [void](Select-Page $s $s.section)
}
function Run-Family($name,$single) {
    $s=Select-Family $name
    $modelNames=@($s.model)
    $firstPage=$s.section
    if(!$single){
        $listed=@(List-Types $s)
        if($listed.Count){$modelNames=$listed}
        elseif(!$listed.Count){Gap "$name TYPE" 'No exposed type list. Scanning current view.'}
    }
    $modelNames=@($modelNames|Select-Object -Unique)
    if(!$modelNames.Count){$modelNames=@('')}
    $modelBar.Maximum=$modelNames.Count;$modelBar.Value=0
    Note "$name   $($modelNames.Count) accessible type entries"
    try{
        foreach($modelName in $modelNames) {
            Boundary
            try{
                $current=Set-Type $modelName
                if($current.slots[$script:slot] -cne $name){throw 'Block changed'}
                Run-Model $current
            }catch{
                if($script:stop -or $script:unsafe){throw}
                Gap "$name $modelName" $_.Exception.Message
                $now=Read-Panel
                if($now.slots[$script:slot] -cne $name){throw 'Unexpected family change'}
            }
            $modelBar.PerformStep()
        }
    }finally{
        if(!$script:unsafe -and $s.model){
            $original=Set-Type $s.model
            [void](Select-Page $original $firstPage)
        }
    }
}
function Initialize-Checkpoint($mode) {
    $script:rows=@{};$script:verified=0;$script:pending=0;$script:failed=0
    $bucket=Join-Path $rootDir (Digest "$script:fw|$script:editVersion|$script:presetLock|$script:sceneLock|$script:slot")
    [void][IO.Directory]::CreateDirectory($bucket)
    $pointer=Join-Path $bucket 'current.txt'
    if($mode -in 'Resume','Retry'){
        if(![IO.File]::Exists($pointer)){throw 'No scan to resume in this context'}
        $session=[IO.File]::ReadAllText($pointer)
        if($session -cnotmatch '^[0-9a-f]{32}$'){throw 'Invalid session key'}
    }else{
        $session=[guid]::NewGuid().ToString('N')
        Atomic $pointer $session
    }
    $script:checkpoint=Join-Path $bucket $session
    [void][IO.Directory]::CreateDirectory($script:checkpoint)
    if($mode -in 'Resume','Retry'){
        foreach($f in Get-ChildItem -LiteralPath $script:checkpoint -Filter '*.json'){
            $r=ConvertFrom-Json -InputObject ([IO.File]::ReadAllText($f.FullName))
            if((Digest $r.key) -ne $f.BaseName){throw 'Corrupt checkpoint. Choose a new scan.'}
            $script:rows[$f.BaseName]=$r;Count-Row $r 1
        }
        if(!$script:rows.Count){throw 'No matching checkpoints. Check the firmware, Edit version, slot, preset and scene.'}
    }
}
function Run-Scan($mode) {
    if($script:running){return}
    if(!$ack.Checked -or !$firmware.Text.Trim()){Note 'Confirm muted outputs and the disposable preset. Enter the AM4 firmware version.';return}
    $script:running=$true;$script:stop=$false;$script:pause=$false;$script:unsafe=$false
    $script:mode=$mode;$script:fw=$firmware.Text.Trim()
    $connected=$false;$startState=$null;$initialized=$false;$script:menuNames=@()
    try{
        $s=Snapshot
        if($null -eq $s.preset -or $s.scene -cnotmatch '^S[1-4]$' -or !$script:navAnchor -or (Is-Minimized)){throw 'Open AM4-Edit, show FX Edit and keep the window visible'}
        $occupied=@(0..3|Where-Object {$s.slots[$_]})
        if($occupied.Count -gt 1){throw 'Only a disposable preset with zero or one populated slot is allowed.'}
        $script:slot=if($occupied.Count){$occupied[0]}else{0}
        $script:sceneLock=$s.scene;$script:presetLock=$s.preset;$script:editLock=$script:editorRoot.Current.ProcessId
        $script:editVersion=(Get-Process -Id $script:editLock).MainModule.FileVersionInfo.ProductVersion
        if(!$script:editVersion){throw 'Cannot confirm Edit version'}
        $presetName=('{0}{1}' -f [char](65+[int][math]::Floor($s.preset/4)),(1+$s.preset%4))
        Note "Scratch $presetName   $($s.scene)   Edit $script:editVersion   AM4 $script:fw"
        if($occupied.Count -and $s.selected -ne $script:slot){
            Select-Item $script:tiles[$script:slot];Wait-UI
        }
        $startState=Read-Panel -Loose
        if(!$occupied.Count -and $mode -in 'Block','Type'){throw 'Selected scan requires a block.'}
        Initialize-Checkpoint $mode;$initialized=$true
        $opened=Rpc 'open' @{log=$diagnostics.Checked}
        $connected=$true;Note "Physical ports open. $($opened.count) eligible commands."
        $list=if($mode -in 'Block','Type'){@($startState.slots[$script:slot])}else{@($families.Keys)}
        $list=@($list);$overall.Maximum=$list.Count;$overall.Value=0
        foreach($name in $list){
            Boundary
            if($script:menuNames.Count -and $families[$name] -cnotin $script:menuNames){Gap "$name" 'Family unavailable in block menu';$overall.PerformStep();continue}
            try{Run-Family $name ($mode -eq 'Type')}
            catch{
                if($script:stop -or $script:unsafe){throw}
                Gap "$name" $_.Exception.Message
                $now=Read-Panel -Loose
                if(!$script:menuNames.Count -and $now.slots[$script:slot] -ne $name){throw 'Cannot identify the block menu. Stopped for safety.'}
            }
            $overall.PerformStep()
        }
        Note 'Reached the end of the accessible list. Review skipped controls and gaps.'
    }catch{Note $_.Exception.Message}
    finally{
        if($connected){
            try{
                if(!$script:unsafe -and $startState.slots[$script:slot]){
                    $restored=Select-Family $startState.slots[$script:slot]
                    if($startState.model){$restored=Set-Type $startState.model}
                    [void](Select-Page $restored $startState.section)
                }
            }catch{Note "Could not reselect initial layout. $($_.Exception.Message)"}
            try{[void](Rpc 'close')}catch{Note $_.Exception.Message}
        }
        if($initialized){try{Export-Results}catch{Note $_.Exception.Message}}
        $script:running=$false;$caption.Text='Idle. Reload the disposable preset without saving.'
        Note 'Do not save. Reload the original scratch preset to discard all block and type changes.'
    }
}
if($TestOnly){return}
[System.Windows.Forms.Application]::EnableVisualStyles()
[void][IO.Directory]::CreateDirectory($rootDir)
$form=[System.Windows.Forms.Form]::new();$form.Text='AM4 Parameter Mapper   |   Local development test'
$form.ClientSize=[System.Drawing.Size]::new(762,604);$form.StartPosition='CenterScreen'
$form.FormBorderStyle='FixedSingle';$form.MaximizeBox=$false
$form.Font=[System.Drawing.Font]::new('Segoe UI',10)
$form.BackColor=[System.Drawing.Color]::FromArgb(23,28,36);$form.ForeColor=[System.Drawing.Color]::White
function Place($control,$x,$y,$w,$h,$text=''){
    $control.SetBounds($x,$y,$w,$h);$control.Text=$text
    $form.Controls.Add($control);return $control
}
function ButtonAt($x,$y,$name,$click){
    $b=Place ([System.Windows.Forms.Button]::new()) $x $y 232 35 $name
    $b.FlatStyle='Flat';$b.BackColor=[System.Drawing.Color]::FromArgb(32,65,79)
    $b.Add_Click($click)
}
[void](Place ([System.Windows.Forms.Label]::new()) 20 14 715 26 'AM4   /   Parameter Mapper     0.2.0      |      Standalone Windows experiment')
$ack=Place ([System.Windows.Forms.CheckBox]::new()) 20 44 715 27 'I have muted all outputs and selected a disposable preset with zero or one block.'
[void](Place ([System.Windows.Forms.Label]::new()) 20 79 125 26 'AM4 firmware')
$firmware=Place ([System.Windows.Forms.TextBox]::new()) 150 76 160 29
$diagnostics=Place ([System.Windows.Forms.CheckBox]::new()) 345 74 385 29 'Capture MIDI locally (500 MB maximum)'
$diagnostics.Checked=$true
ButtonAt 20 114 'Start Full Automatic Scan' {Run-Scan 'Full'}
ButtonAt 265 114 'Scan Selected Block' {Run-Scan 'Block'}
ButtonAt 510 114 'Scan Selected Type' {Run-Scan 'Type'}
ButtonAt 20 158 'Validate Existing Mappings' {Run-Scan 'Validate'}
ButtonAt 265 158 'Retry Failed Parameters' {Run-Scan 'Retry'}
ButtonAt 510 158 'Stop and Restore' {$script:stop=$true;Note 'Stop requested. Finishing safe restoration.'}
ButtonAt 20 202 'Pause' {$script:pause=$true;Note 'Pause requested at the next safe boundary.'}
ButtonAt 265 202 'Resume' {if($script:running){$script:pause=$false}else{Run-Scan 'Resume'}}
ButtonAt 510 202 'Export Verified Mappings' {if(!$script:running -and $script:rows.Count){Export-Results}}
ButtonAt 20 246 'Open Reports' {Start-Process -FilePath (Join-Path $env:WINDIR 'explorer.exe') -ArgumentList ('"'+$rootDir+'"')}
[void](Place ([System.Windows.Forms.Label]::new()) 20 298 140 24 'All blocks')
$overall=Place ([System.Windows.Forms.ProgressBar]::new()) 159 298 582 19;$overall.Step=1
[void](Place ([System.Windows.Forms.Label]::new()) 20 326 140 24 'Current block')
$modelBar=Place ([System.Windows.Forms.ProgressBar]::new()) 159 326 582 19;$modelBar.Step=1
$caption=Place ([System.Windows.Forms.Label]::new()) 20 359 724 28 'Idle. Keep AM4-Edit visible beside this window.'
$counts=Place ([System.Windows.Forms.Label]::new()) 20 390 724 24 'Verified 0     Failed 0     Unresolved 0'
$console=Place ([System.Windows.Forms.TextBox]::new()) 20 420 722 163
$console.Multiline=$true;$console.ReadOnly=$true;$console.ScrollBars='Vertical'
$console.Height=163
$form.Add_FormClosing({param($sender,$ev)if($script:running){$ev.Cancel=$true;$script:stop=$true;Note 'Stopping. Close again after restoration.'}})
if($FormTest){$form.Dispose();return}
if($Smoke){
    if(@($form.Controls|Where-Object {$_ -is [System.Windows.Forms.Button]}).Count -ne 10){throw 'Incorrect action count'}
    $reply=Rpc 'lookup' @{key='AMP|Shiver Clean|Amp|Bypass|toggle|0'}
    if($reply.entry.target -ne '58/3'){throw 'Mapper did not resolve W2'}
    $form.Dispose()
    return
}
[void]$form.ShowDialog()
