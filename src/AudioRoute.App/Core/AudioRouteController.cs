using System.Collections.Concurrent;
using System.Diagnostics;
using System.Windows.Media;
using AudioRoute.App.Audio;
using AudioRoute.App.Diagnostics;
using AudioRoute.App.Interop;
using AudioRoute.App.Models;
using AudioRoute.App.Routing;
using AudioRoute.App.Storage;
using NAudio.CoreAudioApi;

namespace AudioRoute.App.Core;

public sealed partial class AudioRouteController : IDisposable
{
    private sealed class RuntimeApp
    {
        public AppIdentity Identity { get; init; } = new();
        public string Key => Identity.Key;
        public string DisplayName { get; init; } = string.Empty;
        public string? ExePath { get; init; }
        public ImageSource? Icon { get; init; }
        public bool HasLiveSessions { get; init; }
        public bool IsActive { get; init; }
        public int SessionCount { get; init; }
        public double Volume { get; set; } = 1.0;
        public bool Muted { get; set; }
        public HashSet<string> SessionKeys { get; init; } = new(StringComparer.Ordinal);
        public HashSet<string> SessionEndpointIds { get; init; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<int> Pids { get; init; } = new();

        public bool HasRoute { get; set; }
        public string? PrimaryEndpointId { get; set; }
        public string? PrimaryEndpointName { get; set; }
        public AudioRouteState RouteState { get; set; } = AudioRouteState.None;
        public string RouteStatusText { get; set; } = string.Empty;
    }

    private readonly AppPaths _paths;
    private readonly AppLog _log;
    private readonly EventRing _events;
    private readonly RouteStore _routeStore;
    private readonly UiSettingsStore _uiStore;
    private readonly CoreAudioService _core;
    private readonly PolicyAdapter _policy;
    private readonly DefaultDeviceAdapter _defaults;

    private readonly object _gate = new();
    private readonly object _sessionGate = new();

    private RoutesConfig _config;
    private UiConfig _ui;
    private string? _configWarning;
    private Dictionary<string, RuntimeApp> _runtime = new(StringComparer.OrdinalIgnoreCase);
    private List<SessionHandle> _sessions = new();
    private Dictionary<string, (AudioRouteState State, string Text)> _announcedRoutes = new(StringComparer.OrdinalIgnoreCase);

    private List<EndpointRecord> _playbackEndpoints = new();
    private List<EndpointRecord> _captureEndpoints = new();
    private string? _defaultRenderId;
    private string? _defaultRenderMultimediaId;
    private string? _defaultRenderCommId;
    private string? _defaultRenderCommName;
    private double _outputVolume;
    private bool _outputMuted;
    private bool _outputVolumeAvailable;
    private double _inputVolume;
    private bool _inputMuted;
    private bool _inputVolumeAvailable;
    private string? _defaultMicId;
    private string? _defaultMicName;
    private string? _defaultCommMicId;
    private string? _defaultCommMicName;
    private string? _defaultPlaybackName;
    private bool _defaultsInitialized;

    private AppSnapshot _snapshot = AppSnapshot.Empty;
    private Dictionary<string, float> _peaks = new(StringComparer.OrdinalIgnoreCase);

    private readonly Timer _refreshTimer;
    private readonly Timer _debounceTimer;
    private readonly Timer _meterTimer;
    private readonly Timer _saveTimer;
    private int _refreshPending;
    private int _refreshAgain;
    private int _meterBusy;
    private int _routesDirty;
    private volatile bool _meteringActive = true;
    private bool _disposed;

    /// <summary>
    /// Set by the UI while the main window or flyout is visible. Hidden background mode skips 60 ms meter
    /// polling and relaxes the reconciliation tick from 1 s to 2 s (device/default events still refresh immediately).
    /// </summary>
    public bool MeteringActive
    {
        get => _meteringActive;
        set
        {
            if (_meteringActive == value) return;
            _meteringActive = value;
            try
            {
                var interval = value ? 1000 : 2000;
                _refreshTimer.Change(interval, interval);
            }
            catch (ObjectDisposedException)
            {
                // shutting down
            }
        }
    }

    public AudioRouteController(AppPaths paths, AppLog log, EventRing events)
    {
        _paths = paths;
        _log = log;
        _events = events;
        _paths.EnsureCreated();

        _routeStore = new RouteStore(paths, log);
        _uiStore = new UiSettingsStore(paths, log);
        _ui = _uiStore.Load();
        _log.SetLevel(_ui.LogLevel);
        _log.SetComponent("app");
        _config = _routeStore.Load();
        _configWarning = _routeStore.LastLoadWarning;

        _policy = new PolicyAdapter();
        _policy.Probe();
        _defaults = new DefaultDeviceAdapter(_core = new CoreAudioService(_log));
        _defaults.Probe();
        _core.Changed += OnCoreAudioChanged;

        _log.Info("system", $"AudioRoute {typeof(AudioRouteController).Assembly.GetName().Version} starting; policy={_policy.StatusText}; defaultDevice={_defaults.StatusText}");
        Record("INFO", "system", $"按应用播放端点接口：{_policy.StatusText}；默认输出/麦克风切换：{_defaults.StatusText}");

        lock (_gate)
        {
            RefreshLocked();
        }

        _refreshTimer = new Timer(_ => RequestRefresh(), null, 1000, 1000);
        _debounceTimer = new Timer(_ => RequestRefresh(), null, Timeout.Infinite, Timeout.Infinite);
        _meterTimer = new Timer(_ => ReadMeters(), null, 60, 60);
        _saveTimer = new Timer(_ => SaveDebounced(), null, Timeout.Infinite, Timeout.Infinite);
    }

