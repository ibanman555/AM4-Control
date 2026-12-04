using namespace System.Windows.Automation
param([switch]$Inspect)
# Windows PowerShell 5.1. Only interact with the active FX panel of AM4-Edit.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
$inv = [Globalization.CultureInfo]::InvariantCulture
$aliases = @{
    Amp='AMP'; Chorus='CHO'; Compressor='CMP'; Delay='DLY'; Drive='DRV'
    Enhancer='ENH'; Filter='FIL'; Flanger='FLG'; Gate='GTE'; 'Graphic EQ'='GEQ'
    'Parametric EQ'='PEQ'; Phaser='PHR'; Pitch='PIT'; Reverb='REV'
    Rotary='ROT'; Tremolo='TRM'; Volume='VOL'; Wah='WAH'; Wahwah='WAH'; NAM='NAM'
}
function Read-BlockName([string]$label) {
    if ($label -match '^(?:<)?(?:Empty|No Effect|None)(?:>)?(?:\s*,.*)?$') { return '' }
    foreach ($alias in $aliases.GetEnumerator()) {
        if ($label -match ('(?i)(?<![A-Za-z])(' + [regex]::Escape($alias.Key) + '|' + $alias.Value + ')(?![A-Za-z])')) { return $alias.Value }
    }
    return $label
}
function Pattern($e,$id) {
    $p=$null
    if ($e.TryGetCurrentPattern($id,[ref]$p)) { return $p }
}
function Read-ControlCaption([string]$caption) {
    if ($caption -match '^(.+?):\s*(.+?)(?:,\s*Modifier\s+(?:Enabled|Disabled))?$') {
        return @{name=$Matches[1].Trim();value=$Matches[2].Trim()}
    }
}
$ampMap=Get-Content (Join-Path $PSScriptRoot 'amp-controls.json') -Raw | ConvertFrom-Json
function Step-EditorSelection($buttons, $anchor, $group, [int]$direction) {
    if (!$anchor -or $direction -notin -1,1) { return $false }
    $choices=@(foreach ($button in $buttons) {
        $c=$button.Current
        if (!$c.IsEnabled) { continue }
        $r=$c.BoundingRectangle
        # The section list crosses the left edge of FX Edit. Channel buttons
        # sit to its left, and scene buttons are above it in the preset panel.
        $matchesGroup=switch ($group) {
            'section' { $r.Top -ge $anchor.Bottom -and $r.Left -le $anchor.Left -and $r.Right -gt $anchor.Left }
            'channel' { $r.Top -ge $anchor.Bottom -and $r.Right -lt $anchor.Left -and $c.Name -cmatch '^[A-D]$' }
            'scene' { $r.Bottom -le $anchor.Top -and $c.Name -cmatch '^S[1-4]$' }
        }
        if (!$matchesGroup) { continue }
        $toggle=Pattern $button ([TogglePattern]::Pattern)
        $invoke=Pattern $button ([InvokePattern]::Pattern)
        if ($toggle -and $invoke) {
            [pscustomobject]@{top=$r.Top;left=$r.Left;name=$c.Name;active=($toggle.Current.ToggleState -eq [ToggleState]::On);invoke=$invoke}
        }
    })
    if ($group -eq 'section') { $choices=@($choices | Sort-Object top,left) }
    else { $choices=@($choices | Sort-Object name) }
    $selected=@($choices | Where-Object active)
    if ($choices.Count -lt 2 -or $selected.Count -ne 1) { return $false }
    $index=[array]::IndexOf($choices,$selected[0])
    $next=($index+$direction+$choices.Count)%$choices.Count
    $choices[$next].invoke.Invoke()
    return $true
}
function Switch-EditorTuner {
    if (!('AM4TunerMouse' -as [type])) { Add-Type -Path (Join-Path $PSScriptRoot 'TunerMouse.cs') }
    $edit=@(Get-Process -Name 'AM4-Edit','AM4 Edit','AM4-Editor','AM4-Edit-x64' -ErrorAction SilentlyContinue | Where-Object MainWindowHandle -ne 0)
    if ($edit.Count -ne 1) { return }
    $main=[AutomationElement]::FromHandle($edit[0].MainWindowHandle)
    $byProcess=New-Object PropertyCondition ([AutomationElement]::ProcessIdProperty,$edit[0].Id)
    $windows=@([AutomationElement]::RootElement.FindAll([TreeScope]::Children,$byProcess))
    $byWindow=New-Object PropertyCondition ([AutomationElement]::ControlTypeProperty,[ControlType]::Window)
    $windows+=@($main.FindAll([TreeScope]::Descendants,$byWindow))
    foreach ($w in $windows) {
        if ($w.Current.IsOffscreen -or $w.Current.Name -notmatch '^(?:(?:AM4|AM4-Edit)\s*[-: ]\s*)?Tuner(?:\s*[-:]\s*AM4-Edit)?$') { continue }
        $window=Pattern $w ([WindowPattern]::Pattern)
        if ($window) { $window.Close(); return }
    }
    # InvokePattern bypasses Edit's mouse handler. A client click at the
    # toolbar button goes through the overlay when it is open.
    $buttonType=New-Object PropertyCondition ([AutomationElement]::ControlTypeProperty,[ControlType]::Button)
    $buttonName=New-Object PropertyCondition ([AutomationElement]::NameProperty,'TUNER')
    $condition=New-Object AndCondition ($buttonType,$buttonName)
    $button=$main.FindFirst([TreeScope]::Descendants,$condition)
    $handle=$edit[0].MainWindowHandle
    if ($button -and !$button.Current.IsOffscreen -and !$button.Current.BoundingRectangle.IsEmpty) {
        $rect=$button.Current.BoundingRectangle
        $script:tunerAnchor=[AM4TunerMouse]::ClientPoint($handle,[int]($rect.Left+$rect.Width/2),[int]($rect.Top+$rect.Height/2))
        $script:tunerHandle=$handle
    }
    if ($script:tunerHandle -eq $handle -and $script:tunerAnchor) {
        [AM4TunerMouse]::Click($handle,$script:tunerAnchor,$edit[0].Id)
    }
}
# Bulk-fetch properties used during layout discovery in one UIA request.
$cache = [CacheRequest]::new()
$cache.Add([AutomationElement]::NameProperty)
$cache.Add([AutomationElement]::ControlTypeProperty)
$cache.Add([AutomationElement]::BoundingRectangleProperty)
$cache.Add([AutomationElement]::IsEnabledProperty)
$cache.Add([AutomationElement]::IsOffscreenProperty)
$cache.Add([AutomationElement]::LabeledByProperty)
function Snapshot {
    $proc = @(Get-Process -Name 'AM4-Edit','AM4 Edit','AM4-Editor','AM4-Edit-x64' -ErrorAction SilentlyContinue | Where-Object MainWindowHandle -ne 0)
    if ($proc.Count -ne 1) { throw 'Open AM4-Edit' }
    $root=[AutomationElement]::FromHandle($proc[0].MainWindowHandle)
    $cache.Push()
    try { $nodes=$root.FindAll([TreeScope]::Descendants,[Condition]::TrueCondition) }
    finally { $cache.Pop() }
    $script:presetElement=$null
    $script:modelElement=$null
    if ($Inspect) {
        foreach ($e in $nodes) {
            $c=$e.Cached
            if (!$c.IsOffscreen) {
                [Console]::WriteLine(('{0} | {1} | {2} | {3}' -f $c.ControlType.ProgrammaticName,$c.Name,$c.BoundingRectangle,(($e.GetSupportedPatterns() | ForEach-Object ProgrammaticName) -join ', ')))
            }
        }
        return
    }
    $tiles=@($null,$null,$null,$null)
    $names=@('','','','')
    $slotLabels=@('','','','')
    $sel=-1
    $ampPage=$false
    $model=$null
    $anchor=$null
    $typeLabel=$null
    $namedButtons=@()
    $preset=$null
    $gridRows=@()
    $knownModel=$n; $knownElement=$eull
    foreach ($e in $nodes) {
        $n=$e.Cached.Name
        if ($e.Cached.IsOffscreen) { continue }
        if ($e.Cached.ControlType -eq [ControlType]::Edit -and $n -cmatch '^([A-Z])([1-4]):$') {
            $script:presetElement=$e
            $preset=4*([int][char]$Matches[1]-65)+[int]$Matches[2]-1
        }
        if ($n -ceq 'TYPE' -and $e.Cached.ControlType -eq [ControlType]::Text) { $typeLabel=$e.Cached.BoundingRectangle }
        if ($n -and $e.Cached.ControlType -eq [ControlType]::Button) {
            $namedButtons+=$e
            if ($ampMap.PSObject.Properties[$n]) { $knownModel=$n; $knownElement=$e }
        }
        if ($n -eq 'Amp' -and $e.Cached.ControlType -eq [ControlType]::Button) {
            $tab=Pattern $e ([TogglePattern]::Pattern)
            if ($tab -and $tab.Current.ToggleState -eq [ToggleState]::On) { $ampPage=$true }
        }
        if ($n -eq 'FX Edit') { $anchor=$e.Cached.BoundingRectangle }
        if ($n -like 'Grid row 0 column *' -and $e.Cached.ControlType -eq [ControlType]::RadioButton) { $gridRows+=$e }
    }
    # The empty-slot picker has its own grid below the FX Edit tab.
    foreach ($e in $gridRows) {
        if (!$anchor -or $e.Cached.BoundingRectangle.Bottom -gt $anchor.Top) { continue }
        $n=$e.Cached.Name
        if ($n -notmatch '^Grid row 0 column ([0-3]):\s*(.*)$') { continue }
        $i=[int]$Matches[1];$label=$Matches[2].Trim()
        $p=Pattern $e ([SelectionItemPattern]::Pattern)
        if (!$p) { continue }
        $tiles[$i]=$e
        $slotLabels[$i]=$label
        $names[$i]=Read-BlockName $label
        if ($names[$i] -and $p.Current.IsSelected) { $sel=$i }
    }
    if ($typeLabel) {
        $candidate=$namedButtons | Where-Object {
            $r=$_.Cached.BoundingRectangle
            [math]::Abs($r.Left-$typeLabel.Left) -le 8 -and [math]::Abs($r.Top-$typeLabel.Bottom) -le 8
        } | Select-Object -First 1
        if ($candidate) { $model=$candidate.Cached.Name; $script:modelElement=$candidate }
    }
    if ($sel -ge 0 -and $names[$sel] -eq 'AMP' -and $knownModel -and (!$model -or !$ampMap.PSObject.Properties[$model])) { $model=$knownModel; $script:modelElement=$knownElement }
    $controls=@()
    if ($anchor -and $sel -ge 0) {
        foreach ($e in $nodes) {
            $c=$e.Cached
            if ($c.IsOffscreen -or !$c.IsEnabled) { continue }
            $r=$c.BoundingRectangle
            if ($r.IsEmpty -or $r.Top -lt $anchor.Bottom -or $r.Left -lt $anchor.Left) { continue }
            $n=([string]$c.Name).Trim()
            if ($c.LabeledBy -and $c.LabeledBy.Current.Name) { $n=$c.LabeledBy.Current.Name.Trim() }
            if (!$n) { continue }
            $range=Pattern $e ([RangeValuePattern]::Pattern)
            $toggle=Pattern $e ([TogglePattern]::Pattern)
            $vp=Pattern $e ([ValuePattern]::Pattern)
            $caption=Read-ControlCaption ([string]$c.Name)
            if ($caption -and $c.ControlType -eq [ControlType]::Slider -and (!$range -or $range.Current.IsReadOnly)) {
                $n=$caption.name; $val=$caption.value; $kind='knob'
            } elseif ($caption -and $c.ControlType -in [ControlType]::CheckBox,[ControlType]::ComboBox,[ControlType]::Button) {
                $n=$caption.name; $val=$caption.value
                $kind=if ($c.ControlType -eq [ControlType]::CheckBox) {'toggle'} else {'choice'}
            } elseif ($range -and !$range.Current.IsReadOnly) {
                $kind='range'; $val=$range.Current.Value.ToString('0.##',$inv)
                if ($vp -and $vp.Current.Value) { $val=$vp.Current.Value }
            } elseif ($toggle -and $c.ControlType -ne [ControlType]::TabItem) {
                $kind='toggle';$val=$toggle.Current.ToggleState.ToString()
            } elseif ($c.ControlType -eq [ControlType]::ComboBox) {
                $select=Pattern $e ([SelectionPattern]::Pattern)
                if (!$select) { continue }
                $chosen=@($select.Current.GetSelection())
                if (!$chosen.Count) { continue }
                $kind='choice'; $val=$chosen[0].Current.Name
            } elseif ($vp -and !$vp.Current.IsReadOnly -and $vp.Current.Value -match '^\s*(-?\d+(?:\.\d+)?)\s*$') {
                $kind='number';$val=$vp.Current.Value
            } else { continue }
            $name=($n -replace '[:,]\s*-?\d+(?:\.\d+)?(?:\s*\w+)?$','').Trim()
            $controls+= [pscustomobject]@{name=$name;value=$val;kind=$kind;min=$(if ($range) {$range.Current.Minimum});max=$(if ($range) {$range.Current.Maximum});id=($e.GetRuntimeId() -join '.');range=$range;toggle=$toggle;vp=$vp;element=$e;row=[math]::Round($r.Top/12);x=$r.Left;shared=[int]($name -in 'Level','Bypass')}
        }
    }
    $ordered=@($controls | Sort-Object shared,row,x)
    $seen=@{}; $ordered=@(foreach($ctl in $ordered){if(!$seen.ContainsKey($ctl.name)){ $seen[$ctl.name]=1; $ctl }})
    $identity=if ($sel -ge 0) { ($tiles[$sel].Cached.Name -split ': ',2)[1].Split(',')[0] }
    $ampPage=$ampPage -or $ordered.name -contains 'Gain' -or $ordered.name -contains 'Treble'
    $script:navButtons=$namedButtons
    $script:navAnchor=$anchor
    $script:editorRoot=$root
    $script:tiles=$tiles
    $script:items=$ordered
    $hint=if (!($tiles | Where-Object {$_})) {'No FX slots'} elseif (!$anchor) {'Open FX Edit'} elseif ($sel -lt 0) {'Select block'} elseif (!$ordered.Count) {'No controls'} else {''}
    return @{preset=$preset;ampPage=$ampPage;identity=$identity;model=$model;slots=$names;slotLabels=$slotLabels;selected=$sel;hint=$hint;params=@($ordered | Select-Object name,value,id,kind,min,max)}
}
# Fast path for numeric controls with the live "Name: value" UIA caption.
# Other control types use the full discovery path.
function Read-ActiveControl($cmd) {
    try {
        $s=$script:layout
        if (!$s -or $cmd.slot -ne $s.selected -or $cmd.preset -ne $s.preset -or
            $cmd.index -lt 0 -or $cmd.index -ge $s.params.Count -or
            $cmd.model -ne $s.model -or $cmd.identity -ne $s.identity) { return }
        $presetName=('{0}{1}:' -f [char](65+[int][math]::Floor($s.preset/4)),(1+$s.preset%4))
        if (!$script:presetElement -or $script:presetElement.Current.Name -cne $presetName) { return }
        $tile=$script:tiles[$cmd.slot]
        if ($tile.Current.IsOffscreen -or $tile.Current.Name -ne ("Grid row 0 column "+$cmd.slot+": "+$s.slotLabels[$cmd.slot]) -or
            !(Pattern $tile ([SelectionItemPattern]::Pattern)).Current.IsSelected) { return }
        if ($s.model -and (!$script:modelElement -or $script:modelElement.Current.IsOffscreen -or
            $script:modelElement.Current.Name -ne $s.model)) { return }
        $v=$script:items[$cmd.index]
        if ($v.id -ne $cmd.id -or $v.name -ne $cmd.name -or $v.kind -ne 'knob' -or
            !$v.element.Current.IsEnabled -or $v.element.Current.IsOffscreen) { return }
        $caption=Read-ControlCaption $v.element.Current.Name
        if (!$caption -or $caption.name -ne $v.name) { return }
        $s.params[$cmd.index].value=$caption.value
        return $s.Clone()
    } catch { return }
}
if ($Inspect) { Snapshot; exit }
while ($null -ne ($line=[Console]::ReadLine())) {
    try {
        $cmd=ConvertFrom-Json $line
        if ($cmd.op -in 'gainFeedback','exactCheck') {
            $layout=Read-ActiveControl $cmd
            $sample=if ($layout) { $layout.params[$cmd.index].value } else { $null }
            [Console]::WriteLine((ConvertTo-Json -InputObject @{gainSample=$sample} -Compress))
            continue
        }
        if ($cmd.op -eq 'tuner') { Switch-EditorTuner }
        $s=$null
        if ($cmd.op -in 'turn','peek') { $s=Read-ActiveControl $cmd }
        $fast=[bool]$s
        if (!$fast) { $s=Snapshot }
        if ($cmd.op -eq 'select' -and $cmd.slot -in 0,1,2,3 -and $script:tiles[$cmd.slot]) {
            (Pattern $script:tiles[$cmd.slot] ([SelectionItemPattern]::Pattern)).Select()
            $s=Snapshot
        } elseif ($cmd.op -eq 'navigate' -and $cmd.group -in 'scene','channel','section' -and $s.preset -eq $cmd.preset) {
            $sameBlock=$s.selected -ge 0 -and $s.selected -eq $cmd.slot -and $s.slots[$s.selected] -eq $cmd.block
            if (($cmd.group -eq 'scene' -or $sameBlock) -and (Step-EditorSelection $script:navButtons $script:navAnchor $cmd.group $cmd.direction)) {
                $s=Snapshot
                if ($cmd.group -eq 'section') { $s.sectionContext=$cmd.context }
            }
        } elseif ($cmd.op -eq 'turn' -and $s.preset -eq $cmd.preset -and $s.selected -eq $cmd.slot -and $cmd.index -ge 0 -and $cmd.index -lt $script:items.Count) {
            $v=$script:items[$cmd.index]
            if ($v.id -eq $cmd.id -and $v.name -eq $cmd.name -and $s.model -eq $cmd.model) {
                $ticks=[math]::Max(-127,[math]::Min(127,[int]$cmd.ticks))
                if ($s.identity -eq $cmd.identity) {
                    $s.turnIndex=$cmd.index
                    $s.turnTicks=$ticks
                }
            }
        }
        if (!$fast) { $script:layout=$s.Clone(); foreach ($key in 'turnTicks','turnIndex','sectionContext') { $script:layout.Remove($key) } }
        if ($cmd.op -eq 'turn') { $s.fastRead=$fast }
    } catch { $script:layout=$null; $s=@{slots=@('','','','');selected=-1;params=@();hint=$_.Exception.Message} }
    [Console]::WriteLine((ConvertTo-Json -InputObject $s -Depth 4 -Compress))
}
