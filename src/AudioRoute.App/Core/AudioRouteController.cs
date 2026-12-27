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

public sealed class AudioRouteController : IDisposable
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
        _defaults = new DefaultDeviceAdapter(_core = new CoreAudioService());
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
            _log.SetLevel(_ui.LogLevel);
            _uiStore.Save(_ui);
        }
    }

    // ---------------------------------------------------------------- refresh

    private void OnCoreAudioChanged(AudioChangeKind kind)
    {
        // Default device notifications matter immediately; debounce all changes briefly.
        try
        {
            _debounceTimer.Change(140, Timeout.Infinite);
        }
        catch (ObjectDisposedException)
        {
            // shutting down
        }
    }

    private void RequestRefresh()
    {
        if (_disposed) return;
        if (Interlocked.Exchange(ref _refreshPending, 1) == 1)
        {
            Interlocked.Exchange(ref _refreshAgain, 1);
            return;
        }

        Task.Run(() =>
        {
            try
            {
                while (true)
                {
                    Interlocked.Exchange(ref _refreshAgain, 0);
                    try
                    {
                        lock (_gate)
                        {
                            RefreshLocked();
                        }
                    }
                    catch (Exception ex)
                    {
                        _log.Error("refresh failed: " + ex.Message);
                    }

                    if (Interlocked.Exchange(ref _refreshAgain, 0) == 0) break;
                }
            }
            finally
            {
                Interlocked.Exchange(ref _refreshPending, 0);
                RaiseStateChanged();
                if (Interlocked.Exchange(ref _refreshAgain, 0) == 1) RequestRefresh();
            }
        });
    }

    private void RefreshLocked()
    {
        if (_disposed) return;

        // 1. endpoints & defaults
        _playbackEndpoints = _core.EnumerateEndpoints(AudioDeviceKind.Playback);
        _captureEndpoints = _core.EnumerateEndpoints(AudioDeviceKind.Microphone);

        var defaultRender = _core.GetDefaultEndpoint(DataFlow.Render, Role.Console);
        var defaultRenderMm = _core.GetDefaultEndpoint(DataFlow.Render, Role.Multimedia);
        var defaultRenderComm = _core.GetDefaultEndpoint(DataFlow.Render, Role.Communications);
        var newDefaultRenderId = defaultRender?.Id;
        var newDefaultRenderName = defaultRender?.Name;
        var defaultMic = _core.GetDefaultEndpoint(DataFlow.Capture, Role.Console);
        var defaultComm = _core.GetDefaultEndpoint(DataFlow.Capture, Role.Communications);
        var newDefaultMicId = defaultMic?.Id;
        var newDefaultCommId = defaultComm?.Id;

        if (_defaultsInitialized)
        {
            if (!string.Equals(_defaultRenderId, newDefaultRenderId, StringComparison.OrdinalIgnoreCase))
            {
                Record("INFO", "audio.output", $"系统默认输出已变更为：{defaultRender?.Name ?? "(无)"}");
            }

            if (!string.Equals(_defaultMicId, newDefaultMicId, StringComparison.OrdinalIgnoreCase))
            {
                Record("INFO", "audio.mic", $"系统默认输入已变更为：{defaultMic?.Name ?? "(无)"}");
            }

            if (!string.Equals(_defaultCommMicId, newDefaultCommId, StringComparison.OrdinalIgnoreCase))
            {
                Record("INFO", "audio.mic", $"系统默认通信输入已变更为：{defaultComm?.Name ?? "(无)"}");
            }
        }

        _defaultRenderId = newDefaultRenderId;
        _defaultPlaybackName = newDefaultRenderName;
        _defaultRenderMultimediaId = defaultRenderMm?.Id;
        _defaultRenderCommId = defaultRenderComm?.Id;
        _defaultRenderCommName = defaultRenderComm?.Name;

        // Master volume of the current default output and the current default microphone.
        var outputVolume = _core.GetDefaultEndpointVolume(DataFlow.Render, Role.Console);
        _outputVolume = outputVolume.Volume;
        _outputMuted = outputVolume.Muted;
        _outputVolumeAvailable = outputVolume.Available;
        var inputVolume = _core.GetDefaultEndpointVolume(DataFlow.Capture, Role.Console);
        _inputVolume = inputVolume.Volume;
        _inputMuted = inputVolume.Muted;
        _inputVolumeAvailable = inputVolume.Available;

        _defaultMicId = newDefaultMicId;
        _defaultMicName = defaultMic?.Name;
        _defaultCommMicId = newDefaultCommId;
        _defaultCommMicName = defaultComm?.Name;
        _defaultsInitialized = true;

        // 2. sessions snapshot
        var processMap = ProcessResolver.BuildMap();
        var newHandles = _core.ReadSessions(processMap);
        List<SessionHandle> oldHandles;
        lock (_sessionGate)
        {
            oldHandles = _sessions;
            _sessions = newHandles;
        }

        foreach (var old in oldHandles)
        {
            try { old.Dispose(); } catch { }
        }

        // 3. runtime apps
        var scene = _config.EnsureDefaultScene();
        var rules = new Dictionary<string, PlaybackRule>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in scene.Playback)
        {
            if (!string.IsNullOrWhiteSpace(r.App.Key)) rules[r.App.Key] = r;
        }

        var runtime = new Dictionary<string, RuntimeApp>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in newHandles.GroupBy(h => h.AppKey, StringComparer.OrdinalIgnoreCase))
        {
            var first = group.First();
            var old = _runtime.TryGetValue(group.Key, out var prev) ? prev : null;
            var icon = IconExtractor.ExtractForPath(first.Process.ExecutablePath) ?? old?.Icon;
            var sessionKeys = group.Select(g => g.SessionKey).ToHashSet(StringComparer.Ordinal);
            var rt = new RuntimeApp
            {
                Identity = new AppIdentity { Kind = "exe", Key = group.Key, DisplayName = first.Process.DisplayName },
                DisplayName = first.Process.DisplayName,
                ExePath = first.Process.ExecutablePath,
                Icon = icon,
                HasLiveSessions = true,
                IsActive = group.Any(g => g.IsActive),
                SessionCount = group.Count(),
                SessionKeys = sessionKeys,
                SessionEndpointIds = group.Select(g => g.EndpointId).ToHashSet(StringComparer.OrdinalIgnoreCase),
                Pids = group.Select(g => g.Process.Pid).ToHashSet(),
                Volume = Math.Clamp(group.First().VolumeScalar, 0.0, 1.0),
                Muted = group.First().Muted
            };

            // Apply saved volume/mute only to sessions we have not seen before.
            if (rules.TryGetValue(rt.Key, out var rule))
            {
                var newKeys = old is null ? sessionKeys : sessionKeys.Where(k => !old.SessionKeys.Contains(k)).ToHashSet(StringComparer.Ordinal);
                if (newKeys.Count > 0)
                {
                    foreach (var handle in group.Where(g => newKeys.Contains(g.SessionKey)))
                    {
                        try
                        {
                            handle.Volume.Volume = (float)rule.Volume;
                            handle.Volume.Mute = rule.Muted;
                            handle.VolumeScalar = rule.Volume;
                            handle.Muted = rule.Muted;
                        }
                        catch
                        {
                            // ignore single-session failure
                        }
                    }

                    rt.Volume = rule.Volume;
                    rt.Muted = rule.Muted;
                }
            }

            runtime[rt.Key] = rt;
        }

        // Saved rules with no live sessions.
        foreach (var rule in rules.Values)
        {
            if (runtime.ContainsKey(rule.App.Key)) continue;
            var path = rule.App.Kind.Equals("exe", StringComparison.OrdinalIgnoreCase) && File.Exists(rule.App.Key) ? rule.App.Key : null;
            runtime[rule.App.Key] = new RuntimeApp
            {
                Identity = rule.App.Clone(),
                DisplayName = string.IsNullOrWhiteSpace(rule.App.DisplayName) ? Path.GetFileNameWithoutExtension(rule.App.Key) : rule.App.DisplayName,
                ExePath = path,
                Icon = IconExtractor.ExtractForPath(path),
                HasLiveSessions = false,
                IsActive = false,
                SessionCount = 0,
                Volume = Math.Clamp(rule.Volume, 0.0, 1.0),
                Muted = rule.Muted,
                HasRoute = true,
                PrimaryEndpointId = rule.PrimaryEndpointId,
                PrimaryEndpointName = rule.PrimaryEndpointName
            };
        }

        // 4. apply / reconcile routing rules
        var activePlayback = _playbackEndpoints.Where(d => d.State == AudioEndpointState.Active).ToList();
        foreach (var rt in runtime.Values)
        {
            if (!rules.TryGetValue(rt.Key, out var rule))
            {
                rt.HasRoute = false;
                rt.RouteState = AudioRouteState.None;
                rt.RouteStatusText = string.Empty;
                continue;
            }

            rt.HasRoute = true;
            rt.PrimaryEndpointId = rule.PrimaryEndpointId;
            var target = activePlayback.FirstOrDefault(d => string.Equals(d.Id, rule.PrimaryEndpointId, StringComparison.OrdinalIgnoreCase));
            if (target is not null)
            {
                rt.PrimaryEndpointName = target.Name;
                if (!string.Equals(rule.PrimaryEndpointName, target.Name, StringComparison.Ordinal))
                {
                    rule.PrimaryEndpointName = target.Name;
                }

                if (string.IsNullOrWhiteSpace(rule.App.DisplayName))
                {
                    rule.App.DisplayName = rt.DisplayName;
                }
            }
            else
            {
                rt.PrimaryEndpointName = rule.PrimaryEndpointName;
            }

            ApplyRuleLocked(rt, rule, target, activePlayback);
        }

        _runtime = runtime;

        // 5. snapshot
        UpdateSnapshotLocked();
    }

    private void ApplyRuleLocked(RuntimeApp rt, PlaybackRule rule, EndpointRecord? target, List<EndpointRecord> activePlayback)
    {
        if (!_policy.IsAvailable)
        {
            SetRouteState(rt, AudioRouteState.Manual, "按应用改道接口不可用，请打开系统音量合成器手动选择输出");
            return;
        }

        if (target is null)
        {
            if (_ui.PlaybackFallbackToDefault)
            {
                var ok = true;
                if (rt.HasLiveSessions)
                {
                    foreach (var pid in rt.Pids)
                    {
                        var current = _policy.GetAppEndpoint((uint)pid);
                        if (!string.IsNullOrEmpty(current))
                        {
                            var clear = _policy.SetAppEndpoint((uint)pid, null);
                            if (!clear.Success) ok = false;
                        }
                    }
                }

                SetRouteState(rt, ok ? AudioRouteState.Fallback : AudioRouteState.Manual,
                    ok ? $"目标设备不可用，已回退到系统默认输出（原目标：{rt.PrimaryEndpointName}）"
                       : $"目标设备不可用，且清除旧路由失败（原目标：{rt.PrimaryEndpointName}）");
            }
            else
            {
                SetRouteState(rt, AudioRouteState.TargetMissing, $"目标设备不可用，等待设备恢复：{rt.PrimaryEndpointName}");
            }

            return;
        }

        if (!rt.HasLiveSessions)
        {
            SetRouteState(rt, AudioRouteState.Routed, $"已指定输出：{target.Name}");
            return;
        }

        var failed = new List<string>();
        foreach (var pid in rt.Pids)
        {
            var console = _policy.GetAppEndpoint((uint)pid, AudioRole.Console);
            var multimedia = _policy.GetAppEndpoint((uint)pid, AudioRole.Multimedia);
            if (string.Equals(console, target.Id, StringComparison.OrdinalIgnoreCase)
                && string.Equals(multimedia, target.Id, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var result = _policy.SetAppEndpoint((uint)pid, target.Id);
            if (!result.Success)
            {
                failed.Add($"{result.Message} [{PolicyAdapter.FormatHResult(result.HResult)}]");
            }
        }

        if (failed.Count == 0)
        {
            if (rt.SessionEndpointIds.Contains(target.Id))
            {
                SetRouteState(rt, AudioRouteState.Routed, $"已定向到 {target.Name}");
            }
            else
            {
                SetRouteState(rt, AudioRouteState.PendingActivation, $"已设为默认输出；应用重新打开声音后生效（当前仍在原设备播放）");
            }
        }
        else
        {
            SetRouteState(rt, AudioRouteState.Manual, $"无法自动定向：{failed[0]}");
        }
    }

    private void SetRouteState(RuntimeApp rt, AudioRouteState state, string text)
    {
        rt.RouteState = state;
        rt.RouteStatusText = text;
        if (!rt.HasRoute) return;

        if (!_announcedRoutes.TryGetValue(rt.Key, out var prev) || prev.State != state || !string.Equals(prev.Text, text, StringComparison.Ordinal))
        {
            _announcedRoutes[rt.Key] = (state, text);
            var level = state is AudioRouteState.Routed or AudioRouteState.PendingActivation ? "INFO" : "WARN";
            Record(level, "routing.playback", $"{rt.DisplayName}：{text}");
        }
    }

    private void UpdateSnapshotLocked()
    {
        var peaks = Volatile.Read(ref _peaks);
        var apps = new List<AudioAppItem>();
        foreach (var rt in _runtime.Values)
        {
            var peak = peaks.TryGetValue(rt.Key, out var p) ? p : 0f;
            apps.Add(new AudioAppItem
            {
                Identity = rt.Identity,
                DisplayName = rt.DisplayName,
                Icon = rt.Icon,
                HasRoute = rt.HasRoute,
                PrimaryEndpointId = rt.PrimaryEndpointId,
                PrimaryEndpointName = rt.PrimaryEndpointName,
                RouteState = rt.RouteState,
                RouteStatusText = rt.RouteStatusText,
                IsActive = rt.IsActive,
                IsPlaying = rt.HasLiveSessions && rt.IsActive && (peak > 0.0002f || rt.SessionCount > 0),
                SessionCount = rt.SessionCount,
                Volume = rt.Volume,
                Muted = rt.Muted,
                IsRunning = rt.HasLiveSessions
            });
        }

        apps = apps
            .OrderByDescending(a => a.IsRunning && a.IsActive)
            .ThenByDescending(a => a.IsRunning)
            .ThenByDescending(a => a.HasRoute)
            .ThenBy(a => a.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var playback = BuildDeviceItems(_playbackEndpoints, AudioDeviceKind.Playback);
        var capture = BuildCaptureItems();

        var snap = new AppSnapshot
        {
            PlaybackDevices = playback,
            CaptureDevices = capture,
            Apps = apps,
            DefaultPlaybackId = _defaultRenderId,
            DefaultPlaybackName = _defaultPlaybackName,
            DefaultPlaybackMultimediaId = _defaultRenderMultimediaId,
            DefaultPlaybackCommId = _defaultRenderCommId,
            DefaultPlaybackCommName = _defaultRenderCommName,
            OutputVolume = _outputVolume,
            OutputMuted = _outputMuted,
            OutputVolumeAvailable = _outputVolumeAvailable,
            InputVolume = _inputVolume,
            InputMuted = _inputMuted,
            InputVolumeAvailable = _inputVolumeAvailable,
            DefaultMicId = _defaultMicId,
            DefaultMicName = _defaultMicName,
            DefaultCommMicId = _defaultCommMicId,
            DefaultCommMicName = _defaultCommMicName,
            PolicyAvailable = _policy.IsAvailable,
            PolicyStatusText = _policy.StatusText,
            DefaultDeviceAvailable = _defaults.IsAvailable,
            DefaultDeviceStatusText = _defaults.StatusText,
            HasMicrophone = capture.Any(c => c.IsOnline),
            ConfigWarning = _configWarning,
            GeneratedAt = DateTime.Now
        };

        Volatile.Write(ref _snapshot, snap);
    }

    private List<AudioDeviceItem> BuildDeviceItems(List<EndpointRecord> endpoints, AudioDeviceKind kind)
    {
        var hiddenIds = kind == AudioDeviceKind.Playback ? _config.DevicePrefs.HiddenPlayback : _config.DevicePrefs.HiddenCapture;
        var result = new List<AudioDeviceItem>();
        foreach (var e in endpoints)
        {
            var isDefault = kind == AudioDeviceKind.Playback
                ? string.Equals(e.Id, _defaultRenderId, StringComparison.OrdinalIgnoreCase)
                : string.Equals(e.Id, _defaultMicId, StringComparison.OrdinalIgnoreCase);
            var isDefaultComm = kind == AudioDeviceKind.Playback
                ? string.Equals(e.Id, _defaultRenderCommId, StringComparison.OrdinalIgnoreCase)
                : string.Equals(e.Id, _defaultCommMicId, StringComparison.OrdinalIgnoreCase);
            result.Add(new AudioDeviceItem
            {
                Id = e.Id,
                Name = e.Name,
                Kind = kind,
                State = e.State,
                IsDefault = isDefault,
                IsDefaultCommunication = isDefaultComm,
                IsBluetooth = e.IsBluetooth,
                IsHidden = hiddenIds.Contains(e.Id, StringComparer.OrdinalIgnoreCase)
            });
        }

        return result
            .OrderByDescending(d => d.IsOnline)
            .ThenBy(d => d.IsHidden)
            .ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private List<MicrophoneDeviceItem> BuildCaptureItems()
    {
        var result = new List<MicrophoneDeviceItem>();
        foreach (var e in _captureEndpoints)
        {
            result.Add(new MicrophoneDeviceItem
            {
                Id = e.Id,
                Name = e.Name,
                State = e.State,
                IsDefault = string.Equals(e.Id, _defaultMicId, StringComparison.OrdinalIgnoreCase),
                IsDefaultCommunication = string.Equals(e.Id, _defaultCommMicId, StringComparison.OrdinalIgnoreCase),
                IsBluetooth = e.IsBluetooth,
                IsHidden = _config.DevicePrefs.HiddenCapture.Contains(e.Id, StringComparer.OrdinalIgnoreCase)
            });
        }

        return result
            .OrderByDescending(d => d.IsOnline)
            .ThenByDescending(d => d.IsDefaultAny)
            .ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    // ---------------------------------------------------------------- meters

    private void ReadMeters()
    {
        if (_disposed || !_meteringActive) return;
        if (Interlocked.Exchange(ref _meterBusy, 1) == 1) return;
        try
        {
            var peaks = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
            lock (_sessionGate)
            {
                foreach (var handle in _sessions)
                {
                    float peak = 0f;
                    try
                    {
                        if (handle.Meter is not null) peak = handle.Meter.MasterPeakValue;
                    }
                    catch
                    {
                        // session vanished; next refresh removes it
                    }

                    if (!peaks.TryGetValue(handle.AppKey, out var existing) || peak > existing)
                    {
                        peaks[handle.AppKey] = Math.Clamp(peak, 0f, 1f);
                    }
                }
            }

            Volatile.Write(ref _peaks, peaks);
        }
        finally
        {
            Interlocked.Exchange(ref _meterBusy, 0);
        }
    }

    private void RaiseStateChanged()
    {
        try { StateChanged?.Invoke(); } catch (Exception ex) { _log.Warn("StateChanged handler failed: " + ex.Message); }
    }

    // ---------------------------------------------------------------- commands

    public OperationResult SetPrimary(string appKey, string endpointId)
    {
        OperationResult result;
        lock (_gate)
        {
            if (!_policy.IsAvailable)
            {
                return OperationResult.Fail("按应用改道接口不可用，请在系统音量合成器中手动选择输出。");
            }

            if (!_runtime.TryGetValue(appKey, out var rt))
            {
                return OperationResult.Fail("应用已不在当前列表中，请刷新后重试。");
            }

            _log.Debug("routing.playback", $"SetPrimary request app={rt.DisplayName} endpoint={endpointId} rt.Volume={rt.Volume:0.00} rt.Muted={rt.Muted} sessions={rt.SessionCount}");

            var target = _playbackEndpoints.FirstOrDefault(d => d.State == AudioEndpointState.Active
                && string.Equals(d.Id, endpointId, StringComparison.OrdinalIgnoreCase));
            if (target is null)
            {
                return OperationResult.Fail("目标播放设备当前不可用。");
            }

            var scene = _config.EnsureDefaultScene();
            var rule = scene.Playback.FirstOrDefault(r => string.Equals(r.App.Key, appKey, StringComparison.OrdinalIgnoreCase));
            if (rule is null)
            {
                rule = new PlaybackRule
                {
                    App = rt.Identity.Clone(),
                    Volume = rt.Volume,
                    Muted = rt.Muted
                };
                scene.Playback.Add(rule);
            }

            rule.App.DisplayName = rt.DisplayName;
            rule.PrimaryEndpointId = target.Id;
            rule.PrimaryEndpointName = target.Name;
            rule.Volume = rt.Volume;
            rule.Muted = rt.Muted;

            var failed = new List<string>();
            if (rt.HasLiveSessions)
            {
                foreach (var pid in rt.Pids)
                {
                    var console = _policy.GetAppEndpoint((uint)pid, AudioRole.Console);
                    var multimedia = _policy.GetAppEndpoint((uint)pid, AudioRole.Multimedia);
                    if (string.Equals(console, target.Id, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(multimedia, target.Id, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var set = _policy.SetAppEndpoint((uint)pid, target.Id);
                    if (!set.Success) failed.Add($"{set.Message} [{PolicyAdapter.FormatHResult(set.HResult)}]");
                }
            }

            SaveRoutesLocked();
            RefreshLocked();

            var current = _runtime.TryGetValue(appKey, out var updated) ? updated : rt;
            if (current.RouteState is AudioRouteState.Routed or AudioRouteState.PendingActivation)
            {
                result = OperationResult.Ok($"{rt.DisplayName}：{current.RouteStatusText}");
            }
            else
            {
                result = OperationResult.Fail($"未能自动定向 {rt.DisplayName}：{current.RouteStatusText}", failed.FirstOrDefault());
            }
        }

        RaiseStateChanged();
        return result;
    }

    public OperationResult ClearRoute(string appKey)
    {
        var appName = appKey;
        lock (_gate)
        {
            var scene = _config.EnsureDefaultScene();
            var removed = scene.Playback.RemoveAll(r => string.Equals(r.App.Key, appKey, StringComparison.OrdinalIgnoreCase));
            if (_runtime.TryGetValue(appKey, out var rt))
            {
                appName = rt.DisplayName;
                if (_policy.IsAvailable)
                {
                    var pids = new HashSet<int>(rt.Pids);
                    if (!rt.HasLiveSessions && !string.IsNullOrWhiteSpace(rt.ExePath))
                    {
                        foreach (var pid in FindProcessIdsByPath(rt.ExePath)) pids.Add(pid);
                    }

                    var foundTargetProcess = false;
                    foreach (var pid in pids)
                    {
                        foundTargetProcess = true;
                        var current = _policy.GetAppEndpoint((uint)pid);
                        if (!string.IsNullOrEmpty(current))
                        {
                            _policy.SetAppEndpoint((uint)pid, null);
                        }
                    }

                    if (!foundTargetProcess)
                    {
                        // The removed app is not running, so Windows' persisted per-app override cannot be
                        // cleared by PID. Clear all per-app overrides; the refresh below immediately
                        // re-applies every remaining saved rule.
                        _policy.ClearAllAppEndpoints();
                    }
                }
            }

            _announcedRoutes.Remove(appKey);
            SaveRoutesLocked();
            RefreshLocked();
        }

        Record("INFO", "routing.playback", $"已让 {appName} 跟随系统默认输出（清除专用路由）");
        RaiseStateChanged();
        return OperationResult.Ok($"已让 {appName} 跟随系统默认输出");
    }

    public OperationResult SetAppVolume(string appKey, double volume)
    {
        volume = Math.Clamp(volume, 0.0, 1.0);
        lock (_gate)
        {
            if (!_runtime.TryGetValue(appKey, out var rt)) return OperationResult.Fail("应用不在当前列表中。");
            rt.Volume = volume;
            var rule = _config.EnsureDefaultScene().Playback.FirstOrDefault(r => string.Equals(r.App.Key, appKey, StringComparison.OrdinalIgnoreCase));
            if (rule is not null) rule.Volume = volume;

            if (rt.HasLiveSessions)
            {
                lock (_sessionGate)
                {
                    foreach (var handle in _sessions.Where(h => string.Equals(h.AppKey, appKey, StringComparison.OrdinalIgnoreCase)))
                    {
                        try
                        {
                            handle.Volume.Volume = (float)volume;
                            handle.VolumeScalar = volume;
                        }
                        catch
                        {
                            // ignore
                        }
                    }
                }
            }

            if (rule is not null) MarkRoutesDirty();
            UpdateSnapshotLocked();
        }

        RaiseStateChanged();
        return OperationResult.Ok();
    }

    public OperationResult SetAppMute(string appKey, bool muted)
    {
        lock (_gate)
        {
            if (!_runtime.TryGetValue(appKey, out var rt)) return OperationResult.Fail("应用不在当前列表中。");
            rt.Muted = muted;
            var rule = _config.EnsureDefaultScene().Playback.FirstOrDefault(r => string.Equals(r.App.Key, appKey, StringComparison.OrdinalIgnoreCase));
            if (rule is not null) rule.Muted = muted;

            if (rt.HasLiveSessions)
            {
                lock (_sessionGate)
                {
                    foreach (var handle in _sessions.Where(h => string.Equals(h.AppKey, appKey, StringComparison.OrdinalIgnoreCase)))
                    {
                        try
                        {
                            handle.Volume.Mute = muted;
                            handle.Muted = muted;
                        }
                        catch
                        {
                            // ignore
                        }
                    }
                }
            }

            if (rule is not null) MarkRoutesDirty();
            UpdateSnapshotLocked();
        }

        RaiseStateChanged();
        return OperationResult.Ok();
    }

    public OperationResult SetDefaultMicrophone(string endpointId)
    {
        OperationResult result;
        lock (_gate)
        {
            var device = _captureEndpoints.FirstOrDefault(d => string.Equals(d.Id, endpointId, StringComparison.OrdinalIgnoreCase));
            if (device is null)
            {
                return OperationResult.Fail("未找到该麦克风设备。");
            }

            if (device.State != AudioEndpointState.Active)
            {
                return OperationResult.Fail($"{device.Name} 当前不可用（{DeviceStateText(device.State)}）。");
            }

            if (!_defaults.IsAvailable)
            {
                return OperationResult.Fail("默认设备切换接口不可用，请打开 Windows 声音设置手动切换。");
            }

            var set = _defaults.SetDefaultMicrophone(device.Id);
            if (set.Success)
            {
                result = OperationResult.Ok($"已把系统默认麦克风设为 {device.Name}");
                Record("INFO", "audio.mic", $"已把 Windows 默认麦克风设为：{device.Name}（默认输入与默认通信输入）");
            }
            else
            {
                result = OperationResult.Fail($"未能把默认麦克风切换为 {device.Name}：{set.Message}", PolicyAdapter.FormatHResult(set.HResult));
                Record("WARN", "audio.mic", $"切换默认麦克风失败：{device.Name}；{set.Message} [{PolicyAdapter.FormatHResult(set.HResult)}]");
            }

            RefreshLocked();
        }

        RaiseStateChanged();
        return result;
    }

    public OperationResult SetDefaultPlayback(string endpointId)
    {
        OperationResult result;
        lock (_gate)
        {
            var device = _playbackEndpoints.FirstOrDefault(d => string.Equals(d.Id, endpointId, StringComparison.OrdinalIgnoreCase));
            if (device is null)
            {
                return OperationResult.Fail("未找到该播放设备。");
            }

            if (device.State != AudioEndpointState.Active)
            {
                return OperationResult.Fail($"{device.Name} 当前不可用（{DeviceStateText(device.State)}）。");
            }

            if (!_defaults.IsAvailable)
            {
                return OperationResult.Fail("默认设备切换接口不可用，请打开 Windows 声音设置手动切换。");
            }

            var set = _defaults.SetDefaultPlayback(device.Id);
            if (set.Success)
            {
                result = OperationResult.Ok($"已将系统默认输出切换为 {device.Name}");
                Record("INFO", "audio.output", $"已把 Windows 默认输出设为：{device.Name}（默认输出、默认多媒体输出与默认通信输出）");
            }
            else
            {
                result = OperationResult.Fail($"未能把默认输出切换为 {device.Name}：{set.Message}", PolicyAdapter.FormatHResult(set.HResult));
                Record("WARN", "audio.output", $"切换默认输出失败：{device.Name}；{set.Message} [{PolicyAdapter.FormatHResult(set.HResult)}]");
            }

            RefreshLocked();
        }

        RaiseStateChanged();
        return result;
    }

    // ---------------------------------------------------------------- endpoint master volume / mute

    public OperationResult SetOutputVolume(double volume)
    {
        var value = Math.Clamp(volume, 0.0, 1.0);
        lock (_gate)
        {
            if (!_core.TrySetDefaultEndpointVolume(DataFlow.Render, Role.Console, value, out var error))
            {
                _log.Warn("audio.output", "设置系统输出音量失败：" + error);
                return OperationResult.Fail("设置系统输出音量失败：" + error);
            }

            _outputVolume = value;
            _outputVolumeAvailable = true;
            UpdateSnapshotLocked();
        }

        RaiseStateChanged();
        return OperationResult.Ok();
    }

    public OperationResult SetOutputMute(bool muted)
    {
        lock (_gate)
        {
            if (!_core.TrySetDefaultEndpointMute(DataFlow.Render, Role.Console, muted, out var error))
            {
                _log.Warn("audio.output", "设置系统输出静音失败：" + error);
                return OperationResult.Fail("设置系统输出静音失败：" + error);
            }

            _outputMuted = muted;
            _outputVolumeAvailable = true;
            UpdateSnapshotLocked();
        }

        Record("INFO", "audio.output", muted ? "系统输出已静音" : "系统输出已取消静音");
        RaiseStateChanged();
        return OperationResult.Ok();
    }

    public OperationResult SetInputVolume(double volume)
    {
        var value = Math.Clamp(volume, 0.0, 1.0);
        lock (_gate)
        {
            if (!_core.TrySetDefaultEndpointVolume(DataFlow.Capture, Role.Console, value, out var error))
            {
                _log.Warn("audio.input", "设置系统默认麦克风音量失败：" + error);
                return OperationResult.Fail("设置系统默认麦克风音量失败：" + error);
            }

            _inputVolume = value;
            _inputVolumeAvailable = true;
            UpdateSnapshotLocked();
        }

        RaiseStateChanged();
        return OperationResult.Ok();
    }

    public OperationResult SetInputMute(bool muted)
    {
        lock (_gate)
        {
            if (!_core.TrySetDefaultEndpointMute(DataFlow.Capture, Role.Console, muted, out var error))
            {
                _log.Warn("audio.input", "设置系统默认麦克风静音失败：" + error);
                return OperationResult.Fail("设置系统默认麦克风静音失败：" + error);
            }

            _inputMuted = muted;
            _inputVolumeAvailable = true;
            UpdateSnapshotLocked();
        }

        Record("INFO", "audio.input", muted ? "系统默认麦克风已静音" : "系统默认麦克风已取消静音");
        RaiseStateChanged();
        return OperationResult.Ok();
    }

    public OperationResult SetDeviceHidden(AudioDeviceKind kind, string endpointId, bool hidden)
    {
        lock (_gate)
        {
            var list = kind == AudioDeviceKind.Playback ? _config.DevicePrefs.HiddenPlayback : _config.DevicePrefs.HiddenCapture;
            list.RemoveAll(id => string.Equals(id, endpointId, StringComparison.OrdinalIgnoreCase));
            if (hidden) list.Add(endpointId);
            SaveRoutesLocked();
            RefreshLocked();
        }

        RaiseStateChanged();
        return OperationResult.Ok(hidden ? "已隐藏设备" : "已显示设备");
    }

    public OperationResult ReapplyAll()
    {
        lock (_gate)
        {
            RefreshLocked();
        }

        Record("INFO", "system", "已重新应用当前路由");
        RaiseStateChanged();
        return OperationResult.Ok("已重新应用当前路由");
    }

    public OperationResult RestoreAllSystemChanges()
    {
        OperationResult result;
        lock (_gate)
        {
            var removedRules = 0;
            var clearedHr = _policy.ClearAllAppEndpoints();
            if (_policy.IsAvailable && clearedHr < 0)
            {
                result = OperationResult.Fail($"清除按应用播放策略失败：{PolicyAdapter.FormatHResult(clearedHr)}");
            }
            else
            {
                foreach (var scene in _config.Scenes)
                {
                    removedRules += scene.Playback.Count;
                    scene.Playback.Clear();
                }

                _announcedRoutes.Clear();
                SaveRoutesLocked();
                RefreshLocked();
                result = OperationResult.Ok($"已清除 {removedRules} 条播放路由并还原 Windows 的按应用输出设置；系统默认麦克风保持不变。");
            }
        }

        if (result.Success) Record("INFO", "system", result.Message);
        RaiseStateChanged();
        return result;
    }

    public string CreateDiagnosticsZip()
    {
        AppSnapshot snap;
        List<RouteEventItem> events;
        string logLevel;
        lock (_gate)
        {
            snap = Snapshot;
            events = _events.Snapshot().ToList();
            logLevel = _ui.LogLevel;
        }

        return DiagnosticsExporter.Export(_paths, _log, snap, events, logLevel);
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
