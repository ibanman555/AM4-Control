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
    Rotary='ROT'; Tremolo='TRM'; Volume='VOL'; Wah='WAH'; NAM='NAM'
}
function Pattern($e,$id) {
    $p=$null
    if ($e.TryGetCurrentPattern($id,[ref]$p)) { return $p }
}
function Snapshot {
    $proc = @(Get-Process -Name 'AM4-Edit','AM4 Edit','AM4-Editor','AM4-Edit-x64' -ErrorAction SilentlyContinue | Where-Object MainWindowHandle -ne 0)
    if ($proc.Count -ne 1) { throw 'Open AM4-Edit' }
    $root=[AutomationElement]::FromHandle($proc[0].MainWindowHandle)
    $nodes=$root.FindAll([TreeScope]::Descendants,[Condition]::TrueCondition)
    if ($Inspect) {
        foreach ($e in $nodes) {
            $c=$e.Current
            if (!$c.IsOffscreen) {
                [Console]::WriteLine(('{0} | {1} | {2} | {3}' -f $c.ControlType.ProgrammaticName,$c.Name,$c.BoundingRectangle,(($e.GetSupportedPatterns() | ForEach-Object ProgrammaticName) -join ', ')))
            }
        }
        return
    }
    $tiles=@($null,$null,$null,$null)
    $names=@('','','','')
    $sel=-1
    $anchor=$null
    foreach ($e in $nodes) {
        $n=$e.Current.Name
        if ($e.Current.IsOffscreen) { continue }
        if ($n -eq 'FX Edit') { $anchor=$e.Current.BoundingRectangle }
        if ($n -notmatch '^Grid row 0 column ([0-3]):\s*(.*)$') { continue }
        $i=[int]$Matches[1];$label=$Matches[2].Trim()
        $p=Pattern $e ([SelectionItemPattern]::Pattern)
        if (!$p) { continue }
        $tiles[$i]=$e
        $names[$i]=$label
        foreach ($alias in $aliases.GetEnumerator()) {
            if ($label -match ('(?i)(?<![A-Za-z])(' + [regex]::Escape($alias.Key) + '|' + $alias.Value + ')(?![A-Za-z])')) { $names[$i]=$alias.Value; break }
        }
        if ($p.Current.IsSelected) { $sel=$i }
    }
    $controls=@()
    if ($anchor -and $sel -ge 0) {
        foreach ($e in $nodes) {
            $c=$e.Current
            if ($c.IsOffscreen -or !$c.IsEnabled) { continue }
            $r=$c.BoundingRectangle
            if ($r.IsEmpty -or $r.Top -lt $anchor.Bottom -or $r.Left -lt $anchor.Left) { continue }
            $n=([string]$c.Name).Trim()
            if ($c.LabeledBy -and $c.LabeledBy.Current.Name) { $n=$c.LabeledBy.Current.Name.Trim() }
            if (!$n) { continue }
            $range=Pattern $e ([RangeValuePattern]::Pattern)
            $toggle=Pattern $e ([TogglePattern]::Pattern)
            $vp=Pattern $e ([ValuePattern]::Pattern)
            if ($range -and !$range.Current.IsReadOnly) {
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
            $controls+= [pscustomobject]@{name=$name;value=$val;kind=$kind;id=($e.GetRuntimeId() -join '.');range=$range;toggle=$toggle;vp=$vp;element=$e;row=[math]::Round($r.Top/12);x=$r.Left;shared=[int]($name -in 'Level','Bypass')}
        }
    }
    $ordered=@($controls | Sort-Object shared,row,x)
    $seen=@{}; $ordered=@(foreach($ctl in $ordered){if(!$seen.ContainsKey($ctl.name)){ $seen[$ctl.name]=1; $ctl }})
    $script:tiles=$tiles
    $script:items=$ordered
    $hint=if (!($tiles | Where-Object {$_})) {'No FX slots'} elseif (!$anchor) {'Open FX Edit'} elseif ($sel -lt 0) {'Select block'} elseif (!$ordered.Count) {'No controls'} else {''}
    return @{slots=$names;selected=$sel;hint=$hint;params=@($ordered | Select-Object name,value,id)}
}
if ($Inspect) { Snapshot; exit }
while ($null -ne ($line=[Console]::ReadLine())) {
    try {
        $cmd=ConvertFrom-Json $line
        $s=Snapshot
        if ($cmd.op -eq 'select' -and $cmd.slot -in 0,1,2,3 -and $script:tiles[$cmd.slot]) {
            (Pattern $script:tiles[$cmd.slot] ([SelectionItemPattern]::Pattern)).Select()
            $s=Snapshot
        } elseif ($cmd.op -eq 'turn' -and $s.selected -eq $cmd.slot -and $cmd.index -ge 0 -and $cmd.index -lt $script:items.Count) {
            $v=$script:items[$cmd.index]
            if ($v.id -eq $cmd.id -and $v.name -eq $cmd.name) {
                $ticks=[math]::Max(-127,[math]::Min(127,[int]$cmd.ticks))
                switch ($v.kind) {
                    'range' {
                        $r=$v.range.Current; $step=$r.SmallChange
                        if (!($step -gt 0)) {$step=($r.Maximum-$r.Minimum)/1000}
                        $v.range.SetValue([math]::Max($r.Minimum,[math]::Min($r.Maximum,$r.Value+$step*$ticks)))
                    }
                    'number' {
                        $str=$v.vp.Current.Value.Trim()
                        $digits=if ($str.Contains('.')) {$str.Split('.')[1].Length} else {0}
                        $v.vp.SetValue(([double]::Parse($str,$inv)+$ticks*[math]::Pow(10,-$digits)).ToString("F$digits",$inv))
                    }
                    'choice' {
                        $expand=Pattern $v.element ([ExpandCollapsePattern]::Pattern)
                        if ($expand) { $expand.Expand() }
                        try {
                            $condition=[PropertyCondition]::new([AutomationElement]::ControlTypeProperty,[ControlType]::ListItem)
                            $choices=$v.element.FindAll([TreeScope]::Descendants,$condition)
                            for ($i=0;$i -lt $choices.Count;$i++) {
                                $item=Pattern $choices[$i] ([SelectionItemPattern]::Pattern)
                                if ($item -and $item.Current.IsSelected) {
                                    $j=[math]::Max(0,[math]::Min($choices.Count-1,$i+$ticks))
                                    (Pattern $choices[$j] ([SelectionItemPattern]::Pattern)).Select()
                                    break
                                }
                            }
                        } finally { if ($expand -and $expand.Current.ExpandCollapseState -eq [ExpandCollapseState]::Expanded) { $expand.Collapse() } }
                    }
                    'toggle' {
                        $on=$v.toggle.Current.ToggleState -eq [ToggleState]::On
                        if (($ticks -gt 0) -ne $on) {$v.toggle.Toggle()}
                    }
                }
                $s=Snapshot
            }
        }
    } catch { $s=@{slots=@('','','','');selected=-1;params=@();hint=$_.Exception.Message} }
    [Console]::WriteLine((ConvertTo-Json -InputObject $s -Depth 4 -Compress))
}
