using System.Runtime.InteropServices;

namespace AudioRoute.App.Interop;

/// <summary>
/// Interop for the undocumented IPolicyConfig interface used to change the Windows default
/// audio endpoint (same path as Settings / SoundSwitch / NirSoft tools).
/// </summary>
public sealed class PolicyConfigClient : IDisposable
{
    [ComImport]
    [Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
    private class PolicyConfigClientCom
    {
    }

    [ComImport]
    [Guid("f8679f50-850a-41cf-9c72-430f290290c8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        [PreserveSig] int Slot00_GetMixFormat();
        [PreserveSig] int Slot01_GetDeviceFormat();
        [PreserveSig] int Slot02_ResetDeviceFormat();
        [PreserveSig] int Slot03_SetDeviceFormat();
        [PreserveSig] int Slot04_GetProcessingPeriod();
        [PreserveSig] int Slot05_SetProcessingPeriod();
        [PreserveSig] int Slot06_GetShareMode();
        [PreserveSig] int Slot07_SetShareMode();
        [PreserveSig] int Slot08_GetPropertyValue();
        [PreserveSig] int Slot09_SetPropertyValue();

        [PreserveSig]
        int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int role);

        [PreserveSig]
        int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int visible);
    }

    private IPolicyConfig? _policy;

    public PolicyConfigClient()
    {
        _policy = (IPolicyConfig)new PolicyConfigClientCom();
    }

    public int SetDefaultEndpoint(string deviceId, AudioRole role)
    {
        if (_policy is null) return unchecked((int)0x80004005);
        if (string.IsNullOrWhiteSpace(deviceId)) return unchecked((int)0x80070057);
        return _policy.SetDefaultEndpoint(deviceId, (int)role);
    }

    public void Dispose()
    {
        if (_policy is not null)
        {
            try { Marshal.FinalReleaseComObject(_policy); } catch { /* ignore */ }
            _policy = null;
        }
    }
}
