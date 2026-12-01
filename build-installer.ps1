<#
.SYNOPSIS
    Builds NNote as a self-contained app and packages it into an Inno Setup installer.

.DESCRIPTION
    1. `dotnet publish` NNote self-contained for the given runtime into publish\<runtime>\
       (no .NET install is needed on the user's machine).
    2. Compiles installer\NNote.iss with Inno Setup's ISCC into dist\.

    ISCC is looked up via the ISCC environment variable, PATH, and the default
    Inno Setup 6/7 install folders.

.EXAMPLE
    ./build-installer.ps1                  # version taken from NNote.csproj
    ./build-installer.ps1 -Version 1.2.0   # override (a leading "v" is allowed)
    ./build-installer.ps1 -SkipInstaller   # publish only, no Inno Setup needed
#>
[CmdletBinding()]
param(
    [string]$Version,
    [string]$Runtime = 'win-x64',
    [switch]$SkipInstaller
)

$ErrorActionPreference = 'Stop'

$root       = $PSScriptRoot
$project    = Join-Path $root 'NNote.csproj'
$issScript  = Join-Path $root 'installer\NNote.iss'
$publishDir = Join-Path $root "publish\$Runtime"

function Find-Iscc {
    if ($env:ISCC -and (Test-Path -LiteralPath $env:ISCC)) { return $env:ISCC }

    $onPath = Get-Command 'ISCC.exe' -ErrorAction SilentlyContinue
    if ($onPath) { return $onPath.Source }

    $candidates = @(
        "$env:ProgramFiles\Inno Setup 7\ISCC.exe",
        "${env:ProgramFiles(x86)}\Inno Setup 7\ISCC.exe",
        "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe",
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    )
    foreach ($candidate in $candidates) {
        if (Test-Path -LiteralPath $candidate) { return $candidate }
    }

    throw 'ISCC.exe (the Inno Setup compiler) was not found. Install Inno Setup 6.3 or later from https://jrsoftware.org/isinfo.php, or set the ISCC environment variable to its path.'
}

if (-not $Version) {
    [xml]$csproj = Get-Content -LiteralPath $project -Raw
    $Version = $csproj.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1
    if (-not $Version) { throw "No <Version> found in $project" }
}
$Version = $Version.Trim().TrimStart('v')
if ($Version -notmatch '^\d+\.\d+\.\d+$') {
    throw "Version must look like 1.2.3 (got '$Version')."
}

Write-Host "==> Publishing NNote $Version ($Runtime, self-contained) to $publishDir"
if (Test-Path -LiteralPath $publishDir) {
    Remove-Item -LiteralPath $publishDir -Recurse -Force
}
& dotnet publish $project -c Release -r $Runtime --self-contained true "-p:Version=$Version" -o $publishDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE." }

if ($SkipInstaller) {
    Write-Host "==> Done (installer skipped). App is in $publishDir"
    return
}

$iscc = Find-Iscc
Write-Host "==> Building installer with $iscc"
& $iscc "/DAppVersion=$Version" "/DPublishDir=$publishDir" $issScript
if ($LASTEXITCODE -ne 0) { throw "ISCC failed with exit code $LASTEXITCODE." }

$installer = Join-Path $root "dist\NNote-$Version-setup-x64.exe"
Write-Host "==> Installer: $installer"
