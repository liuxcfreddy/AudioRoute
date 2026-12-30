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

}
