using AudioRoute.App.Audio;
using AudioRoute.App.Interop;
using NAudio.CoreAudioApi;

namespace AudioRoute.App.Routing;

public sealed record DefaultMicrophoneSetResult(
    bool Success,
    bool ConsoleOk,
    bool CommunicationsOk,
    int HResult,
    string Message);

public sealed record DefaultPlaybackSetResult(
    bool Success,
    bool ConsoleOk,
    bool MultimediaOk,
    bool CommunicationsOk,
    int HResult,
    string Message);

/// <summary>
/// Switches the Windows default audio endpoints: playback (console + multimedia + communications roles)
/// and capture (console + communications roles).
/// NOTE: the COM client is created and used on the same thread per call; the IPolicyConfig
/// RCW is apartment-bound and must not be cached across threads (e.g. STA UI -> MTA worker).
/// </summary>
public sealed class DefaultDeviceAdapter : IDisposable
{
    private readonly CoreAudioService _coreAudio;
    private readonly object _gate = new();
    private bool _initAttempted;
    private int _initError;

    public DefaultDeviceAdapter(CoreAudioService coreAudio)
    {
        _coreAudio = coreAudio;
    }

    public bool IsAvailable { get; private set; }
    public string StatusText { get; private set; } = "尚未检测";

    public bool Probe()
    {
        lock (_gate)
        {
            if (_initAttempted) return IsAvailable;
            _initAttempted = true;
            try
            {
                using var client = new PolicyConfigClient();
                IsAvailable = true;
                StatusText = "可用";
                return true;
            }
            catch (Exception ex)
            {
                IsAvailable = false;
                _initError = ex.HResult;
                StatusText = $"接口不可用 (0x{ex.HResult:X8})";
                return false;
            }
        }
    }

    public (string? Id, string? Name) GetDefaultMicrophone(AudioRole role)
    {
        var result = _coreAudio.GetDefaultEndpoint(DataFlow.Capture, ToNaudioRole(role));
        return result ?? (null, null);
    }

    public (string? Id, string? Name) GetDefaultPlayback(AudioRole role)
    {
        var result = _coreAudio.GetDefaultEndpoint(DataFlow.Render, ToNaudioRole(role));
        return result ?? (null, null);
    }

    private static Role ToNaudioRole(AudioRole role) => role switch
    {
        AudioRole.Multimedia => Role.Multimedia,
        AudioRole.Communications => Role.Communications,
        _ => Role.Console
    };

    /// <summary>Sets both the default capture endpoint and the default communications capture endpoint.</summary>
    public DefaultMicrophoneSetResult SetDefaultMicrophone(string endpointId)
    {
        if (string.IsNullOrWhiteSpace(endpointId))
        {
            return new DefaultMicrophoneSetResult(false, false, false, unchecked((int)0x80070057), "无效的麦克风设备 ID");
        }

        lock (_gate)
        {
            try
            {
                using var client = new PolicyConfigClient();
                var consoleHr = client.SetDefaultEndpoint(endpointId, AudioRole.Console);
                var commHr = client.SetDefaultEndpoint(endpointId, AudioRole.Communications);

                var consoleNow = GetDefaultMicrophone(AudioRole.Console).Id;
                var commNow = GetDefaultMicrophone(AudioRole.Communications).Id;
                var consoleOk = string.Equals(consoleNow, endpointId, StringComparison.OrdinalIgnoreCase);
                var commOk = string.Equals(commNow, endpointId, StringComparison.OrdinalIgnoreCase);

                if (consoleOk && commOk)
                {
                    return new DefaultMicrophoneSetResult(true, true, true, 0, "已设为系统默认麦克风");
                }

                var error = consoleHr < 0 ? consoleHr : commHr < 0 ? commHr : unchecked((int)0x80004005);
                var which = consoleOk ? (commOk ? "" : "默认通信输入") : (commOk ? "默认输入" : "默认输入与默认通信输入");
                return new DefaultMicrophoneSetResult(false, consoleOk, commOk, error, $"{which}未能切换到目标设备");
            }
            catch (Exception ex)
            {
                return new DefaultMicrophoneSetResult(false, false, false, ex.HResult, "默认设备切换接口调用失败：" + ex.Message);
            }
        }
    }

    /// <summary>
    /// Sets the default playback endpoint for all three render roles (console, multimedia, communications)
    /// and verifies each role by reading the Windows default back. Setting every render role makes the
    /// switch global: media players, games and communication apps all follow the chosen device.
    /// </summary>
    public DefaultPlaybackSetResult SetDefaultPlayback(string endpointId)
    {
        if (string.IsNullOrWhiteSpace(endpointId))
        {
            return new DefaultPlaybackSetResult(false, false, false, false, unchecked((int)0x80070057), "无效的播放设备 ID");
        }

        lock (_gate)
        {
            try
            {
                using var client = new PolicyConfigClient();
                var consoleHr = client.SetDefaultEndpoint(endpointId, AudioRole.Console);
                var multiHr = client.SetDefaultEndpoint(endpointId, AudioRole.Multimedia);
                var commHr = client.SetDefaultEndpoint(endpointId, AudioRole.Communications);

                var consoleOk = Matches(GetDefaultPlayback(AudioRole.Console).Id, endpointId);
                var multiOk = Matches(GetDefaultPlayback(AudioRole.Multimedia).Id, endpointId);
                var commOk = Matches(GetDefaultPlayback(AudioRole.Communications).Id, endpointId);

                if (consoleOk && multiOk && commOk)
                {
                    return new DefaultPlaybackSetResult(true, true, true, true, 0, "已设为系统默认输出");
                }

                var error = consoleHr < 0 ? consoleHr : multiHr < 0 ? multiHr : commHr < 0 ? commHr : unchecked((int)0x80004005);
                var failed = new List<string>();
                if (!consoleOk) failed.Add("默认输出");
                if (!multiOk) failed.Add("默认多媒体输出");
                if (!commOk) failed.Add("默认通信输出");
                return new DefaultPlaybackSetResult(false, consoleOk, multiOk, commOk, error, $"{string.Join("、", failed)}未能切换到目标设备");
            }
            catch (Exception ex)
            {
                return new DefaultPlaybackSetResult(false, false, false, false, ex.HResult, "默认设备切换接口调用失败：" + ex.Message);
            }
        }
    }

    private static bool Matches(string? current, string expected)
        => string.Equals(current, expected, StringComparison.OrdinalIgnoreCase);

    public void Dispose()
    {
        // Nothing to dispose: COM clients are scoped to each call.
    }
}
