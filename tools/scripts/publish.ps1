param(
    [ValidateSet('win-x64')]
    [string]$Runtime = 'win-x64',
    [switch]$FrameworkDependent
)
. (Join-Path $PSScriptRoot '_common.ps1')
$root = Get-RepoRoot
$dotnet = Get-DotNetExe
Set-Location $root

$proj = Join-Path $root 'src\AudioRoute.App\AudioRoute.App.csproj'
$outDir = Join-Path $root 'dist\AudioRoute'
if (Test-Path $outDir) { Remove-Item -Recurse -Force $outDir }
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

$pubArgs = @('publish', $proj, '-c', 'Release', '-r', $Runtime, '-o', $outDir, '--nologo',
             '-p:DebugType=None', '-p:DebugSymbols=false')
if ($FrameworkDependent) { $pubArgs += '--self-contained=false' } else { $pubArgs += '--self-contained=true' }

Write-Host "Publishing AudioRoute to $outDir ..."
& $dotnet @pubArgs
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Copy-Item (Join-Path $root 'THIRD_PARTY_NOTICES.txt') (Join-Path $outDir 'THIRD_PARTY_NOTICES.txt') -Force
if (Test-Path (Join-Path $root 'README.md')) { Copy-Item (Join-Path $root 'README.md') (Join-Path $outDir 'README.md') -Force }
if (Test-Path (Join-Path $root 'LICENSE')) { Copy-Item (Join-Path $root 'LICENSE') (Join-Path $outDir 'LICENSE') -Force }

$exe = Join-Path $outDir 'AudioRoute.exe'
if (-not (Test-Path $exe)) { Write-Error 'Publish finished but AudioRoute.exe is missing.'; exit 1 }
$size = [math]::Round(((Get-ChildItem $outDir -Recurse -File | Measure-Object Length -Sum).Sum / 1MB), 1)
Write-Host "Publish OK: $exe"
Write-Host "Output folder: $outDir  (total $size MB)"
