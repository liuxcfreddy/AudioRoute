using System.Runtime.InteropServices;
using System.Windows.Interop;
using AudioRoute.App.Diagnostics;
using AudioRoute.App.Interop;

namespace AudioRoute.App.Shell;

public sealed record TrayMenuEntry(string Text, Action? Action = null, bool IsChecked = false, bool IsSeparator = false, bool IsEnabled = true);

/// <summary>Self-contained Shell_NotifyIcon wrapper (no WinForms / third-party tray library).</summary>
public sealed class TrayIconService : IDisposable
{
    private const int WmApp = 0x8000;
    private const int CallbackMessage = WmApp + 17;
    private const int IconId = 1;
    private const int WmNull = 0x0000;
    private const int WmLButtonUp = 0x0202;
    private const int WmRButtonUp = 0x0205;
    private const int WmContextMenu = 0x007B;

    private const uint NifMessage = 0x00000001;
    private const uint NifIcon = 0x00000002;
    private const uint NifTip = 0x00000004;
    private const uint NimAdd = 0x00000000;
    private const uint NimModify = 0x00000001;
    private const uint NimDelete = 0x00000002;

    private const uint MfString = 0x00000000;
    private const uint MfChecked = 0x00000008;
    private const uint MfSeparator = 0x00000800;
    private const uint MfGrayed = 0x00000001;

    private const uint TpmRightButton = 0x0002;
    private const uint TpmReturnCmd = 0x0100;
    private const uint TpmNonotify = 0x0080;

    private const uint ImageIcon = 1;
    private const uint LrLoadFromFile = 0x00000010;
    private const uint LrDefaultSize = 0x00000040;

    private readonly AppLog _log;
    private readonly HwndSource _source;
    private readonly IntPtr _hwnd;
    private readonly IntPtr _icon;
    private readonly IntPtr _taskbarCreatedMessage;
    private readonly HwndSourceHook _hook;
    private readonly List<(uint Id, Action? Action)> _menuActions = new();
    private string _tooltip = "AudioRoute";
    private bool _added;
    private bool _menuOpen;
    private bool _disposed;

    public TrayIconService(AppLog log)
    {
        _log = log;
        _taskbarCreatedMessage = NativeMethods.RegisterWindowMessageW("TaskbarCreated");

        var parameters = new HwndSourceParameters("AudioRoute.TrayWindow")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0,
            ExtendedWindowStyle = 0,
            PositionX = 0,
            PositionY = 0
        };
        _source = new HwndSource(parameters);
        _hwnd = _source.Handle;
        _hook = WndProc;
        _source.AddHook(_hook);

        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico");
        _icon = File.Exists(iconPath)
            ? LoadImageW(IntPtr.Zero, iconPath, ImageIcon, 0, 0, LrLoadFromFile | LrDefaultSize)
            : IntPtr.Zero;
        if (_icon == IntPtr.Zero)
        {
            _icon = LoadIconW(IntPtr.Zero, new IntPtr(32512)); // IDI_APPLICATION
        }

