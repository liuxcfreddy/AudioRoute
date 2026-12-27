param(
    [string]$Token = $env:GITEE_TOKEN,
    [string]$Owner = 'liuxcfreddy',
    [string]$Repo = 'audio-route',
    [string]$Tag = '',
    [string]$Name = '',
    [string]$NotesFile = '',
    [string]$AssetsDir = '',
    [string]$TargetCommitish = 'master',
    [switch]$Prerelease
)
# Creates a Gitee release for the given tag and uploads the files in -AssetsDir as release assets.
# Requires a Gitee personal access token with permission to manage releases:
#   store it once in Windows Credential Manager with tools\scripts\set-gitee-token.ps1 (recommended),
#   or set GITEE_TOKEN, or pass -Token.
# Usage:
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\release-gitee.ps1
# ASCII only (PS 5.1 friendly).
. (Join-Path $PSScriptRoot '_common.ps1')
$root = Get-RepoRoot
Set-Location $root

if (-not $Token) {
    $Token = Get-StoredGiteeToken
}
if (-not $Token) {
    Write-Error 'No Gitee access token. Run tools\scripts\set-gitee-token.ps1 once, or set $env:GITEE_TOKEN / pass -Token (Gitee: Settings > Security > Personal access tokens, projects permission).'
    exit 2
}
if (-not $Tag -or -not $Name) {
    [xml]$props = Get-Content -LiteralPath (Join-Path $root 'Directory.Build.props') -Encoding UTF8
    $version = [string]$props.Project.PropertyGroup.Version
    if (-not $Tag) { $Tag = "v$version" }
    if (-not $Name) { $Name = "AudioRoute $Tag" }
    if (-not $NotesFile) { $NotesFile = Join-Path $root ("docs\releases\$Tag.md") }
    if (-not $AssetsDir) { $AssetsDir = Join-Path $root 'dist\release' }
}
if (-not (Test-Path $NotesFile)) { Write-Error "Release notes file not found: $NotesFile"; exit 1 }
if (-not (Test-Path $AssetsDir)) { Write-Error "Assets directory not found: $AssetsDir"; exit 1 }

$api = "https://gitee.com/api/v5/repos/$Owner/$Repo"
$notes = [System.IO.File]::ReadAllText($NotesFile, [System.Text.Encoding]::UTF8)
$payloadFile = Join-Path $env:TEMP ("audioroute-release-{0}.json" -f [guid]::NewGuid().ToString('N'))
$payload = @{
    tag_name = $Tag
    target_commitish = $TargetCommitish
    name = $Name
    body = $notes
    prerelease = [bool]$Prerelease
} | ConvertTo-Json -Depth 4
[System.IO.File]::WriteAllText($payloadFile, $payload, (New-Object System.Text.UTF8Encoding($false)))

try {
    Write-Host "Creating Gitee release $Tag in $Owner/$Repo ..."
    $createRaw = & curl.exe -sS -X POST -H "Authorization: token $Token" -H "Content-Type: application/json; charset=utf-8" --data-binary "@$payloadFile" "$api/releases" 2>&1
    $createText = ($createRaw | Out-String).Trim()
} finally {
    Remove-Item -LiteralPath $payloadFile -Force -ErrorAction SilentlyContinue
}
$release = $null
try { $release = $createText | ConvertFrom-Json } catch { }
if (-not $release -or -not $release.id) {
    Write-Error ("Failed to create release. Gitee response: " + $createText)
    exit 1
}
Write-Host ("Release created: id={0}  url={1}" -f $release.id, $release.html_url)

$assets = Get-ChildItem -LiteralPath $AssetsDir -File | Sort-Object Name
$failed = 0
foreach ($asset in $assets) {
    if ($asset.Name -eq 'SHA256SUMS.txt' -or $asset.Name -like '*.md' -or $asset.Name -like '*.zip' -or $asset.Name -like '*.msi') {
        Write-Host ("Uploading {0} ({1:N1} MB) ..." -f $asset.Name, ($asset.Length / 1MB))
        $uploadRaw = & curl.exe -sS -X POST -H "Authorization: token $Token" -F "access_token=$Token" -F "file=@$($asset.FullName)" "$api/releases/$($release.id)/attach_files" 2>&1
        $uploadText = ($uploadRaw | Out-String).Trim()
        $uploaded = $null
        try { $uploaded = $uploadText | ConvertFrom-Json } catch { }
        if ($uploaded -and ($uploaded.browser_download_url -or $uploaded.name)) {
            Write-Host ("  -> {0}" -f ($uploaded.browser_download_url))
        } else {
            Write-Warning ("  upload may have failed: " + $uploadText)
            $failed++
        }
    }
}
if ($failed -gt 0) { Write-Error "$failed asset(s) failed to upload."; exit 1 }
Write-Host ("Done. Release page: https://gitee.com/{0}/{1}/releases/tag/{2}" -f $Owner, $Repo, $Tag)
