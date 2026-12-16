<#
.SYNOPSIS
    Onyx Studio Windows smoke test.

.DESCRIPTION
    Builds the solution, runs the engine-independent CLI self-test, checks the most
    important files and paths and writes a short report. No Unreal Engine, no Fortnite
    installation and no admin rights are needed.

    Run from the repository root:
        powershell -NoProfile -ExecutionPolicy Bypass -File scripts\windows-smoke.ps1
    or simply double-click / run:
        scripts\windows-smoke.cmd

.PARAMETER Configuration
    Build configuration. Default: Release.

.PARAMETER SkipBuild
    Skip "dotnet build" and test the existing build output.

.PARAMETER ReportDirectory
    Where the report and logs are written. Default: <repo>\artifacts\windows-smoke.

.PARAMETER KeepArtifacts
    Keep the temporary self-test files (passed to "selftest --keep").

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File scripts\windows-smoke.ps1 -Configuration Release
#>
[CmdletBinding()]
param(
    [string]$Configuration = "Release",
    [switch]$SkipBuild,
    [string]$ReportDirectory = "",
    [switch]$KeepArtifacts
)

$ErrorActionPreference = "Stop"

$script:Failures = 0
$script:Warnings = 0
$script:Checks = @()

function Add-Check {
    param(
        [string]$Name,
        [string]$Status,
        [string]$Detail
    )
    $entry = [pscustomobject]@{ name = $Name; status = $Status; detail = $Detail }
    $script:Checks += $entry
    if ($Status -eq "FAIL") { $script:Failures++ }
    if ($Status -eq "WARN") { $script:Warnings++ }
    Write-Host ("[{0}] {1}: {2}" -f $Status, $Name, $Detail)
}

function Invoke-Tool {
    param(
        [string]$FilePath,
        [string[]]$Arguments,
        [string]$LogPath
    )
    Write-Host (">> {0} {1}" -f $FilePath, ($Arguments -join " "))
    # Windows PowerShell 5.1 turns native stderr into a terminating error when
    # $ErrorActionPreference is Stop. Native tools write normal messages to stderr
    # (for example "items cook --dry-run" without configured paths), so relax the
    # preference only while the native command runs and rely on its exit code.
    $previousErrorAction = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try {
        $lines = & $FilePath @Arguments 2>&1 | ForEach-Object { "$_" }
        $code = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $previousErrorAction
    }
    if ($null -eq $code) { $code = 0 }
    $lines | Set-Content -Path $LogPath -Encoding UTF8
    if ($lines.Count -gt 0) {
        $lines | ForEach-Object { Write-Host ("   " + $_) }
    }
    return $code
}

function Find-FirstFile {
    param([string]$Root, [string]$Pattern)
    if (-not (Test-Path -LiteralPath $Root)) { return $null }
    $items = @(Get-ChildItem -LiteralPath $Root -Filter $Pattern -Recurse -File -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending)
    if ($items.Count -eq 0) { return $null }
    return $items[0].FullName
}

# ---------------------------------------------------------------------------
# Paths
# ---------------------------------------------------------------------------
$repoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot "..")).Path
if ([string]::IsNullOrWhiteSpace($ReportDirectory)) {
    $ReportDirectory = Join-Path $repoRoot "artifacts\windows-smoke"
}
if (-not [System.IO.Path]::IsPathRooted($ReportDirectory)) {
    $ReportDirectory = Join-Path $repoRoot $ReportDirectory
}
New-Item -ItemType Directory -Force -Path $ReportDirectory | Out-Null
$ReportDirectory = (Resolve-Path -LiteralPath $ReportDirectory).Path

Write-Host "============================================================"
Write-Host " Onyx Studio - Windows smoke test"
Write-Host " Repository : $repoRoot"
Write-Host " Report dir : $ReportDirectory"
Write-Host " Config     : $Configuration"
Write-Host "============================================================"

# ---------------------------------------------------------------------------
# 1. Required files and dotnet
# ---------------------------------------------------------------------------
$solutionPath = Join-Path $repoRoot "OnyxStudio.slnx"
$appProject = Join-Path $repoRoot "src\OnyxStudio.App\OnyxStudio.App.csproj"
$cliProject = Join-Path $repoRoot "src\OnyxStudio.Cli\OnyxStudio.Cli.csproj"
$missingFiles = @()
foreach ($required in @($solutionPath, $appProject, $cliProject)) {
    if (-not (Test-Path -LiteralPath $required)) { $missingFiles += $required }
}
if ($missingFiles.Count -gt 0) {
    Add-Check "required files" "FAIL" ("Missing: " + ($missingFiles -join ", "))
} else {
    Add-Check "required files" "PASS" "OnyxStudio.slnx, OnyxStudio.App.csproj and OnyxStudio.Cli.csproj found"
}

