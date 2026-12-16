param(
    [string]$App = 'src/OnyxStudio.App/bin/x64/Release/net10.0-windows10.0.19041.0/win-x64/OnyxStudio.App.exe',
    [string]$Catalog = 'artifacts/phase3/ui_picker/catalog.db',
    [string]$Thumbs = 'artifacts/phase3/ui_picker/thumbs',
    [string]$Out = 'artifacts/phase3/ui_browser/result.json',
    [string]$Screenshot = 'artifacts/phase3/ui_browser/final.png',
    [switch]$KeepOpen
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class NativeFolderPicker {
    [DllImport("user32.dll")]
    public static extern IntPtr GetDlgItem(IntPtr hDlg, int id);

    [DllImport("user32.dll")]
    public static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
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

function Get-ListNames($root) {
    $list = Find-ById $root 'AssetList'
    if (-not $list) { return @() }
    $items = $list.FindAll(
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

function Wait-Id($root, [string]$id, [int]$seconds = 15) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        $element = Find-ById $root $id
        if ($element) { return $element }
        Start-Sleep -Milliseconds 200
    }
    return $null
}

function Set-Search($root, [string]$text) {
    $edit = Find-ById $root 'TextBox'
    if (-not $edit) { throw 'The search text box was not found.' }
    $edit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($text)
}

function Select-ComboItem($root, [string]$comboId, [string]$namePattern) {
    $combo = Find-ById $root $comboId
    if (-not $combo) { throw "Combo box '$comboId' was not found." }
    $expand = $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
    $expand.Expand()
    Start-Sleep -Milliseconds 350
    $item = Find-Raw $combo {
        param($e)
        $e.Current.ControlType -eq [System.Windows.Automation.ControlType]::ListItem -and
        $e.Current.Name -like $namePattern
    }
    if (-not $item) { throw "Item '$namePattern' was not found in '$comboId'." }
    $item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Start-Sleep -Milliseconds 400
    try { $expand.Collapse() } catch { }
    Start-Sleep -Milliseconds 700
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

function Wait-ButtonName($root, [string]$id, [string]$pattern, [int]$seconds = 10) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        $element = Find-ById $root $id
        if ($element -and $element.Current.Name -match $pattern) { return $element }
        Start-Sleep -Milliseconds 250
    }
    return $null
}

function Toggle-ById($root, [string]$id) {
    $element = Find-ById $root $id
    if (-not $element) { throw "Toggle '$id' was not found." }
    $element.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
    Start-Sleep -Milliseconds 300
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
    initialAssets = @()
    searchResult = @()
    meshFilter = @()
    objFilter = @()
    nameSort = @()
    listView = @()
    allAfterSearch = @()
    favoritesCount = $null
    favoritesView = @()
    favoritesAfterUnfavorite = @()
    previewOpened = $false
    previewToggles = $false
    folderPickerOpened = $false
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

    $initial = @(Wait-Grid $root @('sample.png', 'cube_textured.obj') 15)
    if ($initial.Count -ne 2) { throw "Expected 2 initial assets, found $($initial.Count)." }
    $result.initialAssets = $initial

    Set-Search $root 'cube'
    $result.searchResult = @(Wait-Grid $root @('cube_textured.obj') 10)
    if ($result.searchResult.Count -ne 1) { throw 'Search did not narrow the library to one mesh.' }
    Set-Search $root ''
    $restored = @(Wait-Grid $root @('sample.png', 'cube_textured.obj') 10)
    if ($restored.Count -ne 2) { throw 'Clearing the search did not restore the library.' }

    Set-Search $root 'cube'
    $null = Wait-Grid $root @('cube_textured.obj') 10
    Invoke-ById $root 'ShowAllButton' | Out-Null
    $result.allAfterSearch = @(Wait-Grid $root @('sample.png', 'cube_textured.obj') 10)
    if ($result.allAfterSearch.Count -ne 2) {
        throw 'The All assets view did not clear the active search.'
    }

    Select-ComboItem $root 'KindFilter' 'Meshes'
    $result.meshFilter = @(Wait-Grid $root @('cube_textured.obj') 10)
    if ($result.meshFilter.Count -ne 1) { throw 'The mesh filter did not return one mesh.' }
    Select-ComboItem $root 'KindFilter' 'All types'

    Select-ComboItem $root 'FormatFilter' 'OBJ'
    $result.objFilter = @(Wait-Grid $root @('cube_textured.obj') 10)
    if ($result.objFilter.Count -ne 1) { throw 'The OBJ format filter did not return one mesh.' }
    Select-ComboItem $root 'FormatFilter' 'All formats'

    Toggle-ById $root 'SortDirectionToggle'
    Select-ComboItem $root 'SortPicker' 'Name A*'
    $result.nameSort = @(Wait-Grid $root @('cube_textured.obj', 'sample.png') 10)
    if ($result.nameSort.Count -ne 2 -or $result.nameSort[0] -ne 'cube_textured.obj') {
        throw 'Name sorting did not put cube_textured.obj first.'
    }
    Select-ComboItem $root 'SortPicker' 'Newest first'
    Toggle-ById $root 'SortDirectionToggle'

    Toggle-ById $root 'ViewToggle'
    $list = @(Wait-Grid $root @() 1)
    $deadline = (Get-Date).AddSeconds(10)
    while ((Get-Date) -lt $deadline) {
        $result.listView = @(Get-ListNames $root)
        if ($result.listView.Count -eq 2) { break }
        Start-Sleep -Milliseconds 250
    }
    if ($result.listView.Count -ne 2) { throw 'The list view did not show both assets.' }
    Toggle-ById $root 'ViewToggle'
    $null = Wait-Grid $root @('sample.png', 'cube_textured.obj') 10

    Select-Tile $root 'cube_textured.obj'
    Invoke-ById $root 'FavoriteButton' | Out-Null
    Start-Sleep -Milliseconds 600
    Invoke-ById $root 'ShowFavoritesButton' | Out-Null
    $favorites = @(Wait-Grid $root @('cube_textured.obj') 10)
    if ($favorites.Count -ne 1) { throw 'The favorites view did not show the favorited mesh.' }
    $result.favoritesView = $favorites
    $favoriteButton = Find-ById $root 'ShowFavoritesButton'
    $result.favoritesCount = $favoriteButton.Current.Name

    Select-Tile $root 'cube_textured.obj'
    Invoke-ById $root 'FavoriteButton' | Out-Null
    $emptyFavorites = Wait-ButtonName $root 'ShowFavoritesButton' 'Favorites\s+0' 10
    if (-not $emptyFavorites) {
        throw 'The favorites count did not return to zero after un-favoriting.'
    }

    $result.favoritesAfterUnfavorite = @(Wait-Grid $root @() 10)
    if ($result.favoritesAfterUnfavorite.Count -ne 0) {
        throw 'Un-favoriting did not remove the tile from the favorites view.'
    }

    Invoke-ById $root 'ShowAllButton' | Out-Null
    $null = Wait-Grid $root @('sample.png', 'cube_textured.obj') 10
    Select-Tile $root 'cube_textured.obj'

    Invoke-ById $root 'PreviewButton' | Out-Null
    $back = Wait-Id $root 'BackToLibraryButton' 25
    if (-not $back) { throw 'The 3D preview did not open.' }
    $result.previewOpened = $true
    Toggle-ById $root 'WireframeToggle'
    Toggle-ById $root 'BoundsToggle'
    Toggle-ById $root 'GridToggle'
    Toggle-ById $root 'RotateToggle'
    $result.previewToggles = $true
    Invoke-ById $root 'BackToLibraryButton' | Out-Null
    $null = Wait-Grid $root @('sample.png', 'cube_textured.obj') 10

    Invoke-ById $root 'ImportFolderButton' | Out-Null
    $deadline = (Get-Date).AddSeconds(10)
    while ((Get-Date) -lt $deadline) {
        $dialog = Find-Raw $root {
            param($e)
            $e.Current.ControlType -eq [System.Windows.Automation.ControlType]::Window -and
            $e.Current.ClassName -eq '#32770'
        }
        if ($dialog) {
            $result.folderPickerOpened = $true
            break
        }
        Start-Sleep -Milliseconds 250
    }
    if (-not $result.folderPickerOpened) { throw 'The native folder picker did not open.' }
    $dialogHandle = [IntPtr]$dialog.Current.NativeWindowHandle
    $cancel = [IntPtr]0
    $cancel = [NativeFolderPicker]::GetDlgItem($dialogHandle, 2)
    if ($cancel -eq [IntPtr]0) { throw 'The folder picker Cancel button was not found.' }
    [NativeFolderPicker]::SendMessage($cancel, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    Start-Sleep -Milliseconds 800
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
