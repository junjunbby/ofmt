param(
    [string]$ProcessName = 'OnyxStudio.App',
    [string]$OutDirectory = 'artifacts/phase21/cancel'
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
function Find-Button([string]$name) {
    return Find-Raw $root { param($e) $e.Current.Name -eq $name -and $e.Current.ControlType -eq [System.Windows.Automation.ControlType]::Button }
}
function Find-Text([string]$pattern) {
    return Find-Raw $root { param($e) $e.Current.ControlType -eq [System.Windows.Automation.ControlType]::Text -and $e.Current.Name -match $pattern }
}

if (-not (Test-Path -LiteralPath $OutDirectory)) {
    New-Item -ItemType Directory -Path $OutDirectory -Force | Out-Null
}

$export = Find-Button 'EXPORT FBX'
if (-not $export -or -not $export.Current.IsEnabled) { throw 'EXPORT FBX is not enabled.' }
$export.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()

Start-Sleep -Milliseconds 900
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools/capture_window.ps1 -Out (Join-Path $OutDirectory 'progress.png') | Write-Output

$cancel = Find-Button 'Cancel job'
$cancelEnabled = if ($cancel) { $cancel.Current.IsEnabled } else { $false }
if (-not $cancel -or -not $cancelEnabled) {
    throw 'Cancel job is not enabled during export.'
}
$cancel.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
Start-Sleep -Milliseconds 800
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools/capture_window.ps1 -Out (Join-Path $OutDirectory 'canceled.png') | Write-Output

Start-Sleep -Seconds 3
$statusText = Find-Text 'Cancel|Abbruch|Export'
$result = [ordered]@{
    cancelEnabledDuringExport = $cancelEnabled
    cancelInvoked = $true
    visibleStatus = @($statusText | ForEach-Object { $_.Current.Name })
    capturedProgress = (Join-Path $OutDirectory 'progress.png')
    capturedCanceled = (Join-Path $OutDirectory 'canceled.png')
}
$result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $OutDirectory 'cancel_result.json') -Encoding utf8
$result | ConvertTo-Json -Depth 5
