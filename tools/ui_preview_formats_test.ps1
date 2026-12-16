param(
    [string]$App = 'src/OnyxStudio.App/bin/x64/Release/net10.0-windows10.0.19041.0/win-x64/OnyxStudio.App.exe',
    [string]$Catalog = 'artifacts/phase3/smoke/catalog.db',
    [string]$Thumbs = 'artifacts/phase3/smoke/thumbs',
    [string]$Out = 'artifacts/phase3/ui_preview/result.json',
    [string]$Screenshot = 'artifacts/phase3/ui_preview/final.png',
    [switch]$KeepOpen
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

$formats = [ordered]@{
    'cube_textured.obj' = 'OBJ'
    'cube_textured.fbx' = 'FBX'
    'triangle.gltf' = 'GLTF'
    'triangle.glb' = 'GLB'
    'alpha_panel.obj' = 'OBJ (alpha)'
}

function Get-AppRoot([int]$processId) {
    return [System.Windows.Automation.AutomationElement]::RootElement.FindFirst(
        [System.Windows.Automation.TreeScope]::Children,
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ProcessIdProperty,
            $processId))
}

function Find-Raw($element, [scriptblock]$predicate) {
    if (-not $element) { return $null }
    if (& $predicate $element) { return $element }
    $walker = [System.Windows.Automation.TreeWalker]::RawViewWalker
    $child = $walker.GetFirstChild($element)
    while ($child) {
        $found = Find-Raw $child $predicate
        if ($found) { return $found }
        $child = $walker.GetNextSibling($child)
    }
    return $null
}

function Find-ById($root, [string]$id) {
    return Find-Raw $root { param($e) $e.Current.AutomationId -eq $id }
}

function Invoke-ById($root, [string]$id) {
    $element = Find-ById $root $id
    if (-not $element) { throw "Control '$id' was not found." }
    $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}

function Get-GridNames($root) {
    $grid = Find-ById $root 'AssetGrid'
    if (-not $grid) { return @() }
    $items = $grid.FindAll(
        [System.Windows.Automation.TreeScope]::Children,
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::ListItem))
    return @($items | ForEach-Object { $_.Current.Name })
}

function Wait-GridCount($root, [int]$count, [int]$seconds = 15) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        $names = @(Get-GridNames $root)
        if ($names.Count -eq $count) { return $names }
        Start-Sleep -Milliseconds 250
    }
    return @(Get-GridNames $root)
}

function Select-Tile($root, [string]$name) {
    $grid = Find-ById $root 'AssetGrid'
    if (-not $grid) { throw 'The asset grid was not found.' }
    $item = Find-Raw $grid {
        param($e)
        $e.Current.ControlType -eq [System.Windows.Automation.ControlType]::ListItem -and
        $e.Current.Name -eq $name
    }
    if (-not $item) { throw "Asset tile '$name' was not found." }
    try {
        $item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    } catch { }
    try {
        $item.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    } catch { }
    $deadline = (Get-Date).AddSeconds(10)
    while ((Get-Date) -lt $deadline) {
        $preview = Find-ById $root 'PreviewButton'
        if ($preview -and $preview.Current.IsEnabled) { return }
        Start-Sleep -Milliseconds 200
    }
    throw "Asset tile '$name' did not become selected."
}

$projectRoot = (Resolve-Path '.').Path
$appPath = (Resolve-Path $App).Path
$catalogPath = Join-Path $projectRoot $Catalog
$thumbsPath = Join-Path $projectRoot $Thumbs
$outPath = Join-Path $projectRoot $Out
$screenshotPath = Join-Path $projectRoot $Screenshot
New-Item -ItemType Directory -Path (Split-Path -Parent $outPath) -Force | Out-Null
New-Item -ItemType Directory -Path (Split-Path -Parent $screenshotPath) -Force | Out-Null
if (-not (Test-Path -LiteralPath $catalogPath)) {
    throw "The preview test needs the smoke catalog: $catalogPath"
}

Get-Process OnyxStudio.App -ErrorAction SilentlyContinue | Stop-Process -Force
Get-Process PickerHost -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500

$started = Get-Date
$process = Start-Process -FilePath $appPath -WorkingDirectory $projectRoot -PassThru -ArgumentList @(
    '--catalog', $catalogPath,
    '--thumbs', $thumbsPath
)

$result = [ordered]@{
    started = $started.ToString('o')
    appStarted = $false
    gridCount = 0
    formats = [ordered]@{}
    screenshot = $Screenshot
    error = $null
}

try {
    $root = $null
    $deadline = (Get-Date).AddSeconds(30)
    while ((Get-Date) -lt $deadline -and -not $root) {
        Start-Sleep -Milliseconds 300
        $process.Refresh()
        if ($process.MainWindowHandle -ne 0) {
            $root = Get-AppRoot $process.Id
        }
    }
    if (-not $root) { throw 'The Onyx Studio window did not appear.' }
    $result.appStarted = $true

    $deadline = (Get-Date).AddSeconds(30)
    while ((Get-Date) -lt $deadline) {
        $import = Find-ById $root 'ImportButton'
        if ($import -and $import.Current.IsEnabled) { break }
        Start-Sleep -Milliseconds 300
    }
    if (-not $import -or -not $import.Current.IsEnabled) {
        throw 'The asset browser did not finish initializing.'
    }

    $names = @(Wait-GridCount $root 11 15)
    if ($names.Count -ne 11) { throw "Expected 11 smoke assets, found $($names.Count)." }
    $result.gridCount = $names.Count

    foreach ($entry in $formats.GetEnumerator()) {
        $name = $entry.Key
        $label = $entry.Value
        $formatResult = [ordered]@{
            format = $label
            previewOpened = $false
            error = $null
        }

        try {
            if (-not ($names -contains $name)) { throw "Asset '$name' is not in the smoke catalog." }
            Select-Tile $root $name
            Invoke-ById $root 'PreviewButton'
            $back = $null
            $deadline = (Get-Date).AddSeconds(30)
            while ((Get-Date) -lt $deadline) {
                $back = Find-ById $root 'BackToLibraryButton'
                if ($back -and -not $back.Current.IsOffscreen) { break }
                $back = $null
                Start-Sleep -Milliseconds 250
            }
            if (-not $back) { throw 'The 3D preview did not open.' }
            $formatResult.previewOpened = $true
            Invoke-ById $root 'BackToLibraryButton'
            $names = @(Wait-GridCount $root 11 15)
            if ($names.Count -ne 11) { throw 'The asset grid did not return after closing the preview.' }
        }
        catch {
            $formatResult.error = $_.Exception.Message
            $result.error = "$label`: $($_.Exception.Message)"
        }

        $result.formats[$name] = $formatResult
        if ($result.error) { break }
    }
}
catch {
    $result.error = $_.Exception.Message
}
finally {
    if (Get-Process -Id $process.Id -ErrorAction SilentlyContinue) {
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File 'tools/capture_window.ps1' -Out $Screenshot | Out-Null
    }
    $result.finished = (Get-Date).ToString('o')
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $outPath -Encoding utf8
    if (-not $KeepOpen) {
        Get-Process -Id $process.Id -ErrorAction SilentlyContinue | Stop-Process -Force
        Get-Process PickerHost -ErrorAction SilentlyContinue | Stop-Process -Force
    }
}

$result | ConvertTo-Json -Depth 6
if ($result.error) { exit 1 }
