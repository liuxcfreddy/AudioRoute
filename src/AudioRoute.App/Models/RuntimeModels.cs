using System.Windows.Media;

namespace AudioRoute.App.Models;

public enum AudioDeviceKind
{
    Playback,
    Microphone
}

public enum AudioEndpointState
{
    Active,
    Disabled,
    NotPresent,
    Unplugged,
    Unknown
}

public enum AudioRouteState
{
    None,
    Routed,
    PendingActivation,
    Fallback,
    TargetMissing,
    Manual,
    Failed
}

public sealed class AudioDeviceItem
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public AudioDeviceKind Kind { get; init; }
    public AudioEndpointState State { get; init; } = AudioEndpointState.Unknown;
    public bool IsDefault { get; init; }
    public bool IsDefaultCommunication { get; init; }
    public bool IsBluetooth { get; init; }
    public bool IsHidden { get; init; }
    public double Volume { get; init; }
    public bool Muted { get; init; }

    public bool IsOnline => State == AudioEndpointState.Active;
    public string StateText => State switch
    {
        AudioEndpointState.Active => IsBluetooth ? "在线 · 蓝牙" : "在线",
        AudioEndpointState.Disabled => "已禁用",
        AudioEndpointState.NotPresent => "未连接",
        AudioEndpointState.Unplugged => "已拔出",
        _ => "未知"
    };

    public string Glyph => DeviceGlyphs.For(Name, Kind, IsBluetooth);
}

public sealed class MicrophoneDeviceItem
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public AudioEndpointState State { get; init; } = AudioEndpointState.Unknown;
    public bool IsDefault { get; init; }
    public bool IsDefaultCommunication { get; init; }
    public bool IsBluetooth { get; init; }
    public bool IsHidden { get; init; }

    public bool IsOnline => State == AudioEndpointState.Active;
    public bool IsDefaultAny => IsDefault || IsDefaultCommunication;
    public string StateText => State switch
    {
        AudioEndpointState.Active => IsBluetooth ? "在线 · 蓝牙" : "在线",
        AudioEndpointState.Disabled => "已禁用",
        AudioEndpointState.NotPresent => "未连接",
        AudioEndpointState.Unplugged => "已拔出",
        _ => "未知"
    };

    public string BadgeText
    {
        get
        {
            if (IsDefault && IsDefaultCommunication) return "默认 · 通信";
            if (IsDefault) return "默认输入";
            if (IsDefaultCommunication) return "默认通信";
            return string.Empty;
        }
    }

    public string Glyph => DeviceGlyphs.For(Name, AudioDeviceKind.Microphone, IsBluetooth);
}

public sealed class AudioAppItem
{
    public AppIdentity Identity { get; init; } = new();
    public string Key => Identity.Key;
    public string DisplayName { get; init; } = string.Empty;
    public ImageSource? Icon { get; init; }

    public bool HasRoute { get; init; }
    public string? PrimaryEndpointId { get; init; }
    public string? PrimaryEndpointName { get; init; }
    public AudioRouteState RouteState { get; init; }
    public string RouteStatusText { get; init; } = string.Empty;
    public bool IsFallback => RouteState == AudioRouteState.Fallback;

    public bool IsPlaying { get; init; }
    public bool IsActive { get; init; }
    public int SessionCount { get; init; }
    public double Volume { get; init; } = 1.0;
    public bool Muted { get; init; }
    public bool IsRunning { get; init; } = true;

    public string KindText => IsRunning ? (IsActive ? "正在播放" : "已暂停") : "未运行";
}

public sealed class RouteEventItem
{
    public DateTime Timestamp { get; init; } = DateTime.Now;
    public string Category { get; init; } = "app";
    public string Level { get; init; } = "INFO";
    public string Message { get; init; } = string.Empty;

    public string TimeText => Timestamp.ToString("HH:mm:ss");
    public string Line => $"{TimeText}  [{Level}]  {Message}";
}

public sealed class AppSnapshot
{
    public IReadOnlyList<AudioDeviceItem> PlaybackDevices { get; init; } = Array.Empty<AudioDeviceItem>();
    public IReadOnlyList<MicrophoneDeviceItem> CaptureDevices { get; init; } = Array.Empty<MicrophoneDeviceItem>();
    public IReadOnlyList<AudioAppItem> Apps { get; init; } = Array.Empty<AudioAppItem>();

    public string? DefaultPlaybackId { get; init; }
    public string? DefaultPlaybackName { get; init; }
    public string? DefaultPlaybackMultimediaId { get; init; }
    public string? DefaultPlaybackCommId { get; init; }
    public string? DefaultPlaybackCommName { get; init; }

    // Master volume of the current default output / current default microphone (endpoint volume).
    public double OutputVolume { get; init; }
    public bool OutputMuted { get; init; }
    public bool OutputVolumeAvailable { get; init; }
    public double InputVolume { get; init; }
    public bool InputMuted { get; init; }
    public bool InputVolumeAvailable { get; init; }
    public string? DefaultMicId { get; init; }
    public string? DefaultMicName { get; init; }
    public string? DefaultCommMicId { get; init; }
    public string? DefaultCommMicName { get; init; }

    public bool PolicyAvailable { get; init; }
    public string PolicyStatusText { get; init; } = string.Empty;
    public bool DefaultDeviceAvailable { get; init; }
    public string DefaultDeviceStatusText { get; init; } = string.Empty;

    public bool HasMicrophone { get; init; }
    public string? ConfigWarning { get; init; }
    public DateTime GeneratedAt { get; init; } = DateTime.Now;

    public static AppSnapshot Empty { get; } = new();
}

public sealed class OperationResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = string.Empty;
    public string? Detail { get; init; }

    public static OperationResult Ok(string message = "") => new() { Success = true, Message = message };
    public static OperationResult Fail(string message, string? detail = null) => new() { Success = false, Message = message, Detail = detail };
}

public static class DeviceGlyphs
{
    public const string Speaker = "\uE767";
    public const string Headphones = "\uE7F6";
    public const string Monitor = "\uE7F4";
    public const string Bluetooth = "\uE702";
    public const string Microphone = "\uE720";
    public const string Usb = "\uE88E";
    public const string Device = "\uE772";

    public static string For(string name, AudioDeviceKind kind, bool isBluetooth)
    {
        var n = name.ToLowerInvariant();
        if (isBluetooth || n.Contains("bluetooth") || n.Contains("hands-free") || n.Contains("免提") || n.Contains("air4") || n.Contains("airpods"))
        {
            return kind == AudioDeviceKind.Microphone ? Microphone : Bluetooth;
        }

        if (n.Contains("hdmi") || n.Contains("display") || n.Contains("monitor") || n.Contains("显示器") || n.Contains("q27"))
        {
            return Monitor;
        }

        if (kind == AudioDeviceKind.Microphone)
        {
            return Microphone;
        }

        if (n.Contains("headphone") || n.Contains("headset") || n.Contains("耳机") || n.Contains("耳麦"))
        {
            return Headphones;
        }

        return Speaker;
    }
}
