# Builds the NNote installer: publishes the app (framework-dependent), then compiles NNote.iss with Inno Setup 6.
# Output: installer\Output\NNote-<version>-setup.exe
#
#   powershell -ExecutionPolicy Bypass -File installer\build-installer.ps1
#
# Extra arguments are passed to ISCC, e.g. /DMyAppName="NNote Test" for a side-by-side test build.
param([Parameter(ValueFromRemainingArguments = $true)][string[]]$IsccArgs = @())

$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$publish = Join-Path $here 'publish'

if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
dotnet publish (Join-Path $here '..\NNote.csproj') -c Release -o $publish --nologo -p:SelfContained=false
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }

$info = (Get-Item (Join-Path $publish 'NNote.dll')).VersionInfo
$version = '{0}.{1}.{2}' -f $info.FileMajorPart, $info.FileMinorPart, $info.FileBuildPart

$iscc = @(
    (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source,
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 not found. Install it from https://jrsoftware.org/isdl.php (or: winget install JRSoftware.InnoSetup).' }

& $iscc /Q "/DMyAppVersion=$version" @IsccArgs (Join-Path $here 'NNote.iss')
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup compile failed.' }
Get-ChildItem (Join-Path $here 'Output') -Filter '*.exe' | Sort-Object LastWriteTime | Select-Object -Last 1 FullName, Length