    public event Action? StateChanged;
    public event Action? ExitRequested;

    public AppPaths Paths => _paths;
    public AppLog Log => _log;

    public AppSnapshot Snapshot => Volatile.Read(ref _snapshot);

    public void RequestExit() => ExitRequested?.Invoke();

    public UiConfig GetUiSettings()
    {
        lock (_gate)
        {
            return new UiConfig
            {
                SchemaVersion = _ui.SchemaVersion,
                OnboardingCompleted = _ui.OnboardingCompleted,
                LastFlyoutTab = _ui.LastFlyoutTab,
                Window = new WindowPlacementConfig
                {
                    Left = _ui.Window.Left,
                    Top = _ui.Window.Top,
                    Width = _ui.Window.Width,
                    Height = _ui.Window.Height,
                    Maximized = _ui.Window.Maximized
                },
                PlaybackFallbackToDefault = _ui.PlaybackFallbackToDefault,
                BufferProfile = _ui.BufferProfile,
                LogLevel = _ui.LogLevel,
                Theme = _ui.Theme,
                LastExportDirectory = _ui.LastExportDirectory
            };
        }
    }

    public float GetPeak(string appKey)
    {
        var peaks = Volatile.Read(ref _peaks);
        return peaks.TryGetValue(appKey, out var v) ? v : 0f;
    }

    public IReadOnlyList<RouteEventItem> GetRecentEvents() => _events.Snapshot();

    public void SetUiSettings(Action<UiConfig> mutate)
    {
        lock (_gate)
        {
            mutate(_ui);
            if (_ui.LogLevel is not ("debug" or "info" or "warn" or "error")) _ui.LogLevel = "info";
            if (_ui.Theme is not ("dark" or "light")) _ui.Theme = "dark";
            _log.SetLevel(_ui.LogLevel);
            _uiStore.Save(_ui);
        }
    }

    private void RaiseStateChanged()
    {
        try { StateChanged?.Invoke(); } catch (Exception ex) { _log.Warn("StateChanged handler failed: " + ex.Message); }
    }

    private static IEnumerable<int> FindProcessIdsByPath(string exePath)
    {
        var normalized = ProcessResolver.NormalizePathKey(exePath);
        var pids = new List<int>();
        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                var path = ProcessResolver.TryGetExecutablePath(proc.Id);
                if (path is not null && ProcessResolver.NormalizePathKey(path) == normalized) pids.Add(proc.Id);
            }
            catch
            {
                // ignore
            }
            finally
            {
                proc.Dispose();
            }
        }

        return pids;
    }

    private static string DeviceStateText(AudioEndpointState state) => state switch
    {
        AudioEndpointState.Active => "在线",
        AudioEndpointState.Disabled => "已禁用",
        AudioEndpointState.NotPresent => "未连接",
        AudioEndpointState.Unplugged => "已拔出",
        _ => "未知"
    };

    // ---------------------------------------------------------------- persistence

    private void MarkRoutesDirty()
    {
        Interlocked.Exchange(ref _routesDirty, 1);
        try
        {
            _saveTimer.Change(650, Timeout.Infinite);
        }
        catch (ObjectDisposedException)
        {
            // shutting down
        }
    }

    private void SaveDebounced()
    {
        if (_disposed) return;
        lock (_gate)
        {
            if (Interlocked.Exchange(ref _routesDirty, 0) == 1)
            {
                SaveRoutesLocked();
            }
        }
    }

    public void FlushConfig()
    {
        lock (_gate)
        {
            Interlocked.Exchange(ref _routesDirty, 0);
            SaveRoutesLocked();
        }
    }

    private void SaveRoutesLocked()
    {
        try
        {
            Interlocked.Exchange(ref _routesDirty, 0);
            _routeStore.Save(_config);
        }
        catch (Exception ex)
        {
            _log.Error("save routes failed: " + ex.Message);
        }
    }

    public void AddEvent(string level, string category, string message) => Record(level, category, message);

    private void Record(string level, string component, string message)
    {
        var normalized = level.ToUpperInvariant();
        _events.Add(component, normalized, message);
        switch (normalized)
        {
            case "WARN": _log.Warn(component, message); break;
            case "ERROR": _log.Error(component, message); break;
            case "DEBUG": _log.Debug(component, message); break;
            default: _log.Info(component, message); break;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _refreshTimer.Dispose(); } catch { }
        try { _debounceTimer.Dispose(); } catch { }
        try { _meterTimer.Dispose(); } catch { }
        try { _saveTimer.Dispose(); } catch { }

        lock (_gate)
        {
            Interlocked.Exchange(ref _routesDirty, 0);
            SaveRoutesLocked();
            _uiStore.Save(_ui);
        }

        lock (_sessionGate)
        {
            foreach (var handle in _sessions)
            {
                try { handle.Dispose(); } catch { }
            }

            _sessions.Clear();
        }

        _core.Changed -= OnCoreAudioChanged;
        _defaults.Dispose();
        _policy.Dispose();
        _core.Dispose();
        _log.Info("system", "AudioRoute stopped.");
    }
}
