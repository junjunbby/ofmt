param(
    [string]$App = 'src/OnyxStudio.App/bin/x64/Release/net10.0-windows10.0.19041.0/win-x64/OnyxStudio.App.exe',
    [string]$Catalog = 'artifacts/phase3/ui_picker/catalog.db',
    [string]$Thumbs = 'artifacts/phase3/ui_picker/thumbs',
    [string]$ProjectFolder = 'artifacts/phase3/project_ui',
    [string]$Out = 'artifacts/phase3/ui_project/result.json',
    [string]$Screenshot = 'artifacts/phase3/ui_project/final.png',
    [switch]$KeepOpen
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class NativeProjectPicker {
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, string lParam);

    [DllImport("user32.dll")]
    public static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern IntPtr GetDlgItem(IntPtr hDlg, int id);
}
"@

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
    return $element
}

function Wait-ById($root, [string]$id, [int]$seconds = 15) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        $element = Find-ById $root $id
        if ($element) { return $element }
        Start-Sleep -Milliseconds 200
    }
    return $null
}

function Wait-Name($root, [string]$id, [string]$pattern, [int]$seconds = 15) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        $element = Find-ById $root $id
        if ($element -and $element.Current.Name -match $pattern) { return $element }
        Start-Sleep -Milliseconds 200
    }
    return $null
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

function Wait-Grid($root, [string[]]$expected, [int]$seconds = 12) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        $names = @(Get-GridNames $root)
        if ($names.Count -eq $expected.Count) {
            $same = $true
            for ($i = 0; $i -lt $expected.Count; $i++) {
                if ($names[$i] -ne $expected[$i]) { $same = $false; break }
            }
            if ($same) { return $names }
        }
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
        $favorite = Find-ById $root 'FavoriteButton'
        if ($favorite -and $favorite.Current.IsEnabled) { return }
        Start-Sleep -Milliseconds 200
    }
    throw "Asset tile '$name' did not become selected."
}

function Select-Folder($root, [string]$namePattern) {
    $tree = Wait-ById $root 'FolderTree' 5
    if (-not $tree) {
        $tree = Find-Raw $root {
            param($e) $e.Current.ControlType -eq [System.Windows.Automation.ControlType]::Tree
        }
    }
    if (-not $tree) { throw 'The folder tree was not found.' }
    $item = Find-Raw $tree {
        param($e)
        $e.Current.ControlType -eq [System.Windows.Automation.ControlType]::TreeItem -and
        $e.Current.Name -like $namePattern
    }
    if (-not $item) { throw "Folder '$namePattern' was not found." }
    try {
        $item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    } catch {
        try { $item.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() } catch { }
    }
    Start-Sleep -Milliseconds 500
}

