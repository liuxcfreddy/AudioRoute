using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace AudioRoute.App.Interop;

public sealed record ResolvedProcessInfo(
    int Pid,
    string Key,
    string DisplayName,
    string? ExecutablePath,
    string ProcessName,
    string? ExecutableDescription);

public sealed class ProcessMap
{
    public Dictionary<int, (int ParentPid, string ExeName)> Processes { get; } = new();
}

public static class ProcessResolver
{
    private const uint TH32CS_SNAPPROCESS = 0x00000002;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PROCESSENTRY32W
    {
        public uint dwSize;
        public uint cntUsage;
        public uint th32ProcessID;
        public IntPtr th32DefaultHeapID;
        public uint th32ModuleID;
        public uint cntThreads;
        public uint th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32FirstW(IntPtr hSnapshot, ref PROCESSENTRY32W lppe);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32NextW(IntPtr hSnapshot, ref PROCESSENTRY32W lppe);

    public static ProcessMap BuildMap()
    {
        var map = new ProcessMap();
        var snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if (snapshot == IntPtr.Zero || snapshot == new IntPtr(-1)) return map;

        try
        {
            var entry = new PROCESSENTRY32W { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32W>() };
            if (Process32FirstW(snapshot, ref entry))
            {
                do
                {
                    if (entry.th32ProcessID == 0) continue;
                    map.Processes[(int)entry.th32ProcessID] = ((int)entry.th32ParentProcessID, entry.szExeFile ?? string.Empty);
                } while (Process32NextW(snapshot, ref entry));
            }
        }
        finally
        {
            NativeMethods.CloseHandle(snapshot);
        }

        return map;
    }

    public static ResolvedProcessInfo? Resolve(int pid, ProcessMap map)
    {
        if (pid <= 4) return null;

        var path = TryGetExecutablePath(pid);
        map.Processes.TryGetValue(pid, out var mapEntry);
        var exeName = !string.IsNullOrWhiteSpace(mapEntry.ExeName)
            ? mapEntry.ExeName
            : (path is not null ? Path.GetFileName(path) : $"PID {pid}");
        var processName = Path.GetFileNameWithoutExtension(exeName);
        if (string.IsNullOrWhiteSpace(processName)) processName = $"PID {pid}";

        string? description = null;
        if (path is not null)
        {
            try
            {
                var version = FileVersionInfo.GetVersionInfo(path);
                description = version.FileDescription?.Trim();
                if (string.IsNullOrWhiteSpace(description) || description.Length > 64 || description.Contains(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    description = null;
                }
            }
            catch
            {
                // ignore metadata failures
            }
        }

        var displayName = !string.IsNullOrWhiteSpace(description) ? description! : processName;
        var key = path is not null
            ? NormalizePathKey(path)
            : $"proc:{exeName.ToLowerInvariant()}";

        return new ResolvedProcessInfo(pid, key, displayName, path, processName, description);
    }

    public static string NormalizePathKey(string path)
        => path.Trim().Replace('/', '\\').ToLowerInvariant();

    public static string? TryGetExecutablePath(int pid)
    {
        var handle = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (handle == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024);
            uint size = (uint)sb.Capacity;
            if (NativeMethods.QueryFullProcessImageNameW(handle, 0, sb, ref size))
            {
                return sb.ToString();
            }

            return null;
        }
        finally
        {
            NativeMethods.CloseHandle(handle);
        }
    }
}
