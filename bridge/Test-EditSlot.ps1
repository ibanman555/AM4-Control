# Run with Windows PowerShell 5.1 while AM4-Edit is open.
param([ValidateRange(1,4)][int]$Slot = 2)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

$editors = @(Get-Process | Where-Object {
    $_.ProcessName -match '^AM4[ -]?Edit(?:or)?(?:[ -]?x64)?$' -and $_.MainWindowHandle -ne 0
})
if ($editors.Count -ne 1) { throw 'Open one AM4-Edit window and try again.' }
$window = [System.Windows.Automation.AutomationElement]::FromHandle($editors[0].MainWindowHandle)
$radio = New-Object System.Windows.Automation.PropertyCondition(
    [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
    [System.Windows.Automation.ControlType]::RadioButton
)
$buttons = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $radio)
$prefix = "Grid row 0 column $($Slot - 1):"
$tiles = @($buttons | Where-Object {
    $_.Current.Name.StartsWith($prefix) -and $_.Current.IsEnabled -and !$_.Current.IsOffscreen
})
if ($tiles.Count -ne 1) { throw "Expected one visible, enabled tile for slot $Slot. Found $($tiles.Count)." }
$tile = $tiles[0]
$name = $tile.Current.Name
$selection = $tile.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)
$selection.Select()
Write-Output "Requested slot $Slot ($name). Check which panel AM4-Edit displays."
