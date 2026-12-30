using System.Runtime.InteropServices;
using System.Windows.Interop;
using AudioRoute.App.Diagnostics;
using AudioRoute.App.Interop;
using static AudioRoute.App.Interop.TrayNativeMethods;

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
    public event Action? NotificationClicked;
    public Func<IReadOnlyList<TrayMenuEntry>>? MenuBuilder;

    public bool ShowNotification(string title, string message)
    {
        if (_disposed || !_added) return false;
        var data = CreateIconData();
        data.uFlags = NifMessage | NifIcon | NifTip | NifInfo;
        data.szInfoTitle = Truncate(title, 63);
        data.szInfo = Truncate(message, 255);
        data.dwInfoFlags = NiifInfo | NiifRespectQuietTime;
        var ok = Shell_NotifyIconW(NimModify, ref data);
        if (!ok)
        {
            _log.Warn("tray", "Shell_NotifyIcon(NIM_MODIFY, NIF_INFO) failed.");
        }

        return ok;
    }

    private static string Truncate(string? text, int maxLength)
    {
        var value = (text ?? string.Empty).Trim();
        return value.Length <= maxLength ? value : value[..maxLength];
    }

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
                    NativeMethods.GetCursorPos(out var pt);
                    handled = true;
                    LeftClick?.Invoke(pt);
                    return IntPtr.Zero;
                case WmRButtonUp:
                case WmContextMenu:
                    handled = true;
                    ShowContextMenu();
                    return IntPtr.Zero;
                case NinBalloonUserClick:
                    handled = true;
                    NotificationClicked?.Invoke();
                    return IntPtr.Zero;
            }
        }
        else if (_taskbarCreatedMessage != IntPtr.Zero && msg == _taskbarCreatedMessage.ToInt64())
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
            NativeMethods.SetForegroundWindow(_hwnd);
            NativeMethods.GetCursorPos(out var pt);
            var command = TrackPopupMenuEx(menu, TpmRightButton | TpmReturnCmd | TpmNonotify, pt.X, pt.Y, _hwnd, IntPtr.Zero);
            NativeMethods.PostMessageW(_hwnd, WmNull, IntPtr.Zero, IntPtr.Zero);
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
}
