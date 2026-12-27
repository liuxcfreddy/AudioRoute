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

function Initialize-GiteeCredentialApi {
    if ('AudioRouteCredential' -as [type]) { return }
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;

public static class AudioRouteCredential
{
    private const uint CredTypeGeneric = 1;
    private const uint CredPersistLocalMachine = 2;
    private const int ErrorNotFound = 1168;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct CREDENTIAL
    {
        public uint Flags;
        public uint Type;
        [MarshalAs(UnmanagedType.LPWStr)] public string TargetName;
        [MarshalAs(UnmanagedType.LPWStr)] public string Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public IntPtr Attributes;
        [MarshalAs(UnmanagedType.LPWStr)] public string TargetAlias;
        [MarshalAs(UnmanagedType.LPWStr)] public string UserName;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "CredReadW", SetLastError = true)]
    private static extern bool CredRead(string target, uint type, uint flags, out IntPtr credential);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "CredWriteW", SetLastError = true)]
    private static extern bool CredWrite(ref CREDENTIAL credential, uint flags);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "CredDeleteW", SetLastError = true)]
    private static extern bool CredDelete(string target, uint type, uint flags);

    [DllImport("advapi32.dll")]
    private static extern void CredFree(IntPtr buffer);

    public static string Read(string target)
    {
        IntPtr ptr;
        if (!CredRead(target, CredTypeGeneric, 0, out ptr)) return null;
        try
        {
            var cred = (CREDENTIAL)Marshal.PtrToStructure(ptr, typeof(CREDENTIAL));
            if (cred.CredentialBlob == IntPtr.Zero || cred.CredentialBlobSize == 0) return null;
            var bytes = new byte[cred.CredentialBlobSize];
            Marshal.Copy(cred.CredentialBlob, bytes, 0, bytes.Length);
            return Encoding.Unicode.GetString(bytes).TrimEnd('\0');
        }
        finally
        {
            CredFree(ptr);
        }
    }

    public static bool Write(string target, string userName, string comment, string secret)
    {
        var bytes = Encoding.Unicode.GetBytes(secret);
        var blob = Marshal.AllocHGlobal(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, blob, bytes.Length);
            var cred = new CREDENTIAL
            {
                Type = CredTypeGeneric,
                TargetName = target,
                Comment = comment,
                CredentialBlobSize = (uint)bytes.Length,
                CredentialBlob = blob,
                Persist = CredPersistLocalMachine,
                UserName = userName
            };
            if (!CredWrite(ref cred, 0))
            {
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            }
            return true;
        }
        finally
        {
            Marshal.FreeHGlobal(blob);
        }
    }

    public static void Delete(string target)
    {
        if (!CredDelete(target, CredTypeGeneric, 0))
        {
            int err = Marshal.GetLastWin32Error();
            if (err != ErrorNotFound) throw new System.ComponentModel.Win32Exception(err);
        }
    }
}
'@
}

function Get-StoredGiteeToken {
    param([string]$Target = 'AudioRoute:GiteeToken')
    try {
        Initialize-GiteeCredentialApi
        $value = [AudioRouteCredential]::Read($Target)
        if ([string]::IsNullOrWhiteSpace($value)) { return $null }
        return $value.Trim()
    } catch {
        return $null
    }
}

function Set-StoredGiteeToken {
    param([Parameter(Mandatory = $true)][string]$Token, [string]$Target = 'AudioRoute:GiteeToken')
    Initialize-GiteeCredentialApi
    $trimmed = $Token.Trim()
    if (-not $trimmed) { throw 'Gitee token is empty.' }
    [AudioRouteCredential]::Write($Target, 'liuxcfreddy', 'Gitee API token for liuxcfreddy/audio-route releases', $trimmed) | Out-Null
}

function Remove-StoredGiteeToken {
    param([string]$Target = 'AudioRoute:GiteeToken')
    Initialize-GiteeCredentialApi
    [AudioRouteCredential]::Delete($Target)
}