$projectRoot = (Resolve-Path '.').Path
$appPath = (Resolve-Path $App).Path
$catalogPath = Join-Path $projectRoot $Catalog
$thumbsPath = Join-Path $projectRoot $Thumbs
$projectPath = Join-Path $projectRoot $ProjectFolder
$outPath = Join-Path $projectRoot $Out
$screenshotPath = Join-Path $projectRoot $Screenshot
New-Item -ItemType Directory -Path $projectPath -Force | Out-Null
New-Item -ItemType Directory -Path (Split-Path -Parent $outPath) -Force | Out-Null
New-Item -ItemType Directory -Path (Split-Path -Parent $screenshotPath) -Force | Out-Null
if (-not (Test-Path -LiteralPath $catalogPath)) {
    throw "The UI test needs the catalog created by tools/ui_asset_picker_test.ps1: $catalogPath"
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
    pickerOpened = $false
    projectName = $null
    projectPath = $null
    projectButton = $null
    allBeforeAssign = @()
    assignedButton = $null
    assignedProjectCount = $null
    projectAssets = @()
    allAfterProjectView = @()
    folderRemoved = $false
    closedName = $null
    assignedScreenshot = 'artifacts/phase3/ui_project/assigned.png'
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
        $open = Find-ById $root 'OpenProjectButton'
        if ($open -and $open.Current.IsEnabled) { break }
        Start-Sleep -Milliseconds 300
    }

    Invoke-ById $root 'OpenProjectButton' | Out-Null
    $deadline = (Get-Date).AddSeconds(10)
    $dialog = $null
    while ((Get-Date) -lt $deadline -and -not $dialog) {
        $dialog = Find-Raw $root {
            param($e)
            $e.Current.ControlType -eq [System.Windows.Automation.ControlType]::Window -and
            $e.Current.ClassName -eq '#32770'
        }
        if (-not $dialog) { Start-Sleep -Milliseconds 250 }
    }
    if (-not $dialog) { throw 'The native project folder picker did not open.' }
    $result.pickerOpened = $true

    $edit = Find-Raw $dialog {
        param($e)
        $e.Current.AutomationId -eq '1152' -and
        $e.Current.ClassName -eq 'Edit'
    }
    if (-not $edit) { throw 'The project folder path field was not found.' }
    [NativeProjectPicker]::SendMessage(
        [IntPtr]$edit.Current.NativeWindowHandle,
        0x000C,
        [IntPtr]::Zero,
        $projectPath) | Out-Null
    Start-Sleep -Milliseconds 400
    $select = [NativeProjectPicker]::GetDlgItem([IntPtr]$dialog.Current.NativeWindowHandle, 1)
    if ($select -eq [IntPtr]0) { throw 'The project folder Select Folder button was not found.' }
    [NativeProjectPicker]::SendMessage($select, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null

    $name = Wait-Name $root 'ProjectNameText' 'project_ui' 20
    if (-not $name) { throw 'The project was not opened.' }
    $result.projectName = $name.Current.Name
    $result.projectPath = (Find-ById $root 'ProjectPathText').Current.Name
    $result.projectButton = (Wait-Name $root 'ShowProjectButton' 'Project assets\s+0' 10).Current.Name
    $result.allBeforeAssign = @(Wait-Grid $root @('sample.png', 'cube_textured.obj') 10)
    if ($result.allBeforeAssign.Count -ne 2) {
        throw 'Opening a project hid the unassigned library.'
    }

    Select-Tile $root 'cube_textured.obj'
    Invoke-ById $root 'AssignProjectButton' | Out-Null
    $assigned = Wait-Name $root 'AssignProjectButton' 'ASSIGNED TO PROJECT' 10
    if (-not $assigned) { throw 'The selected asset was not assigned to the project.' }
    $result.assignedButton = $assigned.Current.Name
    $projectCount = Wait-Name $root 'ShowProjectButton' 'Project assets\s+1' 10
    if (-not $projectCount) { throw 'The project asset count did not update.' }
    $result.assignedProjectCount = $projectCount.Current.Name

    Invoke-ById $root 'ShowProjectButton' | Out-Null
    $result.projectAssets = @(Wait-Grid $root @('cube_textured.obj') 10)
    if ($result.projectAssets.Count -ne 1) {
        throw 'The project assets view did not show the assigned asset.'
    }
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File 'tools/capture_window.ps1' -Out $result.assignedScreenshot | Out-Null

    Invoke-ById $root 'ShowAllButton' | Out-Null
    $result.allAfterProjectView = @(Wait-Grid $root @('sample.png', 'cube_textured.obj') 10)
    if ($result.allAfterProjectView.Count -ne 2) {
        throw 'The All assets view did not return to the full library.'
    }

    Select-Folder $root '*project_ui*'
    Invoke-ById $root 'RemoveProjectFolderButton' | Out-Null
    $deadline = (Get-Date).AddSeconds(10)
    $remaining = $null
    while ((Get-Date) -lt $deadline) {
        $tree = Find-ById $root 'FolderTree'
        $remaining = if ($tree) {
            Find-Raw $tree {
                param($e)
                $e.Current.ControlType -eq [System.Windows.Automation.ControlType]::TreeItem -and
                $e.Current.Name -like '*project_ui*'
            }
        } else { $null }
        if (-not $remaining) { break }
        Start-Sleep -Milliseconds 250
    }
    if ($remaining) { throw 'The selected project folder was not removed.' }
    $result.folderRemoved = $true

    Invoke-ById $root 'CloseProjectButton' | Out-Null
    $closed = Wait-Name $root 'ProjectNameText' 'No project open' 10
    if (-not $closed) { throw 'The project did not close.' }
    $result.closedName = $closed.Current.Name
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
