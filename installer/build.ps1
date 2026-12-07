# Builds the release files: a portable zip (used by the in-app updater) and a setup exe (Inno Setup 6).
# Usage: installer\build.ps1 [-OutDir <folder>]   (version comes from src\EnhancedExplorer\EnhancedExplorer.csproj)
param([string]$OutDir = (Join-Path $PSScriptRoot '..\artifacts'))
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$csproj = Join-Path $root 'src\EnhancedExplorer\EnhancedExplorer.csproj'
$version = ([xml](Get-Content $csproj)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
New-Item -ItemType Directory -Force $OutDir | Out-Null
$OutDir = Resolve-Path $OutDir
$pub = Join-Path $OutDir 'publish'
if (Test-Path $pub) { Remove-Item $pub -Recurse -Force }

dotnet publish $csproj -c Release -r win-x64 --self-contained false -o $pub
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }
Copy-Item (Join-Path $root 'LICENSE') (Join-Path $pub 'LICENSE.txt')
# the mods loader must never be shipped (RageOpenV's binary is not redistributable)
Get-ChildItem $pub -Recurse -Include *.asi, xinput1_4.dll | ForEach-Object { throw "loader file in output: $($_.FullName)" }

$zip = Join-Path $OutDir "EnhancedExplorer-v$version-win-x64.zip"
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path (Join-Path $pub '*') -DestinationPath $zip

$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 not found (winget install JRSoftware.InnoSetup)' }
& $iscc "/DAppVersion=$version" "/DSourceDir=$pub" "/DOutputDir=$OutDir" (Join-Path $PSScriptRoot 'EnhancedExplorer.iss')
if ($LASTEXITCODE -ne 0) { throw 'ISCC failed' }
Get-ChildItem $OutDir -File | Select-Object Name, Length
