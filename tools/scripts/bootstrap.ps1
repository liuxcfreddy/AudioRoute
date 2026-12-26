# Checks AudioRoute's only build prerequisite (.NET 10 SDK). Does not install anything silently.
. (Join-Path $PSScriptRoot '_common.ps1')

try {
    $dotnet = Get-DotNetExe
    Write-Host "OK  .NET 10 SDK found:"
    & $dotnet --list-sdks
    Write-Host "    dotnet: $dotnet"
    Write-Host ''
    Write-Host 'No other prerequisites are required (no WDK, no Visual Studio, no virtual audio cable).'
    Write-Host 'Next: tools\scripts\build.ps1  then  tools\scripts\test.ps1  then  tools\scripts\publish.ps1'
    exit 0
}
catch {
    Write-Host 'MISSING  .NET 10 SDK' -ForegroundColor Yellow
    Write-Host $_.Exception.Message
    Write-Host ''
    Write-Host 'Recommended user-level install (no admin required):'
    Write-Host '  $u = "https://dot.net/v1/dotnet-install.ps1"; $f = Join-Path $env:TEMP "dotnet-install.ps1"'
    Write-Host '  Invoke-WebRequest $u -OutFile $f -UseBasicParsing'
    Write-Host '  & $f -Channel 10.0 -InstallDir "$env:USERPROFILE\.dotnet" -NoPath'
    Write-Host '  (optionally add %USERPROFILE%\.dotnet to PATH, or just run the scripts here - they find it automatically)'
    exit 1
}
