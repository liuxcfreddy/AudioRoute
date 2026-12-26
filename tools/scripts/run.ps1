param(
    [switch]$Autostart,
    [string]$Page = '',
    [switch]$ShowFlyout,
    [switch]$ExitOnly,
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug'
)
. (Join-Path $PSScriptRoot '_common.ps1')
$root = Get-RepoRoot
$dotnet = Get-DotNetExe
Set-Location $root

$proj = Join-Path $root 'src\AudioRoute.App\AudioRoute.App.csproj'
$runArgs = @('run', '--project', $proj, '-c', $Configuration, '--no-build', '--')
if ($Autostart) { $runArgs += '--autostart' }
if ($ShowFlyout) { $runArgs += '--show-flyout' }
if ($ExitOnly) { $runArgs += '--exit' }
if ($Page -ne '') { $runArgs += @('--page', $Page) }
& $dotnet @runArgs
exit $LASTEXITCODE
