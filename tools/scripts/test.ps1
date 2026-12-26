param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',
    [switch]$NoBuild
)
. (Join-Path $PSScriptRoot '_common.ps1')
$root = Get-RepoRoot
$dotnet = Get-DotNetExe
Set-Location $root

$argsList = @('test', (Join-Path $root 'AudioRoute.sln'), '-c', $Configuration, '--nologo', '-v', 'q')
if ($NoBuild) { $argsList += '--no-build' }
Write-Host "Running unit tests ($Configuration)..."
& $dotnet @argsList
exit $LASTEXITCODE
