using AudioRoute.App.Diagnostics;
using AudioRoute.App.Interop;
using AudioRoute.App.Models;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace AudioRoute.App.Audio;

public enum AudioChangeKind
{
    Devices,
    DefaultRender,
    DefaultCapture,
    DefaultCommunicationCapture,
    DefaultCommunicationRender,
    Session
}

public sealed record EndpointRecord(
    string Id,
    string Name,
    AudioDeviceKind Kind,
    AudioEndpointState State,
    bool IsBluetooth);

/// <summary>Master volume / mute of a default endpoint (playback master volume or capture input level).</summary>
public sealed record EndpointVolumeInfo(double Volume, bool Muted, bool Available);

public sealed class SessionHandle : IDisposable
{
    public required string SessionKey { get; init; }
    public required ResolvedProcessInfo Process { get; init; }
    public required string EndpointId { get; init; }
    public required AudioSessionControl Control { get; init; }
    public required SimpleAudioVolume Volume { get; init; }
    public AudioMeterInformation? Meter { get; init; }
    public bool IsActive { get; init; }
    public double VolumeScalar { get; set; }
    public bool Muted { get; set; }
    public float LastPeak { get; set; }

    public string AppKey => Process.Key;

    public void Dispose()
    {
        try { Meter?.Dispose(); } catch { }
        try { Volume.Dispose(); } catch { }
        try { Control.Dispose(); } catch { }
    }
}

public sealed class CoreAudioService : IDisposable
{
    private readonly MMDeviceEnumerator _enumerator = new();
    private readonly AppLog? _log;
    private MMDeviceNotificationClient? _notification;
    private bool _disposed;

    public CoreAudioService(AppLog? log = null)
    {
        _log = log;
        try
        {
            _notification = _enumerator.CreateNotificationClient(useSynchronizationContext: false);
            _notification.DeviceStateChanged += (_, _) => Changed?.Invoke(AudioChangeKind.Devices);
            _notification.DeviceAdded += (_, _) => Changed?.Invoke(AudioChangeKind.Devices);
            _notification.DeviceRemoved += (_, _) => Changed?.Invoke(AudioChangeKind.Devices);
            _notification.DefaultDeviceChanged += (_, args) =>
            {
                var kind = args.Flow == DataFlow.Render
                    ? (args.Role == Role.Communications ? AudioChangeKind.DefaultCommunicationRender : AudioChangeKind.DefaultRender)
                    : (args.Role == Role.Communications ? AudioChangeKind.DefaultCommunicationCapture : AudioChangeKind.DefaultCapture);
                Changed?.Invoke(kind);
            };
        }
        catch (Exception ex)
        {
            // Enumeration still works without notifications.
            _log?.Debug("audio", $"Core Audio notification client unavailable: {ex.Message}");
        }
    }

    public event Action<AudioChangeKind>? Changed;

    public List<EndpointRecord> EnumerateEndpoints(AudioDeviceKind kind)
    {
        var result = new List<EndpointRecord>();
        var flow = kind == AudioDeviceKind.Playback ? DataFlow.Render : DataFlow.Capture;
        // Exclude NotPresent: Windows keeps many stale phantom endpoints that would flood the UI.
        var states = DeviceState.Active | DeviceState.Disabled | DeviceState.Unplugged;
        MMDeviceCollection? collection = null;
        try
        {
            collection = _enumerator.EnumerateAudioEndPoints(flow, states);
            for (var i = 0; i < collection.Count; i++)
            {
                MMDevice? device = null;
                try
                {
                    device = collection[i];
                    var id = device.ID;
                    var name = SafeFriendlyName(device);
                    result.Add(new EndpointRecord(id, name, kind, MapState(device.State), LooksLikeBluetooth(name)));
                }
                catch (Exception ex)
                {
                    // Ignore a single broken endpoint.
                    _log?.Debug("audio", $"Skipping broken endpoint: {ex.Message}");
                }
                finally
                {
                    try { device?.Dispose(); } catch { }
                }
            }
        }
        catch (Exception ex)
        {
            // Return whatever was collected.
            _log?.Debug("audio", $"Endpoint enumeration failed: {ex.Message}");
        }
        finally
        {
            try { collection?.Dispose(); } catch { }
        }

        return result;
    }

    public (string? Id, string? Name)? GetDefaultEndpoint(DataFlow flow, Role role)
    {
        MMDevice? device = null;
        try
        {
            device = _enumerator.GetDefaultAudioEndpoint(flow, role);
            return (device.ID, SafeFriendlyName(device));
        }
        catch
        {
            // No default endpoint for this flow/role; callers treat null as unavailable.
            return null;
        }
        finally
        {
            try { device?.Dispose(); } catch { }
        }
    }

    /// <summary>Reads master volume and mute of the current default endpoint (window's "master output" or "input level").</summary>
    public EndpointVolumeInfo GetDefaultEndpointVolume(DataFlow flow, Role role)
    {
        MMDevice? device = null;
        try
        {
            device = _enumerator.GetDefaultAudioEndpoint(flow, role);
            var volume = device.AudioEndpointVolume;
            return new EndpointVolumeInfo(Math.Clamp(volume.MasterVolumeLevelScalar, 0f, 1f), volume.Mute, true);
        }
        catch
        {
            // Default endpoint missing or endpoint does not expose volume control.
            return new EndpointVolumeInfo(0, false, false);
        }
        finally
        {
            try { device?.Dispose(); } catch { }
        }
    }

