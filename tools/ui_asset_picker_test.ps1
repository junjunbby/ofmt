param(
    [string]$App = 'src/OnyxStudio.App/bin/x64/Release/net10.0-windows10.0.19041.0/win-x64/OnyxStudio.App.exe',
    [string]$Catalog = 'artifacts/phase3/ui_picker/catalog.db',
    [string]$Thumbs = 'artifacts/phase3/ui_picker/thumbs',
    [string]$Out = 'artifacts/phase3/ui_picker/result.json',
    [string]$Screenshot = 'artifacts/phase3/ui_picker/final.png',
    [string[]]$Files = @(
        'assets/test/cube_textured/cube_textured.obj',
        'assets/test/texture_formats/sample.png'
    ),
    [switch]$KeepOpen
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies ([System.Drawing.Bitmap].Assembly.Location) @"
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
public static class NativePicker {
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, string lParam);

    [DllImport("user32.dll")]
    public static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern IntPtr GetDlgItem(IntPtr hDlg, int id);

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

    [DllImport("user32.dll")]
    public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdc, uint flags);

    public static bool CaptureWindow(IntPtr hWnd, string path) {
        RECT rect;
        if (!GetWindowRect(hWnd, out rect)) return false;
        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0) return false;
        using (var bitmap = new Bitmap(width, height))
        using (var graphics = Graphics.FromImage(bitmap))
        {
            var hdc = graphics.GetHdc();
            try { PrintWindow(hWnd, hdc, 0); }
            finally { graphics.ReleaseHdc(hdc); }
            bitmap.Save(path, ImageFormat.Png);
        }
        return true;
    }
}
"@
$script:beforeOpenPath = $null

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

function Find-Text($root, [string]$pattern) {
    return Find-Raw $root {
        param($e)
        $e.Current.ControlType -eq [System.Windows.Automation.ControlType]::Text -and
        $e.Current.Name -match $pattern
    }
}

function Invoke-Element($element) {
    $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}

function Wait-NativeDialog($root, [int]$seconds = 15) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        $dialog = Find-Raw $root {
            param($e)
            $e.Current.ControlType -eq [System.Windows.Automation.ControlType]::Window -and
            $e.Current.ClassName -eq '#32770' -and
            ($e.Current.Name -eq 'Open' -or $e.Current.Name -eq 'Öffnen')
        }
        if ($dialog) { return $dialog }
        Start-Sleep -Milliseconds 250
    }
    return $null
}

function Set-NativePickerFiles($dialog, [string[]]$paths) {
    $edit = $null
    $deadline = (Get-Date).AddSeconds(10)
    while ((Get-Date) -lt $deadline -and -not $edit) {
        $edit = Find-Raw $dialog {
            param($e)
            $e.Current.AutomationId -eq '1148' -and $e.Current.ClassName -eq 'Edit'
        }
        if (-not $edit) { Start-Sleep -Milliseconds 200 }
    }
    if (-not $edit) { throw 'The native file name field was not found.' }

    $quoted = ($paths | ForEach-Object { '"' + $_ + '"' }) -join ' '
    $handle = [IntPtr]$edit.Current.NativeWindowHandle
    [NativePicker]::SendMessage($handle, 0x000C, [IntPtr]::Zero, $quoted) | Out-Null
    Start-Sleep -Milliseconds 500
    if ($script:beforeOpenPath) {
        $dialogHandle = [IntPtr]$dialog.Current.NativeWindowHandle
        [NativePicker]::CaptureWindow($dialogHandle, $script:beforeOpenPath) | Out-Null
    }
}

function Submit-NativeDialog($dialog) {
    $handle = [IntPtr]$dialog.Current.NativeWindowHandle
    $open = [NativePicker]::GetDlgItem($handle, 1)
    if ($open -eq [IntPtr]::Zero) {
        throw 'The native Open button was not found.'
    }
    [NativePicker]::SendMessage($open, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
}

function Wait-DialogClosed($root, [int]$seconds = 15) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        $dialog = Find-Raw $root {
            param($e)
            $e.Current.ControlType -eq [System.Windows.Automation.ControlType]::Window -and
            $e.Current.ClassName -eq '#32770' -and
            ($e.Current.Name -eq 'Open' -or $e.Current.Name -eq 'Öffnen')
        }
        if (-not $dialog) { return $true }
        Start-Sleep -Milliseconds 250
    }
    return $false
}

function Invoke-PickerImport($root, [string[]]$paths) {
    $import = $null
    $deadline = (Get-Date).AddSeconds(15)
    while ((Get-Date) -lt $deadline -and -not $import) {
        $import = Find-ById $root 'ImportButton'
        if (-not $import) { Start-Sleep -Milliseconds 300 }
    }
    if (-not $import) { throw 'The Import button was not found.' }
    $deadline = (Get-Date).AddSeconds(30)
    while ((Get-Date) -lt $deadline -and -not $import.Current.IsEnabled) {
        Start-Sleep -Milliseconds 300
        $import = Find-ById $root 'ImportButton'
    }
    if (-not $import.Current.IsEnabled) { throw 'The Import button did not become enabled again.' }

    Invoke-Element $import
    $dialog = Wait-NativeDialog $root
    if (-not $dialog) { throw 'The native file picker did not open.' }

    Set-NativePickerFiles $dialog $paths
    Submit-NativeDialog $dialog
    if (-not (Wait-DialogClosed $root)) {
        throw 'The native file picker did not close. The selected files were probably rejected.'
    }
}

