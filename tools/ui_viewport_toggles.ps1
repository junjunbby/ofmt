param(
    [string]$ProcessName = 'OnyxStudio.App',
    [string]$OutDirectory = 'artifacts/phase21/controls'
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

$process = Get-Process -Name $ProcessName | Sort-Object StartTime -Descending | Select-Object -First 1
$root = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst(
    [System.Windows.Automation.TreeScope]::Children,
    [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty,
        $process.Id))
if (-not $root) { throw 'The WinUI window was not found.' }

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

function Find-ById([string]$id) {
    return Find-Raw $root { param($e) $e.Current.AutomationId -eq $id }
}

function Find-ByName([string]$name) {
    return Find-Raw $root { param($e) $e.Current.Name -eq $name -and $e.Current.ControlType -eq [System.Windows.Automation.ControlType]::Button }
}

function Get-ToggleState($element) {
    $pattern = $element.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
    return $pattern.Current.ToggleState
}

function Toggle-Control([string]$id) {
    $element = Find-ById $id
    if (-not $element) { throw "Toolbar control '$id' was not found." }
    $before = Get-ToggleState $element
    $element.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
    Start-Sleep -Milliseconds 450
    $after = Get-ToggleState $element
    return [ordered]@{ id = $id; before = "$before"; after = "$after" }
}

if (-not (Test-Path -LiteralPath $OutDirectory)) {
    New-Item -ItemType Directory -Path $OutDirectory -Force | Out-Null
}

$states = @()
$states += Toggle-Control 'WireframeToggle'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools/capture_window.ps1 -Out (Join-Path $OutDirectory 'uia_wireframe_on.png') | Write-Output
$states += Toggle-Control 'WireframeToggle'

$states += Toggle-Control 'BoundsToggle'
$states += Toggle-Control 'GridToggle'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools/capture_window.ps1 -Out (Join-Path $OutDirectory 'uia_bounds_grid_off.png') | Write-Output

$reset = Find-ByName 'RESET'
if (-not $reset) { throw 'RESET was not found.' }
$reset.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
Start-Sleep -Milliseconds 500

$states += Toggle-Control 'RotateToggle'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools/capture_window.ps1 -Out (Join-Path $OutDirectory 'uia_spin_on.png') | Write-Output
$states += Toggle-Control 'RotateToggle'

$states += Toggle-Control 'BoundsToggle'
$states += Toggle-Control 'GridToggle'
$reset.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
Start-Sleep -Milliseconds 500
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools/capture_window.ps1 -Out (Join-Path $OutDirectory 'uia_reset_final.png') | Write-Output

$states | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $OutDirectory 'toggle_states.json') -Encoding utf8
$states | Format-Table -Auto