    public bool TrySetDefaultEndpointVolume(DataFlow flow, Role role, double scalar, out string error)
    {
        MMDevice? device = null;
        try
        {
            device = _enumerator.GetDefaultAudioEndpoint(flow, role);
            device.AudioEndpointVolume.MasterVolumeLevelScalar = (float)Math.Clamp(scalar, 0.0, 1.0);
            error = string.Empty;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
        finally
        {
            try { device?.Dispose(); } catch { }
        }
    }

    public bool TrySetDefaultEndpointMute(DataFlow flow, Role role, bool muted, out string error)
    {
        MMDevice? device = null;
        try
        {
            device = _enumerator.GetDefaultAudioEndpoint(flow, role);
            device.AudioEndpointVolume.Mute = muted;
            error = string.Empty;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
        finally
        {
            try { device?.Dispose(); } catch { }
        }
    }

    /// <summary>Reads all active render sessions and returns live handles. Caller owns disposal.</summary>
    public List<SessionHandle> ReadSessions(ProcessMap processMap)
    {
        var handles = new List<SessionHandle>();
        MMDeviceCollection? devices = null;
        try
        {
            devices = _enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
            for (var d = 0; d < devices.Count; d++)
            {
                MMDevice? device = null;
                try
                {
                    device = devices[d];
                    var endpointId = device.ID;
                    var manager = device.AudioSessionManager;
                    manager.RefreshSessions();
                    var sessions = manager.Sessions;
                    for (var s = 0; s < sessions.Count; s++)
                    {
                        AudioSessionControl? control = null;
                        try
                        {
                            control = sessions[s];
                            if (control.IsSystemSoundsSession) continue;
                            if (control.GetProcessID is 0 or 4) continue;
                            var state = control.State;
                            if (state == AudioSessionState.AudioSessionStateExpired) continue;

                            var pid = (int)control.GetProcessID;
                            var resolved = ProcessResolver.Resolve(pid, processMap);
                            if (resolved is null) continue;

                            string instanceId;
                            try { instanceId = control.GetSessionInstanceIdentifier; }
                            catch
                            {
                                // Some sessions do not provide an instance identifier; fall back to a stable pid/endpoint key.
                                instanceId = $"{pid}:{endpointId}";
                            }

                            var volume = control.SimpleAudioVolume;
                            AudioMeterInformation? meter = null;
                            try { meter = control.AudioMeterInformation; }
                            catch
                            {
                                // Meter unavailable for this session; level metering falls back to zero.
                            }

                            double vol;
                            bool mute;
                            try { vol = volume.Volume; mute = volume.Mute; }
                            catch
                            {
                                // Session volume unavailable; treat it as full volume and unmuted.
                                vol = 1.0; mute = false;
                            }

                            handles.Add(new SessionHandle
                            {
                                SessionKey = $"{endpointId}|{instanceId}",
                                Process = resolved,
                                EndpointId = endpointId,
                                Control = control,
                                Volume = volume,
                                Meter = meter,
                                IsActive = state == AudioSessionState.AudioSessionStateActive,
                                VolumeScalar = Math.Clamp(vol, 0.0, 1.0),
                                Muted = mute,
                                LastPeak = 0f
                            });
                            control = null; // ownership transferred
                        }
                        catch (Exception ex)
                        {
                            _log?.Debug("audio", $"Skipping unreadable audio session: {ex.Message}");
                            try { control?.Dispose(); } catch { }
                        }
                    }
                }
                catch (Exception ex)
                {
                    // Skip this endpoint.
                    _log?.Debug("audio", $"Skipping unreadable endpoint sessions: {ex.Message}");
                }
                finally
                {
                    try { device?.Dispose(); } catch { }
                }
            }
        }
        catch (Exception ex)
        {
            // Return collected handles.
            _log?.Debug("audio", $"Session enumeration failed: {ex.Message}");
        }
        finally
        {
            try { devices?.Dispose(); } catch { }
        }

        return handles;
    }

    public static string SafeFriendlyName(MMDevice device)
    {
        try
        {
            var name = device.FriendlyName;
            if (!string.IsNullOrWhiteSpace(name)) return name.Trim();
        }
        catch
        {
            // fall through
        }

        return "音频设备";
    }

    public static bool LooksLikeBluetooth(string name)
    {
        var n = name.ToLowerInvariant();
        return n.Contains("hands-free") || n.Contains("handsfree") || n.Contains("bluetooth") || n.Contains("蓝牙")
               || n.Contains("免提") || n.Contains("airpods") || n.Contains("air4") || n.Contains("buds") || n.Contains("spark");
    }

    public static AudioEndpointState MapState(DeviceState state)
    {
        var s = state & (DeviceState.Active | DeviceState.Disabled | DeviceState.NotPresent | DeviceState.Unplugged);
        if ((s & DeviceState.Active) != 0) return AudioEndpointState.Active;
        if ((s & DeviceState.Disabled) != 0) return AudioEndpointState.Disabled;
        if ((s & DeviceState.Unplugged) != 0) return AudioEndpointState.Unplugged;
        if ((s & DeviceState.NotPresent) != 0) return AudioEndpointState.NotPresent;
        return AudioEndpointState.NotPresent;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _notification?.Dispose(); } catch { }
        try { _enumerator.Dispose(); } catch { }
    }
}
