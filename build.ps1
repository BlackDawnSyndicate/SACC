# Runs the core tests, then publishes SACC as a single-file exe and zips it into dist/.
# Usage: ./build.ps1            (framework-dependent; needs the .NET 8 Desktop Runtime)
#        ./build.ps1 -SelfContained   (bundles the runtime; larger, runs anywhere on win-x64)
param([switch]$SelfContained)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

dotnet test tests/Sacc.Core.Tests --nologo
if ($LASTEXITCODE -ne 0) { throw "Tests failed." }

# Fail loud before publishing if the bundled terrain grid is a Git LFS pointer (133 bytes) or missing.
# A release built from such a checkout ships with no ground heights (see STANDARDS S-004).
$terrain = Join-Path $PSScriptRoot 'data/terrain/terrain.scgh'
if (-not (Test-Path $terrain)) { throw "Missing $terrain. Run 'git lfs pull' in this repo, or copy the real file from a release zip." }
$head = [IO.File]::ReadAllBytes($terrain)
$magic = [Text.Encoding]::ASCII.GetString($head, 0, [Math]::Min(4, $head.Length))
if ($magic -ne 'SCGH' -or $head.Length -lt 1MB) {
    throw "$terrain is not a real terrain grid ($($head.Length) bytes, magic '$magic'). It is probably a Git LFS pointer: run 'git lfs pull' in this repo, or copy the real file from a release zip, then rebuild."
}

$version = ([xml](Get-Content src/Sacc.App/Sacc.App.csproj)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$flavor = if ($SelfContained) { 'win-x64-selfcontained' } else { 'win-x64' }
$out = "dist/SACC-$version-$flavor"
Remove-Item -Recurse -Force $out -ErrorAction SilentlyContinue

dotnet publish src/Sacc.App -c Release -r win-x64 --self-contained:$($SelfContained.IsPresent) `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o $out --nologo
if ($LASTEXITCODE -ne 0) { throw "Publish failed." }

Copy-Item README.md $out
if (Test-Path CHANGELOG.md) { Copy-Item CHANGELOG.md $out }
if (Test-Path LICENSE) { Copy-Item LICENSE $out }
if (Test-Path docs/PNUT-SACC-Manual.md) { Copy-Item docs/PNUT-SACC-Manual.md $out }
if (Test-Path docs/SACC-Helper-Terms.md) { Copy-Item docs/SACC-Helper-Terms.md $out }
if (Test-Path docs/SACC-Helper-Privacy.md) { Copy-Item docs/SACC-Helper-Privacy.md $out }
$zip = "$out.zip"
Remove-Item $zip -ErrorAction SilentlyContinue
Compress-Archive -Path "$out/*" -DestinationPath $zip
Write-Host "Built $zip"
