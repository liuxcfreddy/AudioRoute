using System.Runtime.InteropServices;

namespace AudioRoute.App.Interop;

/// <summary>
/// Minimal interop for the undocumented per-application endpoint routing factory
/// (Windows.Media.Internal.AudioPolicyConfig / IAudioPolicyConfigFactory).
/// vtable: IInspectable (6 slots) + 19 unused slots + Set (25) + Get (26) + ClearAll (27).
/// </summary>
public sealed class AudioPolicyConfig : IDisposable
{
    private const int SlotSet = 25;
    private const int SlotGet = 26;
    private const int SlotClearAll = 27;

    private static readonly Guid IidFactory = new("ab3d4648-e242-459f-b02f-541c70306324");

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int SetPersistedDelegate(IntPtr factory, uint processId, int flow, int role, IntPtr deviceId);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetPersistedDelegate(IntPtr factory, uint processId, int flow, int role, out IntPtr deviceId);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int ClearAllDelegate(IntPtr factory);

    [DllImport("combase.dll", ExactSpelling = true)]
    private static extern int RoGetActivationFactory(IntPtr activatableClassId, ref Guid iid, out IntPtr factory);

    private readonly IntPtr _factory;
    private readonly SetPersistedDelegate _set;
    private readonly GetPersistedDelegate _get;
    private readonly ClearAllDelegate _clearAll;
    private bool _disposed;

    private AudioPolicyConfig(IntPtr factory)
    {
        _factory = factory;
        _set = GetDelegate<SetPersistedDelegate>(factory, SlotSet);
        _get = GetDelegate<GetPersistedDelegate>(factory, SlotGet);
        _clearAll = GetDelegate<ClearAllDelegate>(factory, SlotClearAll);
    }

    public static (AudioPolicyConfig? Instance, int HResult) TryCreate()
    {
        var classId = IntPtr.Zero;
        IntPtr factory = IntPtr.Zero;
        try
        {
            classId = HString.Create("Windows.Media.Internal.AudioPolicyConfig");
            var iid = IidFactory;
            var hr = RoGetActivationFactory(classId, ref iid, out factory);
            if (hr < 0 || factory == IntPtr.Zero)
            {
                if (factory != IntPtr.Zero) Marshal.Release(factory);
                return (null, hr < 0 ? hr : unchecked((int)0x80004005));
            }

            return (new AudioPolicyConfig(factory), 0);
        }
        catch (Exception ex)
        {
            if (factory != IntPtr.Zero) Marshal.Release(factory);
            return (null, ex.HResult);
        }
        finally
        {
            HString.Delete(classId);
        }
    }

    public int SetPersistedDefaultEndpoint(uint processId, AudioFlow flow, AudioRole role, string? endpointId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var h = HString.Create(endpointId);
        try
        {
            return _set(_factory, processId, (int)flow, (int)role, h);
        }
        finally
        {
            HString.Delete(h);
        }
    }

    public (int HResult, string? EndpointId) GetPersistedDefaultEndpoint(uint processId, AudioFlow flow, AudioRole role)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var hr = _get(_factory, processId, (int)flow, (int)role, out var h);
        if (hr < 0 || h == IntPtr.Zero)
        {
            if (h != IntPtr.Zero) HString.Delete(h);
            return (hr, null);
        }

        return (hr, HString.ReadAndDelete(h));
    }

    public int ClearAllPersistedApplicationDefaultEndpoints()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _clearAll(_factory);
    }

    private static T GetDelegate<T>(IntPtr instance, int slot) where T : Delegate
    {
        var vtbl = Marshal.ReadIntPtr(instance);
        var fn = Marshal.ReadIntPtr(vtbl, slot * IntPtr.Size);
        return Marshal.GetDelegateForFunctionPointer<T>(fn);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_factory != IntPtr.Zero) Marshal.Release(_factory);
    }
}