$dotnetCommand = Get-Command dotnet -ErrorAction SilentlyContinue
$dotnetPath = $null
if ($null -eq $dotnetCommand) {
    Add-Check "dotnet SDK" "FAIL" "dotnet was not found on PATH. Install the .NET 10 SDK from https://dotnet.microsoft.com/download and open a new terminal."
} else {
    $dotnetPath = $dotnetCommand.Source
    $previousErrorAction = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try {
        $dotnetVersion = (& $dotnetPath --version 2>&1 | Out-String).Trim()
        $dotnetVersionCode = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $previousErrorAction
    }
    if ($null -eq $dotnetVersionCode) { $dotnetVersionCode = 0 }
    if ($dotnetVersionCode -eq 0 -and $dotnetVersion -match "^10\.") {
        Add-Check "dotnet SDK" "PASS" ("dotnet " + $dotnetVersion + " (" + $dotnetPath + ")")
    } elseif ($dotnetVersionCode -eq 0) {
        Add-Check "dotnet SDK" "WARN" ("dotnet " + $dotnetVersion + " found; Onyx Studio targets .NET 10.")
    } else {
        Add-Check "dotnet SDK" "FAIL" "dotnet --version failed. Reinstall the .NET 10 SDK."
    }
}

$platformNote = "native Windows"
if (-not $IsWindows -and $env:OS -ne "Windows_NT") {
    $platformNote = "non-Windows host: Windows targeting is enabled"
}
Add-Check "host" "PASS" ($platformNote + ", PowerShell " + $PSVersionTable.PSVersion.ToString())

