param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug'
)
. (Join-Path $PSScriptRoot '_common.ps1')
$root = Get-RepoRoot
$dotnet = Get-DotNetExe
Set-Location $root

Write-Host "Building AudioRoute ($Configuration)..."
& $dotnet build (Join-Path $root 'AudioRoute.sln') -c $Configuration --nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Host 'Build OK.'
