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
# Compress-Archive can lose a race with antivirus scanning the freshly published files, and then reports nothing useful.
# Retry with the .NET archiver, and fail loud if no zip exists: a missing zip must never be reported as built.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zipAbs = Join-Path $PSScriptRoot $zip
$outAbs = Join-Path $PSScriptRoot $out
$made = $false
for ($attempt = 1; $attempt -le 15 -and -not $made; $attempt++) {
    try { [IO.Compression.ZipFile]::CreateFromDirectory($outAbs, $zipAbs); $made = $true }
    catch { Remove-Item $zipAbs -ErrorAction SilentlyContinue; Start-Sleep -Seconds 10 }
}
if (-not $made -or -not (Test-Path $zipAbs)) { throw "Could not create $zip after 15 attempts. An antivirus scan may be holding the files; run the build again." }

# Publish the build's hashes beside the zip, in sha256sum format, so a user can check the download (the zip hash) and the
# program they run (the SACC.exe hash). PNUT broadcasts the SACC.exe hash, and About shows it. The file is not put in the zip.
$exeHash = (Get-FileHash -Algorithm SHA256 (Join-Path $outAbs 'SACC.exe')).Hash.ToLowerInvariant()
$zipHash = (Get-FileHash -Algorithm SHA256 $zipAbs).Hash.ToLowerInvariant()
$sums = "dist/SACC-$version-$flavor.sha256"
Set-Content -Path $sums -Encoding ascii -Value @(
    "$exeHash  SACC.exe",
    "$zipHash  $(Split-Path $zip -Leaf)"
)
Write-Host "Built $zip"
Write-Host "SACC.exe sha256 $exeHash"
Write-Host "Hashes written to $sums"