        AddIcon();
    }

    public event Action<NativeMethods.POINT>? LeftClick;
    public Func<IReadOnlyList<TrayMenuEntry>>? MenuBuilder;

    public void SetTooltip(string text)
    {
        var normalized = string.IsNullOrWhiteSpace(text) ? "AudioRoute" : text;
        if (string.Equals(_tooltip, normalized, StringComparison.Ordinal)) return;
        _tooltip = normalized;
        if (_disposed) return;
        if (_added) ModifyIcon();
    }

    private void AddIcon()
    {
        if (_disposed || _icon == IntPtr.Zero) return;
        var data = CreateIconData();
        _added = Shell_NotifyIconW(NimAdd, ref data);
        if (!_added)
        {
            _log.Warn("tray", "Shell_NotifyIcon(NIM_ADD) failed; will retry on TaskbarCreated.");
        }
        else
        {
            _log.Info("tray", "Tray icon registered.");
        }
    }

    private void ModifyIcon()
    {
        var data = CreateIconData();
        Shell_NotifyIconW(NimModify, ref data);
    }

    private NOTIFYICONDATAW CreateIconData()
    {
        var tip = _tooltip.Length > 120 ? _tooltip[..120] : _tooltip;
        return new NOTIFYICONDATAW
        {
            cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
            hWnd = _hwnd,
            uID = IconId,
            uFlags = NifMessage | NifIcon | NifTip,
            uCallbackMessage = CallbackMessage,
            hIcon = _icon,
            szTip = tip,
            szInfo = string.Empty,
            szInfoTitle = string.Empty
        };
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == CallbackMessage)
        {
            var notification = lParam.ToInt32() & 0xFFFF;
            switch (notification)
            {
                case WmLButtonUp:
                    GetCursorPos(out var pt);
                    handled = true;
                    LeftClick?.Invoke(pt);
                    return IntPtr.Zero;
                case WmRButtonUp:
                case WmContextMenu:
                    handled = true;
                    ShowContextMenu();
                    return IntPtr.Zero;
            }
        }
        else if (_taskbarCreatedMessage != IntPtr.Zero && msg == (int)_taskbarCreatedMessage)
        {
            _added = false;
            AddIcon();
            handled = true;
        }
        else if (msg == 0x0002) // WM_DESTROY
        {
            _source.RemoveHook(_hook);
        }

        return IntPtr.Zero;
    }

    private void ShowContextMenu()
    {
        if (_menuOpen || _disposed) return;
        _menuOpen = true;
        var menu = CreatePopupMenu();
        if (menu == IntPtr.Zero)
        {
            _menuOpen = false;
            return;
        }

        try
        {
            _menuActions.Clear();
            var entries = MenuBuilder?.Invoke() ?? Array.Empty<TrayMenuEntry>();
            uint nextId = 100;
            foreach (var entry in entries)
            {
                if (entry.IsSeparator)
                {
                    AppendMenuW(menu, MfSeparator, UIntPtr.Zero, null);
                    continue;
                }

                var flags = MfString;
                if (entry.IsChecked) flags |= MfChecked;
                if (!entry.IsEnabled) flags |= MfGrayed;
                var id = nextId++;
                AppendMenuW(menu, flags, new UIntPtr(id), entry.Text);
                _menuActions.Add((id, entry.Action));
            }

            // Required so the popup menu closes when clicking elsewhere.
            SetForegroundWindow(_hwnd);
            GetCursorPos(out var pt);
            var command = TrackPopupMenuEx(menu, TpmRightButton | TpmReturnCmd | TpmNonotify, pt.X, pt.Y, _hwnd, IntPtr.Zero);
            PostMessageW(_hwnd, WmNull, IntPtr.Zero, IntPtr.Zero);
            if (command != 0)
            {
                var action = _menuActions.FirstOrDefault(a => a.Id == command).Action;
                try
                {
                    action?.Invoke();
                }
                catch (Exception ex)
                {
                    _log.Warn("tray", $"Menu action failed: {ex.Message}");
                }
            }
        }
        finally
        {
            DestroyMenu(menu);
            _menuOpen = false;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            if (_added)
            {
                var data = CreateIconData();
                Shell_NotifyIconW(NimDelete, ref data);
                _added = false;
            }
        }
        catch
        {
            // ignore
        }

        try { _source.RemoveHook(_hook); } catch { }
        try { _source.Dispose(); } catch { }
        if (_icon != IntPtr.Zero) DestroyIcon(_icon);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATAW
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;

        public uint dwState;
        public uint dwStateMask;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;

        public uint uVersion;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;

        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Shell_NotifyIconW(uint dwMessage, ref NOTIFYICONDATAW lpData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadImageW(IntPtr hInst, string name, uint type, int cx, int cy, uint fuLoad);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadIconW(IntPtr hInstance, IntPtr lpIconName);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AppendMenuW(IntPtr hMenu, uint uFlags, UIntPtr uIDNewItem, string? lpNewItem);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyMenu(IntPtr hMenu);

    [DllImport("user32.dll")]
    private static extern uint TrackPopupMenuEx(IntPtr hMenu, uint uFlags, int x, int y, IntPtr hwnd, IntPtr lptpm);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessageW(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out NativeMethods.POINT lpPoint);
}
