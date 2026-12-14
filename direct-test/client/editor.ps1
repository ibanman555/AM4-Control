using namespace System.Windows.Automation
param([switch]$Inspect,[switch]$Mapper,[int]$OwnerPid=0)
# Windows PowerShell 5.1. Only interact with the active FX panel of AM4-Edit.
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
$boot=[Diagnostics.Stopwatch]::StartNew()
function Report-Stage($name) {
    if (!$Mapper -and !$Inspect) {
        [Console]::WriteLine((ConvertTo-Json -Compress -InputObject @{stage=$name;pid=$PID;elapsedMs=$boot.Elapsed.TotalMilliseconds}))
        [Console]::Out.Flush()
    }
}
Report-Stage 'script'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Report-Stage 'uia'
Add-Type -Path (Join-Path $PSScriptRoot 'AM4.Editor.dll')
if ($OwnerPid -gt 0) { [AM4TunerMouse]::WatchOwner($OwnerPid) }
Report-Stage 'helper'
function Is-Minimized {
    return ($script:editHandle -and [AM4TunerMouse]::IsIconic($script:editHandle))
}
function Hidden($element) {
    return ($element.Current.IsOffscreen -and !(Is-Minimized))
}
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
Report-Stage 'catalog'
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
    # Stop at the first/last section, channel or scene. Never wrap.
    if ($index -lt 0) { return $false }
    $next=$index+$direction
    if ($next -lt 0 -or $next -ge $choices.Count) { return $false }
    $choices[$next].invoke.Invoke()
    return $true
}
function Switch-EditorTuner {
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
# SAVE is a named toolbar button with InvokePattern in AM4-Edit.
# Never confirm a subsequent dialog or fall back to global keystrokes.
function Invoke-EditorSave {
    $edit=@(Get-Process -Name 'AM4-Edit','AM4 Edit','AM4-Editor','AM4-Edit-x64' -ErrorAction SilentlyContinue | Where-Object MainWindowHandle -ne 0)
    if ($edit.Count -ne 1) { throw 'Open AM4-Edit' }
    $main=[AutomationElement]::FromHandle($edit[0].MainWindowHandle)
    if (!$main.Current.IsEnabled -or $main.Current.IsOffscreen) { throw 'AM4-Edit is not available for Save' }
    $buttonType=New-Object PropertyCondition ([AutomationElement]::ControlTypeProperty,[ControlType]::Button)
    $buttonName=New-Object PropertyCondition ([AutomationElement]::NameProperty,'SAVE')
    $condition=New-Object AndCondition ($buttonType,$buttonName)
    $buttons=@($main.FindAll([TreeScope]::Descendants,$condition) | Where-Object { $_.Current.IsEnabled -and !$_.Current.IsOffscreen -and !$_.Current.BoundingRectangle.IsEmpty })
    if ($buttons.Count -ne 1) { throw 'AM4-Edit SAVE button unavailable or ambiguous' }
    $invoke=Pattern $buttons[0] ([InvokePattern]::Pattern)
    if (!$invoke) { throw 'AM4-Edit SAVE button does not support Invoke' }
    $invoke.Invoke()
}
# Bulk-fetch properties used during layout discovery in one UIA request.
$cache = [CacheRequest]::new()
$cache.Add([AutomationElement]::NameProperty)
$cache.Add([AutomationElement]::ControlTypeProperty)
$cache.Add([AutomationElement]::BoundingRectangleProperty)
$cache.Add([AutomationElement]::IsEnabledProperty)
$cache.Add([AutomationElement]::IsOffscreenProperty)
$cache.Add([AutomationElement]::LabeledByProperty)
$script:slotCache=@{}
function Slot-Key($item) {
    return (ConvertTo-Json -InputObject @($item.name,$item.cabSide) -Compress)
}
function Merge-ParameterSlots($fresh,$panelKey) {
    $result=@($fresh)
    $prior=@()
    if ($panelKey -and $script:slotCache.ContainsKey($panelKey)) { $prior=@($script:slotCache[$panelKey]) }
    if ($prior.Count) {
        $current=@{}; foreach ($item in $fresh) { $current[(Slot-Key $item)]=$item }
        $old=@{}; foreach ($item in $prior) { $old[(Slot-Key $item)]=$item }
        $added=@($fresh | Where-Object { !$old.ContainsKey((Slot-Key $_)) })
        $removed=@($prior | Where-Object { !$current.ContainsKey((Slot-Key $_)) })
        if (!$added.Count -or !$removed.Count) {
            $result=@(foreach ($item in $prior) {
                $key=Slot-Key $item
                if ($current.ContainsKey($key)) { $current[$key] }
                else {
                    [pscustomobject]@{name=$item.name;value=$item.value;id=$item.id;kind=$item.kind;min=$item.min;max=$item.max;cabSide=$item.cabSide;enabled=$false;element=$null}
                }
            })
            $result+=@($added)
        }
    }
    if ($panelKey) {
        if ($script:slotCache.Count -ge 128 -and !$script:slotCache.ContainsKey($panelKey)) { $script:slotCache.Clear() }
        $script:slotCache[$panelKey]=@($result | Select-Object name,value,id,kind,min,max,cabSide,enabled)
    }
    return $result
}
function Snapshot($Ahead=$null) {
    # Only the optional idle pass is interruptible. Stage all live peers in
    # locals until discovery completes, so a cancelled scan cannot mix layouts.
    if ($Ahead -and $Ahead.IsCompleted) { return @{yielded=$true} }
    $proc = @(Get-Process -Name 'AM4-Edit','AM4 Edit','AM4-Editor','AM4-Edit-x64' -ErrorAction SilentlyContinue | Where-Object MainWindowHandle -ne 0)
    if ($proc.Count -ne 1) { throw 'Open AM4-Edit' }
    $editHandle=$proc[0].MainWindowHandle
    $root=[AutomationElement]::FromHandle($editHandle)
    if ($Ahead -and $Ahead.IsCompleted) { return @{yielded=$true} }
    $cache.Push()
    try { $nodes=$root.FindAll([TreeScope]::Descendants,[Condition]::TrueCondition) }
    finally { $cache.Pop() }
    if ($Ahead -and $Ahead.IsCompleted) { return @{yielded=$true} }
    $presetElement=$null
    $modelElement=$null
    $typeElement=$null
    $typeCandidates=@()
    $typeLabelElement=$null
    if ($Inspect) {
        foreach ($e in $nodes) {
            if ($Ahead -and $Ahead.IsCompleted) { return @{yielded=$true} }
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
    $ampSection=$null
    $model=$null
    $anchor=$null
    $typeLabel=$null
    $namedButtons=@()
    $preset=$null
    $gridRows=@()
    $knownModel=$null; $knownElement=$null
    foreach ($e in $nodes) {
        if ($Ahead -and $Ahead.IsCompleted) { return @{yielded=$true} }
        $n=$e.Cached.Name
        if ($e.Cached.IsOffscreen) { continue }
        if ($e.Cached.ControlType -eq [ControlType]::Edit -and $n -cmatch '^([A-Z])([1-4]):$') {
            $presetElement=$e
            $preset=4*([int][char]$Matches[1]-65)+[int]$Matches[2]-1
        }
        if ($n -ceq 'TYPE' -and $e.Cached.ControlType -eq [ControlType]::Text) { $typeLabel=$e.Cached.BoundingRectangle; $typeLabelElement=$e }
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
        if ($Ahead -and $Ahead.IsCompleted) { return @{yielded=$true} }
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
    $typeDiagnostic='TYPE label missing'
    if ($typeLabel -and !$typeLabel.IsEmpty) {
        if ($Ahead -and $Ahead.IsCompleted) { return @{yielded=$true} }
        # Pair the label with the model button immediately below it. UIA bounds
        # can differ by DPI and by the editor's window size.
        $candidates=@($namedButtons | Where-Object {
            $r=$_.Cached.BoundingRectangle
            !$r.IsEmpty -and $r.Width -ge $typeLabel.Width*0.8 -and
            [math]::Abs($r.Left-$typeLabel.Left) -le [math]::Max(12,$typeLabel.Height) -and
            [math]::Abs($r.Top-$typeLabel.Bottom) -le [math]::Max(12,$typeLabel.Height*0.65) -and
            (!$anchor -or $r.Right -lt $anchor.Left)
        } | Sort-Object { [math]::Abs($_.Cached.BoundingRectangle.Top-$typeLabel.Bottom)+[math]::Abs($_.Cached.BoundingRectangle.Left-$typeLabel.Left) })
        $typeDiagnostic='TYPE model button missing'
        if ($candidates.Count -eq 1) {
            $candidate=$candidates[0]
            $model=$candidate.Cached.Name; $modelElement=$candidate
            $cr=$candidate.Cached.BoundingRectangle
            # The model button may acquire a new runtime ID after a model change.
            # Discover its small focusable Custom ancestor on each fresh read.
            $containers=@(foreach ($node in $nodes) {
                $c=$node.Cached; $r=$c.BoundingRectangle
                if ($c.ControlType -eq [ControlType]::Custom -and !$c.IsOffscreen -and $c.IsEnabled -and !$r.IsEmpty -and
                    [math]::Abs($r.Left-$typeLabel.Left) -le [math]::Max(12,$typeLabel.Height) -and
                    [math]::Abs($r.Top-$typeLabel.Top) -le [math]::Max(12,$typeLabel.Height) -and
                    $r.Right -ge ($cr.Right-12) -and $r.Bottom -ge ($cr.Bottom-12) -and
                    $r.Width -le ($cr.Width+24) -and $r.Height -le ($cr.Bottom-$typeLabel.Top+24)) { $node }
            })
            # Nested UIA Custom peers can describe the SAME physical TYPE
            # selector. Keep them all, but require a shared header hit area.
            $header=Get-TypeHeader $containers $typeLabel $cr
            if (!$candidate.Cached.IsEnabled) { $typeDiagnostic='TYPE button disabled' }
            elseif ($header) {
                $typeCandidates=@($containers)
                # A unique structural ancestor helps distinguish peers, but
                # the model button can expose Invoke without it.
                try {
                    $parent=$candidate
                    for ($depth=0;$depth -lt 5;$depth++) {
                        $parent=[TreeWalker]::RawViewWalker.GetParent($parent)
                        if (!$parent) { break }
                        $id=$parent.GetRuntimeId() -join '.'
                        if (@($containers | Where-Object { ($_.GetRuntimeId() -join '.') -eq $id }).Count -eq 1) { $typeElement=$parent;break }
                    }
                } catch { }
                if (!$typeElement -and $containers.Count -eq 1) { $typeElement=$containers[0] }
                $typeDiagnostic='ready: shared TYPE header ('+$containers.Count+')'
            } else { $typeDiagnostic='TYPE header not resolved ('+$containers.Count+')' }
        } elseif ($candidates.Count -gt 1) { $typeDiagnostic='TYPE model button ambiguous ('+$candidates.Count+')' }
    }
    if ($sel -ge 0 -and $names[$sel] -eq 'AMP' -and $knownModel -and (!$model -or !$ampMap.PSObject.Properties[$model])) { $model=$knownModel; $modelElement=$knownElement }
    $controls=@()
    $pitchLabels=@()
    if ($sel -ge 0 -and $names[$sel] -eq 'PIT' -and $anchor) {
        $pitchLabels=@(foreach ($node in $nodes) {
            $c=$node.Cached; $r=$c.BoundingRectangle
            if (!$c.IsOffscreen -and $c.ControlType -eq [ControlType]::Text -and
                $c.Name -match '^(?:Tempo [1-4]|Key|Scale|Pitch Tracking)$' -and
                !$r.IsEmpty -and $r.Top -ge $anchor.Bottom -and $r.Left -ge $anchor.Left) {
                [pscustomobject]@{name=$c.Name;rect=$r}
            }
        })
    }
    if ($anchor -and $sel -ge 0) {
        foreach ($e in $nodes) {
            if ($Ahead -and $Ahead.IsCompleted) { return @{yielded=$true} }
            $c=$e.Cached
            if ($c.IsOffscreen) { continue }
            # Disabled controls still occupy their original parameter slots.
            try {
            $r=$c.BoundingRectangle
            if ($r.IsEmpty -or $r.Top -lt $anchor.Bottom -or $r.Left -lt $anchor.Left) { continue }
            $n=([string]$c.Name).Trim()
            if ($c.LabeledBy -and $c.LabeledBy.Current.Name) { $n=$c.LabeledBy.Current.Name.Trim() }
            if (!$n -and $names[$sel] -ne 'PIT') { continue }
            $range=Pattern $e ([RangeValuePattern]::Pattern)
            $toggle=Pattern $e ([TogglePattern]::Pattern)
            $vp=Pattern $e ([ValuePattern]::Pattern)
            $caption=Read-ControlCaption ([string]$c.Name)
            $pitchChoice=$null
            if ($names[$sel] -eq 'PIT' -and !$caption -and
                $c.ControlType -in [ControlType]::Button,[ControlType]::ComboBox -and !$toggle) {
                $value=([string]$c.Name).Trim()
                if ((!$value -or $value -eq $n) -and $vp -and $vp.Current.Value) { $value=([string]$vp.Current.Value).Trim() }
                $label=$null
                if ($c.LabeledBy -and $n -match '^(?:Tempo [1-4]|Key|Scale|Pitch Tracking)$') { $label=$n }
                else {
                    $matchesLabel=@($pitchLabels | Where-Object {
                        $lr=$_.rect
                        $dy=$r.Top-$lr.Bottom
                        $dx=[math]::Abs(($r.Left+$r.Width/2)-($lr.Left+$lr.Width/2))
                        $dy -ge -2 -and $dy -le [math]::Max(30,2*$lr.Height) -and $dx -le [math]::Max(8,0.25*$lr.Width)
                    })
                    if ($matchesLabel.Count -eq 1) { $label=$matchesLabel[0].name }
                }
                $valid=$false
                if ($value -and $value -ne $label) {
                    switch -Regex ($label) {
                        '^Tempo [1-4]$' { $valid=$value -match '^(?:None|[0-9]+(?:[ /().A-Za-z0-9-]*))$' }
                        '^Key$' { $valid=$value -match '^[A-G](?:#|b)?(?:/[A-G](?:#|b)?)?$' }
                        '^Scale$' { $valid=$value -match '^[A-Za-z][A-Za-z0-9 ()/#+.-]{2,60}$' }
                        '^Pitch Tracking$' { $valid=$value -in 'Notes','Chords' }
                    }
                }
                if ($valid) { $pitchChoice=@{name=$label;value=$value} }
            }
            if ($pitchChoice) {
                $n=$pitchChoice.name; $val=$pitchChoice.value; $kind='choice'
            } elseif ($caption -and $c.ControlType -eq [ControlType]::Slider -and (!$range -or $range.Current.IsReadOnly)) {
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
            if (!$name) { continue }
            $controls+= [pscustomobject]@{name=$name;value=$val;kind=$kind;enabled=[bool]$c.IsEnabled;min=$(if ($range) {$range.Current.Minimum});max=$(if ($range) {$range.Current.Maximum});id=($e.GetRuntimeId() -join '.');range=$range;toggle=$toggle;vp=$vp;element=$e;row=[math]::Round($r.Top/12);x=$r.Left;shared=[int]($name -in 'Level','Bypass')}
            } catch {
                # Some providers withdraw patterns from disabled elements.
                # The same-panel slot cache below can retain their identity.
                if ($c.IsEnabled) { throw }
            }
        }
    }
    # Track the selected parameter section for every block, not only AMP.
    # Never carry a disabled placeholder over to another model or section.
    $section=$null; $sectionButtons=@(); $activeSections=@()
    $sectionElement=$null
    if ($sel -ge 0 -and $anchor) {
        foreach ($button in $namedButtons) {
            if ($Ahead -and $Ahead.IsCompleted) { return @{yielded=$true} }
            $c=$button.Cached; $r=$c.BoundingRectangle
            if ($r.Top -ge $anchor.Bottom -and $r.Left -le $anchor.Left -and $r.Right -gt $anchor.Left) {
                $tab=Pattern $button ([TogglePattern]::Pattern)
                if ($tab -and (Pattern $button ([InvokePattern]::Pattern))) {
                    $sectionButtons+= $button
                    if ($tab.Current.ToggleState -eq [ToggleState]::On) { $activeSections+= $button }
                }
            }
        }
        if ($activeSections.Count -eq 1) {
            $sectionElement=$activeSections[0]
            $section=$sectionElement.Cached.Name
        } elseif (!$sectionButtons.Count) { $section='__single__' }
        if ($names[$sel] -eq 'AMP') {
            foreach ($button in $namedButtons) {
                $c=$button.Cached; $r=$c.BoundingRectangle
                if ($c.Name -in 'Amp','GEQ','Cab','Extras' -and $r.Top -ge $anchor.Bottom -and $r.Left -le $anchor.Left -and $r.Right -gt $anchor.Left) {
                    $tab=Pattern $button ([TogglePattern]::Pattern)
                    if ($tab -and $tab.Current.ToggleState -eq [ToggleState]::On) { $ampSection=$c.Name; $sectionElement=$button; break }
                }
            }
            if ($ampSection) { $section=$ampSection }
        }
    }
    # Cab 1 and Cab 2 repeat short control captions. Use the relative position
    # between FX Edit's left edge and the right-side Level control, not the
    # enabled-control ordering (Cab 1 or 2 can be disabled). Guard the gap.
    $isCab=($ampSection -eq 'Cab') -or ($names[$sel] -eq 'AMP' -and $controls.name -contains 'Mic Distance' -and $controls.name -contains 'Pan' -and $controls.name -contains 'High Cut')
    # Cab and microphone model selectors belong in AM4-Edit only. Remove them
    # before assigning slots/cache indices, so the first page starts with knobs.
    # Numbered names are observed Cab buttons (e.g. 32: 4x12 1960TV).
    if ($isCab) {
        $controls=@($controls | Where-Object {
            $key=([string]$_.name -replace '[^a-zA-Z0-9]','').ToLowerInvariant()
            $value=([string]$_.value -replace '[^a-zA-Z0-9]','').ToLowerInvariant()
            !($_.kind -eq 'choice' -and ($key -match '^(?:\d+|cab[12]?|mic[12]?|(?:dynacab)?[12]?(?:cab|mic)|cab[12](?:cab|mic)|ir[12]?)$' -or $value -match '^(?:condenser|ribbon|dynamic[12])$'))
        })
    }
    $levelCtl=$controls | Where-Object name -eq 'Level' | Sort-Object x -Descending | Select-Object -First 1
    foreach ($ctl in $controls) {
        $side=0
        if ($isCab -and $anchor -and $levelCtl -and ($levelCtl.x-$anchor.Left) -gt 0) {
            $fraction=($ctl.x-$anchor.Left)/($levelCtl.x-$anchor.Left)
            if ($fraction -ge 0.08 -and $fraction -le 0.49) { $side=1 }
            elseif ($fraction -ge 0.55 -and $fraction -le 0.91) { $side=2 }
        }
        $ctl | Add-Member -NotePropertyName cabSide -NotePropertyValue $side
    }
    $ordered=@($controls | Sort-Object shared,row,x)
    $seen=@{}; $ordered=@(foreach($ctl in $ordered){$key=if($isCab -and $ctl.name -in 'Pan','M','Low Cut','High Cut','Mic Distance','Proximity','Position','Distance','Blend'){"$($ctl.name)|$($ctl.cabSide)"}else{$ctl.name}; if(!$seen.ContainsKey($key)){ $seen[$key]=1; $ctl }})
    $identity=if ($sel -ge 0) { ($tiles[$sel].Cached.Name -split ': ',2)[1].Split(',')[0] }
    # Preserve the first established ordering within this exact panel. If a
    # disabled UIA element vanishes entirely, retain a non-writable placeholder.
    # A simultaneous removal/addition of distinct controls is treated as a
    # genuinely different layout (e.g. a different graphic EQ band layout).
    $panelKey=$null
    if ($sel -ge 0 -and $null -ne $preset -and $identity -and $section) {
        $panelKey=ConvertTo-Json -InputObject @($proc[0].Id,$preset,$sel,$identity,$model,$section) -Compress
    }
    $sceneCount=0;$channelCount=0
    $scenePeer=$null
    $channelPeer=$null
    foreach ($b in $namedButtons) {
        if ($Ahead -and $Ahead.IsCompleted) { return @{yielded=$true} }
        $n=$b.Cached.Name;$r=$b.Cached.BoundingRectangle
        if (!$anchor -or $n -cnotmatch '^(S[1-4]|[A-D])$') { continue }
        $t=Pattern $b ([TogglePattern]::Pattern)
        if (!$t -or $t.Current.ToggleState -ne [ToggleState]::On) { continue }
        if ($n.Length -eq 2 -and $r.Bottom -le $anchor.Top) { $scenePeer=$b; $sceneCount++ }
        if ($n.Length -eq 1 -and $r.Top -ge $anchor.Bottom -and $r.Right -lt $anchor.Left) { $channelPeer=$b; $channelCount++ }
    }
    if ($channelCount -ne 1) { $channelPeer=$null }
    if ($sceneCount -ne 1) { $scenePeer=$null }
    if ($Ahead -and $Ahead.IsCompleted) { return @{yielded=$true} }
    $ordered=@(Merge-ParameterSlots $ordered $panelKey)
    $ampPage=$ampPage -or $ordered.name -contains 'Gain' -or $ordered.name -contains 'Treble'
    $script:editHandle=$editHandle
    $script:presetElement=$presetElement
    $script:modelElement=$modelElement
    $script:typeElement=$typeElement
    $script:typeCandidates=$typeCandidates
    $script:typeLabelElement=$typeLabelElement
    $script:sectionElement=$sectionElement
    $script:scenePeer=$scenePeer
    $script:channelPeer=$channelPeer
    $script:navButtons=$namedButtons
    $script:navAnchor=$anchor
    $script:editorRoot=$root
    $script:tiles=$tiles
    $script:items=$ordered
    $hint=if (!($tiles | Where-Object {$_})) {'No FX slots'} elseif (!$anchor) {'Open FX Edit'} elseif ($sel -lt 0) {'Select block'} elseif (!$ordered.Count) {'No controls'} else {''}
    return @{channel=$script:channelPeer.Cached.Name;scene=$script:scenePeer.Cached.Name;typeDiagnostic=$typeDiagnostic;typeAvailable=[bool]($script:typeCandidates.Count -gt 0 -and $sel -ge 0);preset=$preset;ampPage=$ampPage;ampSection=$ampSection;identity=$identity;model=$model;section=$section;slots=$names;slotLabels=$slotLabels;selected=$sel;hint=$hint;params=@($ordered | Select-Object name,value,id,kind,min,max,cabSide,enabled)}
}
# The header point must lie above the model button, inside the TYPE label's
# row and inside EVERY candidate rectangle. Never choose an arbitrary peer.
function Get-TypeHeader($targets,$label,$button,[switch]$Live) {
    if (!$targets.Count -or $label.IsEmpty -or $button.IsEmpty) { return }
    $left=[double]$button.Left; $right=[double]$button.Right
    $top=[double]$label.Top; $bottom=[double]$button.Top
    foreach ($target in $targets) {
        if ($Live) {
            if (!$target.Current.IsEnabled -or $target.Current.IsOffscreen) { return }
            $r=$target.Current.BoundingRectangle
        } else { $r=$target.Cached.BoundingRectangle }
        if ($r.IsEmpty) { return }
        $left=[math]::Max($left,$r.Left); $right=[math]::Min($right,$r.Right)
        $top=[math]::Max($top,$r.Top); $bottom=[math]::Min($bottom,$r.Bottom)
    }
    if ($right-$left -lt 8 -or $bottom-$top -lt 4) { return }
    return @{x=[int]($left+0.8*($right-$left));y=[int](($top+$bottom)/2)}
}
function Test-TypeSelection($s,$cmd) {
    return ($null -ne $s.preset -and $s.preset -eq $cmd.preset -and $s.selected -eq $cmd.slot -and
        $s.identity -eq $cmd.identity -and $s.slots[$s.selected] -eq $cmd.block)
}
# The model button is the UIA Invoke peer below the TYPE label. Require a
# uniquely identified current row and a neighbouring row in that same list.
# Never derive TYPE addresses from sorted model catalogs.
function Step-EditorType($s,$cmd) {
    if ($cmd.direction -notin -1,1 -or !(Test-TypeSelection $s $cmd)) { return 'selection-changed' }
    if (!$s.typeAvailable -or !$script:modelElement -or !$s.model) { return 'type-unavailable' }
    try {
        $button=$script:modelElement
        $editId=$button.Current.ProcessId
        if ($button.Current.IsOffscreen -or !$button.Current.IsEnabled -or
            $button.Current.Name -cne $s.model -or $script:editorRoot.Current.ProcessId -ne $editId) { return 'type-changed' }
        $invoke=Pattern $button ([InvokePattern]::Pattern)
        if (!$invoke) { return 'no-type-invoke' }
        $btnId=$button.GetRuntimeId() -join '.'
        $procFilter=New-Object PropertyCondition ([AutomationElement]::ProcessIdProperty,$editId)
        $nameFilter=New-Object PropertyCondition ([AutomationElement]::NameProperty,$s.model)
        $pre=@($script:editorRoot.FindAll([TreeScope]::Descendants,$nameFilter) | ForEach-Object { $_.GetRuntimeId() -join '.' })
        $invoke.Invoke()
        $walker=[TreeWalker]::ControlViewWalker
        for ($tryIndex=0;$tryIndex -lt 6;$tryIndex++) {
            Start-Sleep -Milliseconds 45
            $rows=@(foreach ($win in [AutomationElement]::RootElement.FindAll([TreeScope]::Children,$procFilter)) {
                foreach ($item in $win.FindAll([TreeScope]::Descendants,$nameFilter)) {
                    $id=$item.GetRuntimeId() -join '.'
                    $kind=$item.Current.ControlType.ProgrammaticName
                    if ($id -ne $btnId -and $id -notin $pre -and $kind -match '^ControlType\.(ListItem|MenuItem|RadioButton|DataItem|Button|TreeItem)$' -and
                        $item.Current.IsEnabled -and $item.Current.ProcessId -eq $editId) { $item }
                }
            })
            if ($rows.Count) { break }
        }
        if ($rows.Count -ne 1) { return "type-rows-$($rows.Count)" }
        $row=$rows[0]
        $next=if ($cmd.direction -gt 0) { $walker.GetNextSibling($row) } else { $walker.GetPreviousSibling($row) }
        if (!$next) { return 'unchanged' }
        if ($next.Current.ProcessId -ne $editId -or $next.Current.ControlType -ne $row.Current.ControlType -or
            !$next.Current.IsEnabled -or !$next.Current.Name -or $next.Current.Name -ceq $s.model) { return 'type-neighbor-unverified' }
        $expected=$next.Current.Name
        if ($next.Current.IsOffscreen) {
            $scroll=Pattern $next ([ScrollItemPattern]::Pattern)
            if (!$scroll) { return 'type-offscreen' }
            $scroll.ScrollIntoView()
        }
        $tile=$script:tiles[$s.selected]
        $presetName=('{0}{1}:' -f [char](65+[int][math]::Floor($s.preset/4)),(1+$s.preset%4))
        if ($script:presetElement.Current.Name -cne $presetName -or $button.Current.Name -cne $s.model -or
            $tile.Current.Name -ne ("Grid row 0 column "+$s.selected+": "+$s.slotLabels[$s.selected]) -or
            !(Pattern $tile ([SelectionItemPattern]::Pattern)).Current.IsSelected -or $next.Current.Name -cne $expected) { return 'selection-changed' }
        $act=Pattern $next ([InvokePattern]::Pattern)
        $select=Pattern $next ([SelectionItemPattern]::Pattern)
        if ($act) { $act.Invoke() } elseif ($select) { $select.Select() } else { return 'type-read-only' }
        $script:expectedType=$expected
        return 'reload'
    } catch { return ('type-error: '+$_.Exception.Message) }
}
# Fast path for numeric controls with the live "Name: value" UIA caption.
# For switches and choices, re-read their live UIA pattern and runtime ID.
function Active-Layout($cmd) {
    try {
        $s=$script:layout
        if (!$s -or !$s.section -or $cmd.slot -ne $s.selected -or $cmd.preset -ne $s.preset -or
            $cmd.model -ne $s.model -or $cmd.identity -ne $s.identity -or $cmd.section -ne $s.section) { return }
        if (!$script:scenePeer -or !$script:channelPeer -or $s.channel -cnotmatch '^[A-D]$' -or
            $s.scene -cnotmatch '^S[1-4]$' -or $s.identity -cnotmatch ('1'+$s.channel+'$') -or
            $script:scenePeer.Current.Name -cne $s.scene -or $script:channelPeer.Current.Name -cne $s.channel) { return }
        foreach ($peer in @($script:scenePeer,$script:channelPeer)) {
            if ($peer -and (Pattern $peer ([TogglePattern]::Pattern)).Current.ToggleState -ne [ToggleState]::On) { return }
        }
        if ($script:sectionElement -and (Pattern $script:sectionElement ([TogglePattern]::Pattern)).Current.ToggleState -ne [ToggleState]::On) { return }
        $presetName=('{0}{1}:' -f [char](65+[int][math]::Floor($s.preset/4)),(1+$s.preset%4))
        if (!$script:presetElement -or $script:presetElement.Current.Name -cne $presetName) { return }
        $tile=$script:tiles[$cmd.slot]
        if ((Hidden $tile) -or $tile.Current.Name -ne ("Grid row 0 column "+$cmd.slot+": "+$s.slotLabels[$cmd.slot]) -or
            !(Pattern $tile ([SelectionItemPattern]::Pattern)).Current.IsSelected) { return }
        if ($s.model -and (!$script:modelElement -or (Hidden $script:modelElement) -or
            $script:modelElement.Current.Name -ne $s.model)) { return }
        return $s
    } catch { return }
}
function Read-ActiveControl($cmd,$s) {
    try {
        if (!$s) { $s=Active-Layout $cmd }
        if (!$s -or $cmd.index -lt 0 -or $cmd.index -ge $s.params.Count) { return }
        $v=$script:items[$cmd.index]
        if ($v.id -ne $cmd.id -or $v.name -ne $cmd.name -or !$v.element) { return }
        if (Hidden $v.element) { return }
        if (!$v.element.Current.IsEnabled) {
            $v.enabled=$false; $s.params[$cmd.index].enabled=$false
            return $s.Clone()
        }
        # Rebuild a previously disabled control before accepting any new turn.
        if (!$v.enabled) { return }
        $liveName=([string]$v.element.Current.Name).Trim()
        $caption=Read-ControlCaption $liveName
        if ($caption -and $caption.name -eq $v.name) { $value=$caption.value }
        elseif ($v.kind -eq 'toggle' -and $v.toggle) {
            $value=$v.toggle.Current.ToggleState.ToString()
            if ($value -notin 'On','Off') { return }
        } elseif ($v.kind -eq 'range' -and $v.range) {
            $value=$v.range.Current.Value.ToString('0.##',$inv)
            if ($v.vp -and $v.vp.Current.Value) { $value=$v.vp.Current.Value }
        } elseif ($v.kind -eq 'number' -and $v.vp) { $value=$v.vp.Current.Value }
        elseif ($v.kind -eq 'choice') {
            $select=Pattern $v.element ([SelectionPattern]::Pattern)
            if ($select) {
                $chosen=@($select.Current.GetSelection())
                if ($chosen.Count -ne 1) { return }
                $value=$chosen[0].Current.Name
            } elseif ($liveName -and $liveName -eq $v.value) { $value=$liveName }
            else { return }
        } else { return }
        if ([string]::IsNullOrWhiteSpace([string]$value)) { return }
        if ($v.kind -ne 'knob') {
            if (($v.element.GetRuntimeId() -join '.') -ne $v.id) { return }
            if ($caption -and $caption.name -ne $v.name) { return }
            if (!$caption -and $liveName -ne $v.name -and $v.kind -eq 'toggle') {
                $label=$v.element.Current.LabeledBy
                if (!$label -or $label.Current.Name.Trim() -ne $v.name) { return }
            }
        }
        $s.params[$cmd.index].value=$value
        $s.params[$cmd.index].enabled=$true
        return $s.Clone()
    } catch { return }
}
if ($Inspect) { Snapshot; exit }
if ($Mapper) { return }
Report-Stage 'ready'
$ahead=$null
while ($true) {
    if ($null -ne $ahead) {
        $line=$ahead.GetAwaiter().GetResult()
        $ahead=$null
    } else {
        $line=[Console]::ReadLine()
    }
    if ($null -eq $line) { break }
    try {
        $cmd=ConvertFrom-Json $line
        # A wake-up never gets a second reply, even when it arrived after
        # the scan's last checkpoint. The turn itself is still held by Node.
        if ($cmd.op -eq 'yield') { continue }
        $validateStart=[Diagnostics.Stopwatch]::GetTimestamp()
        if ($cmd.op -eq 'visibleFeedback') {
            $s=Active-Layout $cmd
            $samples=@()
            if ($s) {
                foreach ($item in $cmd.controls) {
                    if (Read-ActiveControl $item $s) {
                        $samples+=@{index=$item.index;value=$s.params[$item.index].value;enabled=$s.params[$item.index].enabled}
                    }
                }
            }
            [Console]::WriteLine((ConvertTo-Json -InputObject @{samples=$samples} -Depth 4 -Compress))
            continue
        }
        if ($cmd.op -eq 'tuner') { Switch-EditorTuner }
        if ($cmd.op -eq 'save') { Invoke-EditorSave }
        $s=$null
        if ($cmd.op -in 'turn','peek') { $s=Read-ActiveControl $cmd }
        $fast=[bool]$s
        if (!$fast -and $cmd.op -eq 'read' -and $script:layout -and (Is-Minimized)) {
            # Keep the last established geometry only if live peer identity
            # is still verifiable. Every actual turn still re-reads its caption.
            $cached=$script:layout.Clone()
            $cached.slot=$cached.selected
            if (Active-Layout $cached) { $s=$script:layout.Clone();$fast=$true }
        }
        if (!$fast) {
            if ($cmd.op -eq 'read' -and $cmd.idleScan -and $script:layout) {
                $ahead=[AM4EditorInput]::ReadAhead()
                $s=Snapshot -Ahead $ahead
                if ($s.yielded) {
                    [Console]::WriteLine('{"yielded":true}')
                    continue
                }
            } else { $s=Snapshot }
        }
        if ($cmd.op -eq 'select' -and $cmd.slot -in 0,1,2,3 -and $script:tiles[$cmd.slot]) {
            (Pattern $script:tiles[$cmd.slot] ([SelectionItemPattern]::Pattern)).Select()
            $s=Snapshot
        } elseif ($cmd.op -eq 'typeStep') {
            for ($i=0;$i -lt 5 -and (Test-TypeSelection $s $cmd) -and !$s.typeAvailable;$i++) {
                Start-Sleep -Milliseconds 60
                $s=Snapshot
            }
            $beforeModel=$s.model
            $script:expectedType=$null
            $result=Step-EditorType $s $cmd
            # Model selection can briefly remove the UIA controls. Wait for a
            # fresh coherent panel instead of publishing a transient empty one.
            $readError=''
            for ($i=0;$i -lt 8;$i++) {
                try {
                    $s=Snapshot
                    if (Test-TypeSelection $s $cmd) {
                        if ($s.typeAvailable -and ($result -notin 'changed','reload' -or $s.model -ne $beforeModel)) { break }
                    } elseif ($null -ne $s.preset -and $s.selected -ge 0) { break }
                } catch { $readError=$_.Exception.Message; $s=@{slots=@('','','','');selected=-1;params=@();hint=$readError;typeDiagnostic=$readError} }
                if ($i -lt 7) { Start-Sleep -Milliseconds 60 }
            }
            if ($result -eq 'reload') {
                if ($s.model -ceq $script:expectedType) { $result='changed' } else { $result='type-not-confirmed' }
            }
            $s.typeResult=$result
            if ($readError) { $s.typeResult+='; read: '+$readError }
        } elseif ($cmd.op -eq 'navigate' -and $cmd.group -in 'scene','channel','section' -and $s.preset -eq $cmd.preset) {
            $sameBlock=$s.selected -ge 0 -and $s.selected -eq $cmd.slot -and $s.slots[$s.selected] -eq $cmd.block
            if (($cmd.group -eq 'scene' -or $sameBlock) -and (Step-EditorSelection $script:navButtons $script:navAnchor $cmd.group $cmd.direction)) {
                $s=Snapshot
                if ($cmd.group -eq 'section') { $s.sectionContext=$cmd.context }
            }
        } elseif ($cmd.op -eq 'turn' -and $s.preset -eq $cmd.preset -and $s.selected -eq $cmd.slot -and $cmd.index -ge 0 -and $cmd.index -lt $script:items.Count) {
            if (!$fast) { $script:layout=$s.Clone() }
            $v=$script:items[$cmd.index]
            if ($v.id -eq $cmd.id -and $v.name -eq $cmd.name -and $s.model -eq $cmd.model -and $s.section -eq $cmd.section -and $v.enabled -and $v.element) {
                # Check live UIA state even on the full-snapshot fallback.
                $liveEnabled=$false
                try { $liveEnabled=$v.element.Current.IsEnabled -and !(Hidden $v.element) } catch { }
                if (!$liveEnabled) { $s.params[$cmd.index].enabled=$false; $v.enabled=$false }
                else {
                $ticks=[math]::Max(-127,[math]::Min(127,[int]$cmd.ticks))
                if ($s.identity -eq $cmd.identity -and $s.channel -eq $cmd.channel -and $s.scene -eq $cmd.scene -and
                    $s.slots[$s.selected] -eq $cmd.block -and $s.section -and ($fast -or (Active-Layout $cmd))) {
                    $s.turnIndex=$cmd.index
                    $s.turnTicks=$ticks
                }
                }
            }
        }
        if (!$fast) { $script:layout=$s.Clone(); foreach ($key in 'turnTicks','turnIndex','sectionContext','typeResult') { $script:layout.Remove($key) } }
        if ($cmd.op -eq 'turn') {
            $s.fastRead=$fast
            $s.validationMs=1000.0*([Diagnostics.Stopwatch]::GetTimestamp()-$validateStart)/[Diagnostics.Stopwatch]::Frequency
        }
    } catch { $script:layout=$null; $script:slotCache.Clear(); $s=@{slots=@('','','','');selected=-1;params=@();hint=$_.Exception.Message} }
    [Console]::WriteLine((ConvertTo-Json -InputObject $s -Depth 4 -Compress))
}
