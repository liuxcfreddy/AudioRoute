param(
    [string]$Token = $env:GITEE_TOKEN,
    [string]$Target = 'AudioRoute:GiteeToken',
    [switch]$Remove
)
# Stores (or removes) the Gitee API token in Windows Credential Manager for the current user.
# The token is encrypted by Windows (DPAPI) and never written to git config or repository files.
# Usage:
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\set-gitee-token.ps1
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\set-gitee-token.ps1 -Remove
# ASCII only (PS 5.1 friendly).
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')

if ($Remove) {
    try {
        Remove-StoredGiteeToken -Target $Target
        Write-Host ("Removed stored Gitee token from Windows Credential Manager (target: {0})." -f $Target)
        exit 0
    } catch {
        Write-Error ("Failed to remove stored Gitee token: " + $_.Exception.Message)
        exit 1
    }
}

if (-not $Token) {
    $secure = Read-Host 'Gitee API token (input hidden)' -AsSecureString
    $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try {
        $Token = [Runtime.InteropServices.Marshal]::PtrToStringUni($bstr)
    } finally {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr)
    }
}

if ([string]::IsNullOrWhiteSpace($Token)) {
    Write-Error 'Gitee token is empty.'
    exit 1
}

try {
    Set-StoredGiteeToken -Token $Token -Target $Target
    Write-Host ("Stored Gitee token in Windows Credential Manager (target: {0})." -f $Target)
    Write-Host 'release-gitee.ps1 will read it automatically when GITEE_TOKEN / -Token are not provided.'
    exit 0
} catch {
    Write-Error ("Failed to store Gitee token: " + $_.Exception.Message)
    exit 1
}
