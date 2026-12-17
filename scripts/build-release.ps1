<#
.SYNOPSIS
    Builds self-contained OFMT Windows x64 release archives.

.DESCRIPTION
    Publishes the WinUI app (ofmt.exe) and CLI (ofmt.exe/ofmt.dll) self-contained for win-x64,
    verifies that ofmt.exe exists, creates zip archives and SHA-256 checksums under release/.

.PARAMETER Configuration
    Build configuration. Default: Release.

.PARAMETER OutputDirectory
    Output directory for zip archives and SHA256SUMS.txt. Default: <repo>\release.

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
$cliDir = Join-Path $publishRoot "ofmt-cli-win-x64"

$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if ($null -eq $dotnet) {
    throw "dotnet was not found. Install the .NET 10 SDK: https://dotnet.microsoft.com/download"
}

Write-Host ">> Restoring solution"
& $dotnet.Source restore (Join-Path $repoRoot "OFMT.slnx")
if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed with exit code $LASTEXITCODE." }

Write-Host ">> Publishing self-contained WinUI app (win-x64)"
& $dotnet.Source publish (Join-Path $repoRoot "src\Ofmt.App\Ofmt.App.csproj") `
    -c $Configuration -r win-x64 --self-contained true `
    -p:WindowsAppSDKSelfContained=true -p:PublishReadyToRun=false -p:PublishTrimmed=false `
    -o $appDir --nologo
if ($LASTEXITCODE -ne 0) { throw "App publish failed with exit code $LASTEXITCODE." }

Write-Host ">> Publishing self-contained CLI (win-x64)"
& $dotnet.Source publish (Join-Path $repoRoot "src\Ofmt.Cli\Ofmt.Cli.csproj") `
    -c $Configuration -r win-x64 --self-contained true `
    -p:PublishReadyToRun=false -p:PublishTrimmed=false `
    -o $cliDir --nologo
if ($LASTEXITCODE -ne 0) { throw "CLI publish failed with exit code $LASTEXITCODE." }

$appExe = Join-Path $appDir "ofmt.exe"
$cliExe = Join-Path $cliDir "ofmt.exe"
if (-not (Test-Path -LiteralPath $appExe)) { throw "Missing app executable: $appExe" }
if (-not (Test-Path -LiteralPath $cliExe)) { throw "Missing CLI executable: $cliExe" }

New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$appZip = Join-Path $OutputDirectory "OFMT-win-x64.zip"
$cliZip = Join-Path $OutputDirectory "ofmt-cli-win-x64.zip"
Compress-Archive -Path $appDir -DestinationPath $appZip -Force
Compress-Archive -Path $cliDir -DestinationPath $cliZip -Force

$lines = @($appZip, $cliZip) | ForEach-Object {
    $hash = (Get-FileHash -LiteralPath $_ -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $(Split-Path -Leaf $_)"
}
$lines | Set-Content -Path (Join-Path $OutputDirectory "SHA256SUMS.txt") -Encoding ascii

[pscustomobject]@{
    AppExe = $appExe
    CliExe = $cliExe
    AppZip = $appZip
    CliZip = $cliZip
    Checksums = Join-Path $OutputDirectory "SHA256SUMS.txt"
} | Format-List
$lines | ForEach-Object { Write-Host $_ }
