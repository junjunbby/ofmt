param(
    [string]$Out = 'artifacts/phase21/ui_import_result.json'
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

$appProcess = Get-Process OnyxStudio.App | Sort-Object StartTime -Descending | Select-Object -First 1
$appRoot = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst(
    [System.Windows.Automation.TreeScope]::Children,
    [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty,
        $appProcess.Id))
if (-not $appRoot) { throw 'The Onyx Studio window was not found.' }

$walker = [System.Windows.Automation.TreeWalker]::RawViewWalker
function Find-Raw($element, [scriptblock]$predicate) {
    if (-not $element) { return $null }
    if (& $predicate $element) { return $element }
    $child = $walker.GetFirstChild($element)
    while ($child) {
        $found = Find-Raw $child $predicate
        if ($found) { return $found }
        $child = $walker.GetNextSibling($child)
    }
    return $null
}

$browse = Find-Raw $appRoot {
    param($e)
    $e.Current.Name -eq 'Browse model' -and
    $e.Current.ControlType -eq [System.Windows.Automation.ControlType]::Button
}
if (-not $browse) { throw 'Browse model was not found.' }
$existingPickerIds = @(Get-Process PickerHost -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id)
$browse.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()

$picker = $null
$deadline = (Get-Date).AddSeconds(10)
while ((Get-Date) -lt $deadline -and -not $picker) {
    Start-Sleep -Milliseconds 300
    $picker = Get-Process PickerHost -ErrorAction SilentlyContinue |
        Where-Object { $existingPickerIds -notcontains $_.Id } |
        Select-Object -First 1
}

if (-not $picker) { throw 'The native Open picker process did not appear.' }

$pickerProcessId = $picker.Id
$picker | Stop-Process -Force
$deadline = (Get-Date).AddSeconds(5)
while ((Get-Date) -lt $deadline) {
    $remaining = Get-Process PickerHost -ErrorAction SilentlyContinue
    if (-not $remaining) { break }
    Start-Sleep -Milliseconds 200
}

$result = [ordered]@{
    browseButtonFound = $true
    pickerOpened = $true
    pickerProcessId = $pickerProcessId
    pickerClosed = -not (Get-Process PickerHost -ErrorAction SilentlyContinue)
}
$directory = Split-Path -Parent $Out
if ($directory -and -not (Test-Path -LiteralPath $directory)) {
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
}
$result | ConvertTo-Json | Set-Content -LiteralPath $Out -Encoding utf8
$result | ConvertTo-Json
