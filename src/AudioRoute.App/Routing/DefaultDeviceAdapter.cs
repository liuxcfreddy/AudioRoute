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

/// <summary>
/// Switches the Windows default capture endpoint (console + communications roles).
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
        var naudioRole = role switch
        {
            AudioRole.Communications => Role.Communications,
            _ => Role.Console
        };
        var result = _coreAudio.GetDefaultEndpoint(DataFlow.Capture, naudioRole);
        return result ?? (null, null);
    }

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

    public void Dispose()
    {
        // Nothing to dispose: COM clients are scoped to each call.
    }
}
