<#
.SYNOPSIS
    OFMT Windows test checklist runner for the PC-only items (points 1, 3, 4, 5).

.DESCRIPTION
    Runs the mechanical checks on a Windows PC: solution build (including the WinUI app),
    the full test suite, the engine-independent CLI self-test, the existing Windows smoke
    test and the presence of ofmt.exe. It writes report.md with the results and a manual
    checklist that matches docs\WINDOWS_TEST_CHECKLIST.md.

    Run from the repository root:
        powershell -NoProfile -ExecutionPolicy Bypass -File scripts\windows-test-checklist.ps1

.PARAMETER Configuration
    Build configuration. Default: Release.

.PARAMETER SkipBuild
    Skip "dotnet build" and use the existing build output.

.PARAMETER SkipTests
    Skip "dotnet test".

.PARAMETER RunReleaseBuild
    Also run scripts\build-release.ps1 (win-x64 self-contained single-file ofmt.exe).

.PARAMETER ReportDirectory
    Where the report and logs are written. Default: <repo>\artifacts\windows-test-checklist.
#>
[CmdletBinding()]
param(
    [string]$Configuration = "Release",
    [switch]$SkipBuild,
    [switch]$SkipTests,
    [switch]$RunReleaseBuild,
    [string]$ReportDirectory = ""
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
    Write-Host (("[{0}] {1}: {2}" -f $Status, $Name, $Detail))
}

function Invoke-Tool {
    param(
        [string]$FilePath,
        [string[]]$Arguments,
        [string]$LogPath
    )
    Write-Host (">> {0} {1}" -f $FilePath, ($Arguments -join " "))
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

$repoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot "..")).Path
if ([string]::IsNullOrWhiteSpace($ReportDirectory)) {
    $ReportDirectory = Join-Path $repoRoot "artifacts\windows-test-checklist"
}
if (-not [System.IO.Path]::IsPathRooted($ReportDirectory)) {
    $ReportDirectory = Join-Path $repoRoot $ReportDirectory
}
New-Item -ItemType Directory -Force -Path $ReportDirectory | Out-Null
$ReportDirectory = (Resolve-Path -LiteralPath $ReportDirectory).Path

Write-Host "============================================================"
Write-Host " OFMT - Windows test checklist (points 1, 3, 4, 5)"
Write-Host " Repository : $repoRoot"
Write-Host " Report dir : $ReportDirectory"
Write-Host " Config     : $Configuration"
Write-Host "============================================================"

