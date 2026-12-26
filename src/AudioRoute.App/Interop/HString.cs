using System.Runtime.InteropServices;

namespace AudioRoute.App.Interop;

public enum AudioFlow
{
    Render = 0,
    Capture = 1,
    All = 2
}

public enum AudioRole
{
    Console = 0,
    Multimedia = 1,
    Communications = 2
}

/// <summary>Helpers for Windows Runtime HSTRING values.</summary>
internal static class HString
{
    [DllImport("combase.dll", ExactSpelling = true)]
    private static extern int WindowsCreateString(
        [MarshalAs(UnmanagedType.LPWStr)] string? sourceString,
        uint length,
        out IntPtr hstring);

    [DllImport("combase.dll", ExactSpelling = true)]
    private static extern int WindowsDeleteString(IntPtr hstring);

    [DllImport("combase.dll", ExactSpelling = true)]
    private static extern IntPtr WindowsGetStringRawBuffer(IntPtr hstring, out uint length);

    public static IntPtr Create(string? value)
    {
        if (value is null) return IntPtr.Zero;
        var hr = WindowsCreateString(value, (uint)value.Length, out var h);
        if (hr < 0) Marshal.ThrowExceptionForHR(hr);
        return h;
    }

    public static string? ReadAndDelete(IntPtr hstring)
    {
        if (hstring == IntPtr.Zero) return null;
        try
        {
            var ptr = WindowsGetStringRawBuffer(hstring, out var length);
            return ptr == IntPtr.Zero ? string.Empty : Marshal.PtrToStringUni(ptr, checked((int)length));
        }
        finally
        {
            WindowsDeleteString(hstring);
        }
    }

    public static void Delete(IntPtr hstring)
    {
        if (hstring != IntPtr.Zero) WindowsDeleteString(hstring);
    }
}
