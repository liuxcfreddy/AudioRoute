. (Join-Path $PSScriptRoot '_common.ps1')
$root = Get-RepoRoot
foreach ($dir in @('dist', 'artifacts')) {
    $p = Join-Path $root $dir
    if (Test-Path $p) { Remove-Item -Recurse -Force $p; Write-Host "Removed $p" }
}
Write-Host 'Clean done (user config under %LOCALAPPDATA%\AudioRoute was not touched).'