function Wait-ImportSummary($root, [string]$pattern, [int]$seconds = 20) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        $summary = Find-Text $root $pattern
        if ($summary) { return $summary.Current.Name }
        Start-Sleep -Milliseconds 300
    }
    return $null
}

$projectRoot = (Resolve-Path '.').Path
$appPath = (Resolve-Path $App).Path
$catalogPath = Join-Path $projectRoot $Catalog
$thumbsPath = Join-Path $projectRoot $Thumbs
$outPath = Join-Path $projectRoot $Out
$screenshotPath = Join-Path $projectRoot $Screenshot
$script:beforeOpenPath = Join-Path $projectRoot 'artifacts/phase3/ui_picker/before_open.png'

Get-Process OnyxStudio.App -ErrorAction SilentlyContinue | Stop-Process -Force
Get-Process PickerHost -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 800

foreach ($path in @($catalogPath, $thumbsPath)) {
    if (Test-Path -LiteralPath $path) {
        Remove-Item -LiteralPath $path -Recurse -Force
    }
}
New-Item -ItemType Directory -Path (Split-Path -Parent $catalogPath) -Force | Out-Null
New-Item -ItemType Directory -Path $thumbsPath -Force | Out-Null
New-Item -ItemType Directory -Path (Split-Path -Parent $outPath) -Force | Out-Null
New-Item -ItemType Directory -Path (Split-Path -Parent $screenshotPath) -Force | Out-Null

$selectedFiles = @($Files | ForEach-Object { (Resolve-Path $_).Path })
if ($selectedFiles.Count -lt 2) {
    throw 'The picker test needs at least two files for multi-select.'
}

$started = Get-Date
$process = Start-Process -FilePath $appPath -WorkingDirectory $projectRoot -PassThru -ArgumentList @(
    '--catalog', $catalogPath,
    '--thumbs', $thumbsPath
)

$result = [ordered]@{
    started = $started.ToString('o')
    appStarted = $false
    importButtonFound = $false
    pickerOpened = $false
    pickerProcessId = $null
    filesSelected = $selectedFiles.Count
    importCompleted = $false
    importSummary = $null
    assetTilesFound = @()
    duplicateImportCompleted = $false
    duplicateSummary = $null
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

    $import = Find-ById $root 'ImportButton'
    if (-not $import) { throw 'The Import button was not found.' }
    $result.importButtonFound = $true

    $deadline = (Get-Date).AddSeconds(30)
    while ((Get-Date) -lt $deadline -and -not $import.Current.IsEnabled) {
        Start-Sleep -Milliseconds 300
        $import = Find-ById $root 'ImportButton'
    }
    if (-not $import.Current.IsEnabled) { throw 'The Import button did not become enabled.' }

    Invoke-Element $import
    $dialog = Wait-NativeDialog $root
    if (-not $dialog) { throw 'The native file picker did not open.' }
    $result.pickerOpened = $true
    $picker = Get-Process PickerHost -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($picker) { $result.pickerProcessId = $picker.Id }

    Set-NativePickerFiles $dialog $selectedFiles
    Submit-NativeDialog $dialog
    if (-not (Wait-DialogClosed $root)) {
        throw 'The native file picker did not close. The selected files were probably rejected.'
    }

    $summaryPattern = '^' + $selectedFiles.Count + ' imported.*0 failed'
    $summaryText = Wait-ImportSummary $root $summaryPattern
    if (-not $summaryText) { throw 'The import did not report a summary.' }
    $result.importSummary = $summaryText
    $result.importCompleted = $summaryText -match ('^' + $selectedFiles.Count + '\s+imported') -and
        $summaryText -match '0\s+failed'

    foreach ($file in $selectedFiles) {
        $name = [System.IO.Path]::GetFileName($file)
        $text = Find-Text $root ([regex]::Escape($name))
        if ($text) {
            $result.assetTilesFound += $name
        }
    }

    Invoke-PickerImport $root $selectedFiles
    $duplicatePattern = '^0 imported.*' + $selectedFiles.Count + ' duplicates.*0 failed'
    $duplicateText = Wait-ImportSummary $root $duplicatePattern
    if (-not $duplicateText) {
        $duplicateText = Wait-ImportSummary $root '\d+ imported.*\d+ duplicates.*\d+ failed' 5
    }
    $result.duplicateSummary = $duplicateText
    $result.duplicateImportCompleted = [bool]($duplicateText -match '^0 imported' -and
        $duplicateText -match "$($selectedFiles.Count) duplicates")

    Start-Sleep -Milliseconds 800

    if (-not $result.importCompleted) {
        throw 'The first import did not import every selected file without errors.'
    }
    if ($result.assetTilesFound.Count -ne $selectedFiles.Count) {
        throw 'Not every imported file appeared in the asset library.'
    }
    if (-not $result.duplicateImportCompleted) {
        throw 'The duplicate import was not reported as duplicates.'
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