# ---------------------------------------------------------------------------
# 2. Build the solution
# ---------------------------------------------------------------------------
$cliDll = Join-Path $repoRoot ("src\OnyxStudio.Cli\bin\" + $Configuration + "\net10.0-windows\OnyxStudio.Cli.dll")
$appExe = Join-Path $repoRoot ("src\OnyxStudio.App\bin\" + $Configuration + "\net10.0-windows10.0.19041.0\win-x64\OnyxStudio.App.exe")
$buildLog = Join-Path $ReportDirectory "build.log"
$buildOk = $false

if ($SkipBuild) {
    Add-Check "build" "WARN" "-SkipBuild was set; using the existing build output."
    $buildOk = (Test-Path -LiteralPath $cliDll)
    if (-not $buildOk) {
        Add-Check "build output" "FAIL" ("CLI not found at " + $cliDll + ". Run without -SkipBuild.")
    }
} elseif ($null -eq $dotnetPath) {
    Add-Check "build" "FAIL" "Skipped because dotnet is missing."
} elseif (-not (Test-Path -LiteralPath $solutionPath)) {
    Add-Check "build" "FAIL" ("Solution not found: " + $solutionPath)
} else {
    $buildArgs = @("build", $solutionPath, "-c", $Configuration, "--nologo", "-p:EnableWindowsTargeting=true")
    $buildCode = Invoke-Tool -FilePath $dotnetPath -Arguments $buildArgs -LogPath $buildLog
    if ($buildCode -eq 0) {
        $buildOk = $true
        Add-Check "build" "PASS" ("dotnet build OnyxStudio.slnx -c " + $Configuration + " succeeded (log: " + $buildLog + ")")
    } else {
        Add-Check "build" "FAIL" ("dotnet build failed with exit code " + $buildCode + ". Read " + $buildLog + " and docs\TROUBLESHOOTING.md.")
    }
}

# ---------------------------------------------------------------------------
# 3. Build output and important paths
# ---------------------------------------------------------------------------
if (-not (Test-Path -LiteralPath $cliDll)) {
    $foundCli = Find-FirstFile -Root (Join-Path $repoRoot "src\OnyxStudio.Cli\bin") -Pattern "OnyxStudio.Cli.dll"
    if ($null -ne $foundCli) { $cliDll = $foundCli }
}
if (Test-Path -LiteralPath $cliDll) {
    Add-Check "CLI output" "PASS" $cliDll
} else {
    Add-Check "CLI output" "FAIL" ("OnyxStudio.Cli.dll not found under src\OnyxStudio.Cli\bin. Build the CLI project first.")
}

if (-not (Test-Path -LiteralPath $appExe)) {
    $foundApp = Find-FirstFile -Root (Join-Path $repoRoot "src\OnyxStudio.App\bin") -Pattern "OnyxStudio.App.exe"
    if ($null -ne $foundApp) { $appExe = $foundApp }
}
if (Test-Path -LiteralPath $appExe) {
    Add-Check "App output" "PASS" $appExe
} else {
    Add-Check "App output" "WARN" ("OnyxStudio.App.exe was not found under src\OnyxStudio.App\bin. Check the build log, then start the app with: dotnet run --project src\OnyxStudio.App\OnyxStudio.App.csproj -c " + $Configuration)
}

$settingsPath = Join-Path $env:LOCALAPPDATA "OnyxStudio\settings.json"
if (Test-Path -LiteralPath $settingsPath) {
    try {
        $settings = Get-Content -LiteralPath $settingsPath -Raw -Encoding UTF8 | ConvertFrom-Json
        $setFields = @()
        foreach ($name in @("UnrealEditorPath", "UnrealProjectPath", "GameBuildPath", "PaksFolder", "ExportRoot", "WorkspaceRoot", "MappingsPath")) {
            $value = $settings.$name
            if (-not [string]::IsNullOrWhiteSpace([string]$value)) { $setFields += $name }
        }
        $overrideCount = 0
        if ($null -ne $settings.MapStructTypeOverrides) {
            $overrideCount = @($settings.MapStructTypeOverrides.PSObject.Properties).Count
        }
        $detail = "Found " + $settingsPath + ". Set paths: " + $(if ($setFields.Count -gt 0) { $setFields -join ", " } else { "none yet" }) + ". Map struct type overrides: " + $overrideCount + "."
        Add-Check "settings file" "PASS" $detail
    } catch {
        Add-Check "settings file" "WARN" ("Found " + $settingsPath + " but it could not be parsed: " + $_.Exception.Message + ". Open Settings in the app and press SAVE SETTINGS to rewrite it.")
    }
} else {
    Add-Check "settings file" "WARN" ("No settings file yet at " + $settingsPath + ". Start the app once, open SETTINGS, set your paths and press SAVE SETTINGS.")
}

# ---------------------------------------------------------------------------
# 4. CLI checks
# ---------------------------------------------------------------------------
$selftestJson = Join-Path $ReportDirectory "selftest.json"
$selftestLog = Join-Path $ReportDirectory "selftest.log"
$toolsLog = Join-Path $ReportDirectory "tools.log"
$cookLog = Join-Path $ReportDirectory "cook-dry-run.log"

if ($null -eq $dotnetPath) {
    Add-Check "selftest" "FAIL" "Skipped because dotnet is missing."
} elseif (-not (Test-Path -LiteralPath $cliDll)) {
    Add-Check "selftest" "FAIL" "Skipped because the CLI build output is missing."
} else {
    $selftestArgs = @($cliDll, "selftest", "--json", $selftestJson)
    if ($KeepArtifacts) { $selftestArgs += "--keep" }
    $selftestCode = Invoke-Tool -FilePath $dotnetPath -Arguments $selftestArgs -LogPath $selftestLog
    if ($selftestCode -eq 0 -and (Test-Path -LiteralPath $selftestJson)) {
        try {
            $st = Get-Content -LiteralPath $selftestJson -Raw -Encoding UTF8 | ConvertFrom-Json
            Add-Check "selftest" "PASS" ("passed=" + $st.passed + ", failed=" + $st.failed + ", total=" + $st.total + " (report: " + $selftestJson + ")")
        } catch {
            Add-Check "selftest" "PASS" ("exit code 0 (report could not be parsed: " + $_.Exception.Message + ")")
        }
    } elseif ($selftestCode -eq 0) {
        Add-Check "selftest" "PASS" "exit code 0 (JSON report missing)"
    } else {
        $summary = "exit code " + $selftestCode
        if (Test-Path -LiteralPath $selftestJson) {
            try {
                $st = Get-Content -LiteralPath $selftestJson -Raw -Encoding UTF8 | ConvertFrom-Json
                $failedNames = @($st.checks | Where-Object { -not $_.passed } | ForEach-Object { $_.name })
                $summary = "passed=" + $st.passed + ", failed=" + $st.failed + " (" + ($failedNames -join ", ") + ")"
            } catch { }
        }
        Add-Check "selftest" "FAIL" ($summary + ". Read " + $selftestLog + " and docs\TROUBLESHOOTING.md, then run the script again.")
    }

    $helpCode = Invoke-Tool -FilePath $dotnetPath -Arguments @($cliDll, "--help") -LogPath (Join-Path $ReportDirectory "cli-help.log")
    if ($helpCode -eq 0) {
        Add-Check "CLI start" "PASS" "OnyxStudio.Cli.dll --help exited with 0"
    } else {
        Add-Check "CLI start" "FAIL" ("--help failed with exit code " + $helpCode + ". Rebuild the CLI and check that the .NET 10 desktop runtime is installed.")
    }

    $toolsCode = Invoke-Tool -FilePath $dotnetPath -Arguments @($cliDll, "items", "tools") -LogPath $toolsLog
    if ($toolsCode -eq 0) {
        Add-Check "tool detection" "PASS" ("items tools succeeded (log: " + $toolsLog + ")")
    } else {
        Add-Check "tool detection" "WARN" ("items tools exited with " + $toolsCode + ". Open SETTINGS > PATHS & TOOLS and use DETECT TOOLS or BROWSE (log: " + $toolsLog + ").")
    }

    $cookCode = Invoke-Tool -FilePath $dotnetPath -Arguments @($cliDll, "items", "cook", "--dry-run") -LogPath $cookLog
    if ($cookCode -eq 0) {
        Add-Check "cook dry-run" "PASS" ("items cook --dry-run succeeded; the Unreal command line is visible in " + $cookLog)
    } else {
        Add-Check "cook dry-run" "WARN" ("items cook --dry-run exited with " + $cookCode + ". This is expected before Unreal editor and .uproject paths are set; read " + $cookLog + " and set them in SETTINGS > PATHS & TOOLS.")
    }
}

# ---------------------------------------------------------------------------
# 5. Report
# ---------------------------------------------------------------------------
$generated = (Get-Date).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")
$status = "PASS"
if ($script:Warnings -gt 0 -and $script:Failures -eq 0) { $status = "PASS WITH WARNINGS" }
if ($script:Failures -gt 0) { $status = "FAIL" }

$reportObject = [pscustomobject]@{
    tool = "scripts/windows-smoke.ps1"
    generatedUtc = $generated
    repository = $repoRoot
    configuration = $Configuration
    computer = $env:COMPUTERNAME
    powershell = $PSVersionTable.PSVersion.ToString()
    status = $status
    failures = $script:Failures
    warnings = $script:Warnings
    checks = $script:Checks
    logs = [pscustomobject]@{
        build = $buildLog
        selftest = $selftestLog
        selftestJson = $selftestJson
        tools = $toolsLog
        cookDryRun = $cookLog
    }
}

$jsonReportPath = Join-Path $ReportDirectory "smoke-report.json"
$textReportPath = Join-Path $ReportDirectory "report.txt"
$reportObject | ConvertTo-Json -Depth 6 | Set-Content -Path $jsonReportPath -Encoding UTF8

$textLines = @()
$textLines += "Onyx Studio - Windows smoke report"
$textLines += "Generated (UTC): $generated"
$textLines += "Repository: $repoRoot"
$textLines += "Configuration: $Configuration"
$textLines += "Computer: $($env:COMPUTERNAME)   PowerShell: $($PSVersionTable.PSVersion)"
$textLines += "Status: $status   Failures: $script:Failures   Warnings: $script:Warnings"
$textLines += ""
foreach ($check in $script:Checks) {
    $textLines += ("[{0}] {1}: {2}" -f $check.status, $check.name, $check.detail)
}
$textLines += ""
$textLines += "Selftest JSON : $selftestJson"
$textLines += "Selftest log  : $selftestLog"
$textLines += "Build log     : $buildLog"
$textLines += ""
$textLines += "Next steps in the app (details: docs\WINDOWS_SMOKE_TEST.md):"
$textLines += "  1. Start Onyx Studio (src\OnyxStudio.App\bin\$Configuration\...\OnyxStudio.App.exe)."
$textLines += "  2. SETTINGS > PATHS & TOOLS: check your paths, press SAVE SETTINGS."
$textLines += "  3. SETTINGS > UASSET WORKBENCH: choose expand mode, remember expand/collapse, hide read-only rows."
$textLines += "  4. UASSET WORKBENCH: OPEN an asset, change a value, UNDO, REDO, SAVE COPY AS."
$textLines += "  5. UASSET WORKBENCH: edit MAP STRUCT TYPE OVERRIDES, REPLACE REFERENCES, COPY/PASTE ENTRY between two assets."
$textLines += "  6. UASSET WORKBENCH: open the CONTAINER tab and check NAMES, IMPORTS, EXPORTS, SOFT OBJECT PATHS."
$textLines += "  7. PATCH .USMAP: choose a .usmap and an output copy, patch the UE4 version and reopen the copy."
$textLines += "  8. ITEM STUDIO: scan a fixture, press BUILD PACKAGE; only with Unreal set up: items cook --dry-run and COOK."
$textLines | Set-Content -Path $textReportPath -Encoding UTF8

Write-Host ""
Write-Host "============================================================"
Write-Host ("Status: {0}   Failures: {1}   Warnings: {2}" -f $status, $script:Failures, $script:Warnings)
Write-Host "Report (text): $textReportPath"
Write-Host "Report (JSON): $jsonReportPath"
Write-Host "============================================================"
Write-Host "Next steps in the app: see docs\WINDOWS_SMOKE_TEST.md or the end of report.txt."
Write-Host "Selftest failed? Read docs\TROUBLESHOOTING.md and the selftest log."

if ($script:Failures -gt 0) { exit 1 }
exit 0
