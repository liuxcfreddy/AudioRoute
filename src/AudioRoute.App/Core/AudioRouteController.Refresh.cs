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

public partial class AudioRouteController
{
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

}
