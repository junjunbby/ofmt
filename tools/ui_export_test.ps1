param(
    [string]$ProcessName = 'OnyxStudio.App',
    [string]$ButtonName = 'EXPORT FBX',
    [string]$Out = 'artifacts/phase21/ui_export_result.json'
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

function Get-AppRoot {
    $process = Get-Process -Name $ProcessName -ErrorAction SilentlyContinue |
        Sort-Object StartTime -Descending |
        Select-Object -First 1
    if (-not $process) { throw "Process $ProcessName is not running." }

    $root = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst(
        [System.Windows.Automation.TreeScope]::Children,
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ProcessIdProperty,
            $process.Id))
    if (-not $root) { throw "The WinUI window was not found in UI Automation." }
    return $root
}

function Find-Button($root, $name) {
    $condition = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::NameProperty,
        $name)
    return $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
}

function Invoke-Button($button) {
    if (-not $button) { throw "Button not found." }
    $pattern = $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
    $pattern.Invoke()
}

$root = Get-AppRoot
$button = $null
$deadline = (Get-Date).AddSeconds(20)
while ((Get-Date) -lt $deadline) {
    $button = Find-Button $root $ButtonName
    if ($button -and $button.Current.IsEnabled) { break }
    Start-Sleep -Milliseconds 200
}
if (-not $button) { throw "Enabled button '$ButtonName' not found." }

$started = Get-Date
Invoke-Button $button

$exportsRoot = Join-Path $env:LOCALAPPDATA 'OnyxStudio\exports'
$report = $null
$deadline = (Get-Date).AddSeconds(60)
while ((Get-Date) -lt $deadline) {
    $candidate = Get-ChildItem -LiteralPath $exportsRoot -Recurse -Filter 'pipeline-report.json' -ErrorAction SilentlyContinue |
        Where-Object { $_.LastWriteTime -ge $started.AddSeconds(-2) } |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1
    if ($candidate) {
        try {
            $report = Get-Content -LiteralPath $candidate.FullName -Raw | ConvertFrom-Json
            break
        } catch {
            Start-Sleep -Milliseconds 200
        }
    }
    Start-Sleep -Milliseconds 300
}

if (-not $report) { throw 'No export report was written within 60 seconds.' }

$result = [ordered]@{
    button = $ButtonName
    invokedAt = $started.ToString('o')
    reportPath = $candidate.FullName
    status = $report.status
    fbxPath = $report.fbx.fbxPath
    fbxExists = ($report.fbx.fbxPath -and (Test-Path -LiteralPath $report.fbx.fbxPath))
    errorCodes = @($report.errors | ForEach-Object { $_.code })
    report = $report
}
$directory = Split-Path -Parent $Out
if ($directory -and -not (Test-Path -LiteralPath $directory)) {
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
}
$result | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $Out -Encoding utf8
Write-Output "Saved $Out status=$($report.status) fbxExists=$($result.fbxExists)"
