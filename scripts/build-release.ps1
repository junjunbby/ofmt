<#
.SYNOPSIS
    Builds the self-contained single-file OFMT Windows x64 executable.

.DESCRIPTION
    Publishes the WinUI app (ofmt.exe) as a self-contained single-file executable for win-x64,
    verifies that the publish folder contains only ofmt.exe, and copies it to release\.

.PARAMETER Configuration
    Build configuration. Default: Release.

.PARAMETER OutputDirectory
    Output directory for ofmt.exe. Default: <repo>\release.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build-release.ps1
#>
[CmdletBinding()]
param(
    [string]$Configuration = "Release",
    [string]$OutputDirectory = ""
)

$ErrorActionPreference = "Stop"

$repoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot "..")).Path
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $repoRoot "release"
}
$publishRoot = Join-Path $repoRoot "publish"
$appDir = Join-Path $publishRoot "ofmt-win-x64"

$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if ($null -eq $dotnet) {
    throw "dotnet was not found. Install the .NET 10 SDK: https://dotnet.microsoft.com/download"
}

Write-Host ">> Restoring WinUI app (win-x64)"
& $dotnet.Source restore (Join-Path $repoRoot "src\Ofmt.App\Ofmt.App.csproj") -r win-x64 --nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed with exit code $LASTEXITCODE." }

if (Test-Path -LiteralPath $appDir) {
    Remove-Item -LiteralPath $appDir -Recurse -Force
}

Write-Host ">> Publishing self-contained single-file WinUI app (win-x64)"
& $dotnet.Source publish (Join-Path $repoRoot "src\Ofmt.App\Ofmt.App.csproj") `
    -c $Configuration -r win-x64 --self-contained true `
    -p:Platform=x64 `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -p:WindowsAppSDKSelfContained=true -p:WindowsPackageType=None -p:EnableMsixTooling=true `
    -p:IncludeAllContentForSelfExtract=true `
    -p:PublishReadyToRun=false -p:PublishTrimmed=false -p:DebugType=None -p:DebugSymbols=false `
    -o $appDir --nologo
if ($LASTEXITCODE -ne 0) { throw "App publish failed with exit code $LASTEXITCODE." }

$appExe = Join-Path $appDir "ofmt.exe"
if (-not (Test-Path -LiteralPath $appExe)) { throw "Missing single-file executable: $appExe" }
$entries = @(Get-ChildItem -LiteralPath $appDir -Force)
$unexpected = @($entries | Where-Object { $_.Name -ne "ofmt.exe" })
if ($unexpected.Count -gt 0) {
    $names = ($entries | ForEach-Object { $_.Name }) -join ", "
    throw "Expected only ofmt.exe in $appDir, found: $names"
}

New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$releaseExe = Join-Path $OutputDirectory "ofmt.exe"
Copy-Item -LiteralPath $appExe -Destination $releaseExe -Force
$file = Get-Item -LiteralPath $releaseExe
$sha256 = (Get-FileHash -LiteralPath $releaseExe -Algorithm SHA256).Hash.ToLowerInvariant()

[pscustomobject]@{
    Exe = $releaseExe
    PublishedExe = $appExe
    SizeBytes = $file.Length
    Sha256 = $sha256
} | Format-List
Write-Host "$sha256  ofmt.exe"
