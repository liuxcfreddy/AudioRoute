# Shared helpers for AudioRoute PowerShell 5.1+ scripts. ASCII only (PS 5.1 encoding friendly).
$ErrorActionPreference = 'Stop'

function Get-DotNetExe {
    $userDotnet = Join-Path $env:USERPROFILE '.dotnet\dotnet.exe'
    $cmd = Get-Command dotnet.exe -ErrorAction SilentlyContinue
    if ($cmd) {
        $sdks = & $cmd.Source --list-sdks 2>$null
        if ($sdks -match '^10\.') { return $cmd.Source }
    }
    if ((Test-Path $userDotnet)) {
        $sdks = & $userDotnet --list-sdks 2>$null
        if ($sdks -match '^10\.') {
            $env:PATH = (Split-Path $userDotnet) + ';' + $env:PATH
            $env:DOTNET_ROOT = Split-Path $userDotnet
            return $userDotnet
        }
    }
    throw 'No .NET 10 SDK found. Install it (user-level is fine): powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\bootstrap.ps1 OR download https://dot.net/v1/dotnet-install.ps1 and run: dotnet-install.ps1 -Channel 10.0 -InstallDir "$env:USERPROFILE\.dotnet" -NoPath'
}

function Get-RepoRoot {
    return (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
}
