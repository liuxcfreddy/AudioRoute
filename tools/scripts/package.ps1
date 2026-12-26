param(
    [switch]$SkipTests,
    [switch]$SkipInstaller
)
# Builds release artifacts for AudioRoute into dist\release:
#   - AudioRoute-<version>-win-x64-portable.zip   (portable edition, unzip and run)
#   - AudioRoute-<version>-x64.msi                (Windows Installer package, per-machine, x64)
#   - RELEASE_NOTES-v<version>.md                 (copied from docs\releases\v<version>.md)
#   - SHA256SUMS.txt
# ASCII only (PS 5.1 friendly).
. (Join-Path $PSScriptRoot '_common.ps1')
$root = Get-RepoRoot
$dotnet = Get-DotNetExe
Set-Location $root

$propsPath = Join-Path $root 'Directory.Build.props'
[xml]$props = Get-Content -LiteralPath $propsPath -Encoding UTF8
$version = [string]$props.Project.PropertyGroup.Version
if (-not $version) { Write-Error 'Unable to read <Version> from Directory.Build.props'; exit 1 }
Write-Host "Packaging AudioRoute $version ..."

if (-not $SkipTests) {
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'test.ps1')
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'publish.ps1')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$portableDir = Join-Path $root 'dist\AudioRoute'
$releaseDir = Join-Path $root 'dist\release'
if (-not (Test-Path (Join-Path $portableDir 'AudioRoute.exe'))) { Write-Error 'Portable output is missing AudioRoute.exe'; exit 1 }
if (Test-Path $releaseDir) { Remove-Item -Recurse -Force $releaseDir }
New-Item -ItemType Directory -Force -Path $releaseDir | Out-Null

# 1) Portable edition: zip the self-contained publish folder (top-level AudioRoute/ folder, forward-slash entry names).
$zipName = "AudioRoute-$version-win-x64-portable.zip"
$zipPath = Join-Path $releaseDir $zipName
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zipStream = [System.IO.File]::Open($zipPath, [System.IO.FileMode]::CreateNew)
$archive = New-Object System.IO.Compression.ZipArchive($zipStream, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    $prefix = $portableDir.TrimEnd('\') + '\'
    Get-ChildItem -LiteralPath $portableDir -Recurse -File | Sort-Object FullName | ForEach-Object {
        $relative = 'AudioRoute/' + $_.FullName.Substring($prefix.Length).Replace('\', '/')
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $_.FullName, $relative, [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
    }
} finally {
    $archive.Dispose()
    $zipStream.Dispose()
}
Write-Host "Portable zip: $zipName"

# 2) Installer edition: build WiX MSI project (downloads WiX SDK/extensions from NuGet on first build).
if (-not $SkipInstaller) {
    $wixproj = Join-Path $root 'installer\AudioRoute.Installer\AudioRoute.Installer.wixproj'
    if (-not (Test-Path $wixproj)) { Write-Error 'Installer project not found.'; exit 1 }
    & $dotnet build $wixproj -c Release --nologo
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    $msiName = "AudioRoute-$version-x64.msi"
    $msiSrc = Join-Path $root ("dist\installer\" + $msiName)
    if (-not (Test-Path $msiSrc)) { Write-Error "MSI not found: $msiSrc"; exit 1 }
    Copy-Item -LiteralPath $msiSrc -Destination (Join-Path $releaseDir $msiName) -Force
    Write-Host "Installer MSI: $msiName"
}

# 3) Release notes (optional).
$notes = Join-Path $root ("docs\releases\v$version.md")
if (Test-Path $notes) {
    $notesName = "RELEASE_NOTES-v$version.md"
    Copy-Item -LiteralPath $notes -Destination (Join-Path $releaseDir $notesName) -Force
    Write-Host "Release notes: $notesName"
}

# 4) SHA-256 checksums.
$lines = New-Object System.Collections.Generic.List[string]
Get-ChildItem -LiteralPath $releaseDir -File | Where-Object { $_.Name -ne 'SHA256SUMS.txt' } | Sort-Object Name | ForEach-Object {
    $hash = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    $lines.Add(("{0}  {1}" -f $hash, $_.Name))
}
$sumsPath = Join-Path $releaseDir 'SHA256SUMS.txt'
[System.IO.File]::WriteAllLines($sumsPath, $lines, (New-Object System.Text.ASCIIEncoding))

Write-Host ''
Write-Host "Release artifacts in $releaseDir"
Get-ChildItem -LiteralPath $releaseDir -File | Sort-Object Name | ForEach-Object {
    Write-Host ("  {0,-46} {1,8:N1} MB" -f $_.Name, ($_.Length / 1MB))
}
Write-Host ''
Write-Host 'Publish to Gitee with tools\scripts\release-gitee.ps1 (requires GITEE_TOKEN).'