$solutionPath = Join-Path $repoRoot "OFMT.slnx"
$testsProject = Join-Path $repoRoot "tests\Ofmt.Tests\Ofmt.Tests.csproj"
$smokeScript = Join-Path $repoRoot "scripts\windows-smoke.ps1"
$releaseScript = Join-Path $repoRoot "scripts\build-release.ps1"
$cliDll = Join-Path $repoRoot ("src\Ofmt.Cli\bin\" + $Configuration + "\net10.0-windows\ofmt.dll")
$appExe = Join-Path $repoRoot ("src\Ofmt.App\bin\" + $Configuration + "\net10.0-windows10.0.19041.0\win-x64\ofmt.exe")

$missing = @()
foreach ($required in @($solutionPath, $testsProject, $smokeScript)) {
    if (-not (Test-Path -LiteralPath $required)) { $missing += $required }
}
if ($missing.Count -gt 0) {
    Add-Check "required files" "FAIL" ("Missing: " + ($missing -join ", "))
} else {
    Add-Check "required files" "PASS" "OFMT.slnx, Ofmt.Tests.csproj and windows-smoke.ps1 found"
}

$hostNote = "non-Windows host: Windows targeting is enabled"
if ($IsWindows -or $env:OS -eq "Windows_NT") { $hostNote = "native Windows" }
Add-Check "host" "PASS" ($hostNote + ", PowerShell " + $PSVersionTable.PSVersion.ToString())

$dotnetCommand = Get-Command dotnet -ErrorAction SilentlyContinue
$dotnetPath = $null
if ($null -eq $dotnetCommand) {
    Add-Check "dotnet SDK" "FAIL" "dotnet not found on PATH. Install the .NET 10 SDK from https://dotnet.microsoft.com/download."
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
        Add-Check "dotnet SDK" "WARN" ("dotnet " + $dotnetVersion + " found; OFMT targets .NET 10.")
    } else {
        Add-Check "dotnet SDK" "FAIL" "dotnet --version failed."
    }
}

# 1. Build solution including WinUI app and CLI.
if ($SkipBuild) {
    Add-Check "build" "WARN" "-SkipBuild was set; using existing build output."
} elseif ($null -eq $dotnetPath) {
    Add-Check "build" "FAIL" "Skipped because dotnet is missing."
} else {
    $buildArgs = @("build", $solutionPath, "-c", $Configuration, "--nologo", "-p:EnableWindowsTargeting=true")
    $buildCode = Invoke-Tool -FilePath $dotnetPath -Arguments $buildArgs -LogPath (Join-Path $ReportDirectory "build.log")
    if ($buildCode -eq 0) {
        Add-Check "build" "PASS" ("dotnet build OFMT.slnx -c " + $Configuration)
    } else {
        Add-Check "build" "FAIL" ("dotnet build failed (exit " + $buildCode + "). See build.log.")
    }
}

# 2. Full test suite (on Windows all tests, including the 5 Assimp tests, must pass).
if ($SkipTests) {
    Add-Check "tests" "WARN" "-SkipTests was set."
} elseif ($null -eq $dotnetPath) {
    Add-Check "tests" "FAIL" "Skipped because dotnet is missing."
} else {
    $testArgs = @("test", $testsProject, "-c", $Configuration, "-p:EnableWindowsTargeting=true", "--no-build", "--nologo", "--logger", "console;verbosity=minimal")
    $testCode = Invoke-Tool -FilePath $dotnetPath -Arguments $testArgs -LogPath (Join-Path $ReportDirectory "tests.log")
    if ($testCode -eq 0) {
        Add-Check "tests" "PASS" "dotnet test passed"
    } else {
        Add-Check "tests" "FAIL" ("dotnet test failed (exit " + $testCode + "). See tests.log.")
    }
}

# 3. CLI self-test.
if (Test-Path -LiteralPath $cliDll) {
    $dotnetExe = "dotnet"
    if ($null -ne $dotnetPath) { $dotnetExe = $dotnetPath }
    $selftestJson = Join-Path $ReportDirectory "selftest.json"
    $selftestCode = Invoke-Tool -FilePath $dotnetExe -Arguments @($cliDll, "selftest", "--json", $selftestJson) -LogPath (Join-Path $ReportDirectory "selftest.log")
    if ($selftestCode -eq 0 -and (Test-Path -LiteralPath $selftestJson)) {
        Add-Check "cli selftest" "PASS" ("selftest passed: " + $selftestJson)
    } else {
        Add-Check "cli selftest" "FAIL" ("selftest failed (exit " + $selftestCode + "). See selftest.log.")
    }
} else {
    Add-Check "cli selftest" "FAIL" ("CLI not found at " + $cliDll + ". Build first.")
}

# 4. Existing Windows smoke test (paths, tools, cook dry-run).
if (Test-Path -LiteralPath $smokeScript) {
    $smokeReportDir = Join-Path $ReportDirectory "smoke"
    $smokeArgs = @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", $smokeScript, "-Configuration", $Configuration, "-SkipBuild", "-ReportDirectory", $smokeReportDir)
    $smokeCode = Invoke-Tool -FilePath "powershell" -Arguments $smokeArgs -LogPath (Join-Path $ReportDirectory "smoke.log")
    if ($smokeCode -eq 0) {
        Add-Check "windows smoke" "PASS" ("windows-smoke.ps1 passed: " + $smokeReportDir)
    } else {
        Add-Check "windows smoke" "FAIL" ("windows-smoke.ps1 failed (exit " + $smokeCode + "). See smoke.log.")
    }
} else {
    Add-Check "windows smoke" "WARN" "scripts\windows-smoke.ps1 not found."
}

# 5. App executable.
if (Test-Path -LiteralPath $appExe) {
    Add-Check "app exe" "PASS" ("ofmt.exe found: " + $appExe)
} else {
    Add-Check "app exe" "FAIL" ("ofmt.exe not found at " + $appExe + ". Check the WinUI build in build.log.")
}

# 6. Optional release build.
if ($RunReleaseBuild) {
    if (Test-Path -LiteralPath $releaseScript) {
        $releaseArgs = @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", $releaseScript)
        $releaseCode = Invoke-Tool -FilePath "powershell" -Arguments $releaseArgs -LogPath (Join-Path $ReportDirectory "release-build.log")
        if ($releaseCode -eq 0) {
            Add-Check "release build" "PASS" "scripts\build-release.ps1 passed; see release\."
        } else {
            Add-Check "release build" "FAIL" ("scripts\build-release.ps1 failed (exit " + $releaseCode + "). See release-build.log.")
        }
    } else {
        Add-Check "release build" "FAIL" "scripts\build-release.ps1 not found."
    }
} else {
    Add-Check "release build" "WARN" "Not run (-RunReleaseBuild not set). Run it separately for the single-file release check."
}

# ---------------------------------------------------------------------------
# Report (ASCII/UTF-8 safe under Windows PowerShell 5.1)
# ---------------------------------------------------------------------------
$reportPath = Join-Path $ReportDirectory "report.md"
$lines = @()
$lines += "# OFMT Windows test checklist report"
$lines += ""
$lines += "- Date: " + (Get-Date -Format "yyyy-MM-dd HH:mm:ss")
$lines += "- Host: " + $hostNote + ", PowerShell " + $PSVersionTable.PSVersion.ToString()
$lines += "- Configuration: " + $Configuration
$lines += "- Repo: " + $repoRoot
$lines += "- Result: " + $(if ($script:Failures -eq 0) { "PASS" } else { "FAIL" }) + " (" + $script:Failures + " failed, " + $script:Warnings + " warnings)"
$lines += ""
$lines += "## Automated checks"
$lines += ""
$lines += "| Check | Status | Detail |"
$lines += "|---|---|---|"
foreach ($check in $script:Checks) {
    $lines += "| " + $check.name + " | " + $check.status + " | " + ($check.detail -replace "\|", "/") + " |"
}
$lines += ""
$lines += "## Manual checklist (points 1, 3, 4, 5)"
$lines += ""
$lines += "See docs\WINDOWS_TEST_CHECKLIST.md for the full steps. Tick after testing on the real PC:"
$lines += ""
$lines += "- [ ] Point 1: WinUI app starts, OFMT branding, settings persist, legacy migration/sidecar fallback works"
$lines += "- [ ] Point 3: real WinUI workflows (Settings, UAsset Workbench, DataTable editor, Stat editor, Item Studio, Custom Items)"
$lines += "- [ ] Point 4: real Blender FBX/PSK/PSA, Unreal 4.26 cook, repak/retoc pack/unpack/zen, deploy + rollback"
$lines += "- [ ] Point 5: real 14.60 weapon properties + Description/AmmoData names, real Athena season tables, custom pack in local client"
$lines += "- [ ] Follow-up notes recorded (point number, file/log, screenshot)"
$lines | Set-Content -Path $reportPath -Encoding UTF8

Write-Host ""
Write-Host ("Report: " + $reportPath)
if ($script:Failures -gt 0) {
    Write-Host ("FAILED: " + $script:Failures + " check(s) failed. See logs in " + $ReportDirectory)
    exit 1
}
Write-Host ("PASS: " + $script:Checks.Count + " automated check(s), " + $script:Warnings + " warning(s).")
Write-Host "Next: complete the manual checklist in docs\WINDOWS_TEST_CHECKLIST.md."
exit 0
