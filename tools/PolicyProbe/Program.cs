using System.Globalization;
using System.IO;
using System.Text;
using AudioRoute.App.Audio;
using AudioRoute.App.Core;
using AudioRoute.App.Diagnostics;
using AudioRoute.App.Interop;
using AudioRoute.App.Models;
using AudioRoute.App.Routing;
using AudioRoute.App.Storage;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace AudioRoute.PolicyProbe;

internal static class Program
{
    public static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        using var core = new CoreAudioService();
        using var policy = new PolicyAdapter();
        using var defaults = new DefaultDeviceAdapter(core);
        policy.Probe();
        defaults.Probe();

        if (args.Length == 0 || args[0] is "help" or "-h" or "--help")
        {
            PrintHelp();
            return 0;
        }

        try
        {
            switch (args[0])
            {
                case "list":
                    return List(core, policy, defaults);
                case "app-output":
                    return AppOutput(args, policy);
                case "default-mic":
                    return DefaultMic(args, core, defaults);
                case "default-output":
                    return DefaultOutput(args, core, defaults);
                case "endpoint-volume":
                    return EndpointVolume(core, args);
                case "snapshot":
                    return Snapshot(args);
                case "capture":
                    return CaptureLoopback(args);
                case "session-volume":
                    return SessionVolume(core, args);
                default:
                    Console.Error.WriteLine($"未知命令：{args[0]}");
                    PrintHelp();
                    return 2;
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"错误：{ex.GetType().Name}: {ex.Message}");
            return 1;
        }
    }

    private static void PrintHelp()
    {
        Console.WriteLine("""
            PolicyProbe - AudioRoute M0 接口探针

              list
                  列出播放/采集端点与当前默认设备。

              app-output --pid <pid> [--get]
              app-output --pid <pid> --endpoint <endpointId>
              app-output --pid <pid> --endpoint-name <substring>
              app-output --pid <pid> --clear
                  读取、设置或清除按应用播放端点策略（eRender，eConsole + eMultimedia）。

              default-mic
              default-mic --set-name <substring> | --set <endpointId>
                  读取或设置 Windows 默认输入与默认通信输入（eCapture）。

              default-output
              default-output --set-name <substring> | --set <endpointId>
                  读取或设置 Windows 默认输出、默认多媒体输出与默认通信输出（eRender，eConsole/eMultimedia/eCommunications）。

              endpoint-volume [--output] [--input] [--set 0..1] [--mute true|false]
                  读取/设置当前默认输出（总体输出音量）与当前默认麦克风（输入音量/静音）的端点音量（IAudioEndpointVolume）。

              snapshot [--seconds 3]
                  用临时数据目录运行 AudioRouteController 并打印设备/应用/路由快照。

              capture --endpoint-name <substring> [--seconds 2]
                  对指定播放端点做 WASAPI 回环采集，打印音频格式与 RMS（用于验证声音确实路由到该端点）。

              session-volume --process <name> [--mute true|false] [--volume 0..1]
                  查看/设置某个应用的会话音量与静音（用于重置测试状态）。
            """);
    }

    private static int List(CoreAudioService core, PolicyAdapter policy, DefaultDeviceAdapter defaults)
    {
        Console.WriteLine($"PolicyAdapter: {policy.StatusText}; DefaultDeviceAdapter: {defaults.StatusText}");
        foreach (var kind in new[] { AudioDeviceKind.Playback, AudioDeviceKind.Microphone })
        {
            Console.WriteLine();
            Console.WriteLine(kind == AudioDeviceKind.Playback ? "== 播放设备 ==" : "== 采集设备 ==");
            foreach (var d in core.EnumerateEndpoints(kind))
            {
                Console.WriteLine($"  [{d.State,-10}] {d.Name}");
                Console.WriteLine($"      id={d.Id}");
            }
        }

        PrintDefaults(core);
        return 0;
    }

    private static void PrintDefaults(CoreAudioService core)
    {
        var console = core.GetDefaultEndpoint(NAudio.CoreAudioApi.DataFlow.Capture, NAudio.CoreAudioApi.Role.Console);
        var comm = core.GetDefaultEndpoint(NAudio.CoreAudioApi.DataFlow.Capture, NAudio.CoreAudioApi.Role.Communications);
        var render = core.GetDefaultEndpoint(NAudio.CoreAudioApi.DataFlow.Render, NAudio.CoreAudioApi.Role.Console);
        var renderMm = core.GetDefaultEndpoint(NAudio.CoreAudioApi.DataFlow.Render, NAudio.CoreAudioApi.Role.Multimedia);
        var renderComm = core.GetDefaultEndpoint(NAudio.CoreAudioApi.DataFlow.Render, NAudio.CoreAudioApi.Role.Communications);
        Console.WriteLine();
        Console.WriteLine("== 当前默认设备 ==");
        Console.WriteLine($"  默认输入:         {console?.Name ?? "(无)"}  id={console?.Id ?? "-"}");
        Console.WriteLine($"  默认通信输入:     {comm?.Name ?? "(无)"}  id={comm?.Id ?? "-"}");
        Console.WriteLine($"  默认输出:         {render?.Name ?? "(无)"}  id={render?.Id ?? "-"}");
        Console.WriteLine($"  默认多媒体输出:   {renderMm?.Name ?? "(无)"}  id={renderMm?.Id ?? "-"}");
        Console.WriteLine($"  默认通信输出:     {renderComm?.Name ?? "(无)"}  id={renderComm?.Id ?? "-"}");
    }

    private static int EndpointVolume(CoreAudioService core, string[] args)
    {
        var output = HasFlag(args, "--output");
        var input = HasFlag(args, "--input");
        if (!output && !input) output = input = true;
        var setValue = GetArg(args, "--set");
        var muteValue = GetArg(args, "--mute");
        if (output) ApplyEndpointVolume(core, DataFlow.Render, Role.Console, "系统输出", setValue, muteValue);
        if (input) ApplyEndpointVolume(core, DataFlow.Capture, Role.Console, "默认麦克风输入", setValue, muteValue);
        return 0;
    }

    private static void ApplyEndpointVolume(CoreAudioService core, DataFlow flow, Role role, string label, string? setValue, string? muteValue)
    {
        if (setValue is not null)
        {
            if (!double.TryParse(setValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var volume))
            {
                Console.Error.WriteLine($"--set 需要 0..1 的数字：{setValue}");
            }
            else
            {
                var ok = core.TrySetDefaultEndpointVolume(flow, role, volume, out var error);
                Console.WriteLine($"set {label} volume={volume:0.###} => {(ok ? "ok" : "failed: " + error)}");
            }
        }

        if (muteValue is not null)
        {
            if (!bool.TryParse(muteValue, out var mute))
            {
                Console.Error.WriteLine($"--mute 需要 true/false：{muteValue}");
            }
            else
            {
                var ok = core.TrySetDefaultEndpointMute(flow, role, mute, out var error);
                Console.WriteLine($"set {label} mute={mute} => {(ok ? "ok" : "failed: " + error)}");
            }
        }

        var info = core.GetDefaultEndpointVolume(flow, role);
        Console.WriteLine($"{label}: available={info.Available} volume={info.Volume:0.###} ({info.Volume * 100:0}%) muted={info.Muted}");
    }

    private static int DefaultOutput(string[] args, CoreAudioService core, DefaultDeviceAdapter defaults)
    {
        Console.WriteLine($"DefaultDeviceAdapter: {defaults.StatusText}");
        PrintDefaults(core);

        var setName = GetArg(args, "--set-name");
        var setId = GetArg(args, "--set");
        if (setName is null && setId is null) return 0;

        if (setId is null)
        {
            var matches = core.EnumerateEndpoints(AudioDeviceKind.Playback)
                .Where(d => d.State == AudioEndpointState.Active)
                .Where(d => d.Name.Contains(setName!, StringComparison.OrdinalIgnoreCase) || d.Id.Contains(setName!, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (matches.Count != 1)
            {
                Console.Error.WriteLine($"--set-name '{setName}' 匹配到 {matches.Count} 个在线播放端点，请写得更精确：");
                foreach (var m in matches) Console.Error.WriteLine($"  {m.Name}  id={m.Id}");
                return 3;
            }

            setId = matches[0].Id;
            Console.WriteLine($"匹配端点: {matches[0].Name}  id={setId}");
        }

        var set = defaults.SetDefaultPlayback(setId);
        Console.WriteLine($"set-output => success={set.Success} hr=0x{set.HResult:X8} console={set.ConsoleOk} multimedia={set.MultimediaOk} comm={set.CommunicationsOk} msg={set.Message}");
        PrintDefaults(core);
        return set.Success ? 0 : 1;
    }

    private static int AppOutput(string[] args, PolicyAdapter policy)
    {
        if (HasFlag(args, "--clear-all"))
        {
            var hr = policy.ClearAllAppEndpoints();
            Console.WriteLine($"clear-all => hr=0x{hr:X8}");
            return hr >= 0 ? 0 : 1;
        }

        var pid = GetUIntArg(args, "--pid") ?? throw new ArgumentException("缺少 --pid（或使用 --clear-all）");
        var endpoint = GetArg(args, "--endpoint");
        var endpointName = GetArg(args, "--endpoint-name");
        var clear = HasFlag(args, "--clear");
        var role = ParseRole(GetArg(args, "--role") ?? "both");

        Console.WriteLine($"PolicyAdapter: {policy.StatusText} (init=0x{policy.InitHResult:X8})");
        if (endpoint is null && endpointName is null && !clear)
        {
            PrintPolicy(pid, policy, "before");
            return 0;
        }

        if (clear)
        {
            var result = policy.SetAppEndpoint(pid, null);
            Console.WriteLine($"clear => success={result.Success} {result.Message}");
            PrintPolicy(pid, policy, "after");
            return result.Success ? 0 : 1;
        }

        if (endpoint is null)
        {
            using var core = new CoreAudioService();
            var matches = core.EnumerateEndpoints(AudioDeviceKind.Playback)
                .Where(d => d.Name.Contains(endpointName!, StringComparison.OrdinalIgnoreCase) || d.Id.Contains(endpointName!, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (matches.Count != 1)
            {
                Console.Error.WriteLine($"--endpoint-name '{endpointName}' 匹配到 {matches.Count} 个播放端点，请写得更精确：");
                foreach (var m in matches) Console.Error.WriteLine($"  {m.Name}  id={m.Id}");
                return 3;
            }

            endpoint = matches[0].Id;
            Console.WriteLine($"匹配端点: {matches[0].Name}  id={endpoint}");
        }

        if (role is AudioRole.Console or AudioRole.Multimedia)
        {
            // Set a single role directly via a temporary adapter path is not exposed; both roles are set by default.
            Console.WriteLine("注意：PolicyAdapter 总是同时写入 eConsole 与 eMultimedia。");
        }

        PrintPolicy(pid, policy, "before");
        var setResult = policy.SetAppEndpoint(pid, endpoint);
        Console.WriteLine($"set => success={setResult.Success} hr=0x{setResult.HResult:X8} verified={setResult.Verified} msg={setResult.Message}");
        PrintPolicy(pid, policy, "after");
        return setResult.Success ? 0 : 1;
    }

    private static void PrintPolicy(uint pid, PolicyAdapter policy, string label)
    {
        var console = policy.GetAppEndpoint(pid, AudioRole.Console);
        var multi = policy.GetAppEndpoint(pid, AudioRole.Multimedia);
        Console.WriteLine($"  {label}: pid={pid} console={Describe(console)} multimedia={Describe(multi)}");
    }

    private static string Describe(string? id)
        => id is null ? "(get failed)" : id.Length == 0 ? "(跟随系统默认)" : id;

    private static int DefaultMic(string[] args, CoreAudioService core, DefaultDeviceAdapter defaults)
    {
        Console.WriteLine($"DefaultDeviceAdapter: {defaults.StatusText}");
        PrintDefaults(core);

        var setName = GetArg(args, "--set-name");
        var setId = GetArg(args, "--set");
        if (setName is null && setId is null) return 0;

        if (setId is null)
        {
            var matches = core.EnumerateEndpoints(AudioDeviceKind.Microphone)
                .Where(d => d.State == AudioEndpointState.Active)
                .Where(d => d.Name.Contains(setName!, StringComparison.OrdinalIgnoreCase) || d.Id.Contains(setName!, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (matches.Count != 1)
            {
                Console.Error.WriteLine($"--set-name '{setName}' 匹配到 {matches.Count} 个在线采集端点，请写得更精确：");
                foreach (var m in matches) Console.Error.WriteLine($"  {m.Name}  id={m.Id}");
                return 3;
            }

            setId = matches[0].Id;
            Console.WriteLine($"匹配麦克风: {matches[0].Name}  id={setId}");
        }

        Console.WriteLine("正在设置……");
        var result = defaults.SetDefaultMicrophone(setId);
        Console.WriteLine($"set default mic => success={result.Success} consoleOk={result.ConsoleOk} commOk={result.CommunicationsOk} hr=0x{result.HResult:X8} msg={result.Message}");
        PrintDefaults(core);
        return result.Success ? 0 : 1;
    }

    private static int Snapshot(string[] args)
    {
        var seconds = 3.0;
        var raw = GetArg(args, "--seconds");
        if (raw is not null) double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out seconds);

        var dir = Path.Combine(Path.GetTempPath(), "audioroute-probe-" + Guid.NewGuid().ToString("N")[..8]);
        var paths = new AppPaths(dir);
        var log = new AppLog(paths);
        var events = new EventRing();
        using var controller = new AudioRouteController(paths, log, events);
        Thread.Sleep(TimeSpan.FromSeconds(Math.Max(0.5, seconds)));
        var snap = controller.Snapshot;
        Console.WriteLine($"Policy={snap.PolicyAvailable} ({snap.PolicyStatusText}) DefaultMicSwitch={snap.DefaultDeviceAvailable} ({snap.DefaultDeviceStatusText})");
        Console.WriteLine($"Default mic: {snap.DefaultMicName} [{snap.DefaultMicId}]");
        Console.WriteLine($"Default comm mic: {snap.DefaultCommMicName} [{snap.DefaultCommMicId}]");
        Console.WriteLine("Playback:");
        foreach (var d in snap.PlaybackDevices)
            Console.WriteLine($"  {(d.IsOnline ? "ON " : "off")} {(d.IsDefault ? "DEF" : "   ")} {(d.IsHidden ? "HID" : "   ")} {d.Name}  id={d.Id}");
        Console.WriteLine("Capture:");
        foreach (var d in snap.CaptureDevices)
            Console.WriteLine($"  {(d.IsOnline ? "ON " : "off")} {(d.IsDefault ? "DEF" : "   ")} {(d.IsDefaultCommunication ? "COM" : "   ")} {d.Name}  id={d.Id}");
        Console.WriteLine("Apps:");
        foreach (var a in snap.Apps)
        {
            var peak = controller.GetPeak(a.Key);
            Console.WriteLine($"  {a.DisplayName} | key={a.Key} | running={a.IsRunning} active={a.IsActive} sessions={a.SessionCount} vol={a.Volume:0.00} muted={a.Muted} peak={peak:0.0000} | route={a.RouteState} primary={a.PrimaryEndpointName} ({a.PrimaryEndpointId}) | {a.RouteStatusText}");
        }

        Console.WriteLine("Events:");
        foreach (var e in events.Snapshot()) Console.WriteLine($"  {e.Line}");
        Console.WriteLine($"Diagnostics zip: {controller.CreateDiagnosticsZip()}");
        controller.Dispose();
        try { Directory.Delete(dir, recursive: true); } catch { }
        return 0;
    }

    private static int SessionVolume(CoreAudioService core, string[] args)
    {
        var processName = GetArg(args, "--process") ?? throw new ArgumentException("缺少 --process");
        var muteArg = GetArg(args, "--mute");
        var volumeArg = GetArg(args, "--volume");
        bool? mute = muteArg is null ? null : bool.TryParse(muteArg, out var m) && m;
        double? volume = null;
        if (volumeArg is not null && double.TryParse(volumeArg, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) volume = Math.Clamp(v, 0, 1);

        var map = ProcessResolver.BuildMap();
        var handles = core.ReadSessions(map);
        try
        {
            var matches = handles.Where(h => h.Process.ProcessName.Contains(processName, StringComparison.OrdinalIgnoreCase)
                                             || h.Process.DisplayName.Contains(processName, StringComparison.OrdinalIgnoreCase)).ToList();
            if (matches.Count == 0)
            {
                Console.Error.WriteLine($"未找到匹配 '{processName}' 的音频会话。");
                return 3;
            }

            foreach (var h in matches)
            {
                Console.WriteLine($"before: {h.Process.DisplayName} pid={h.Process.Pid} volume={h.VolumeScalar:0.00} muted={h.Muted}");
                if (mute is not null) h.Volume.Mute = mute.Value;
                if (volume is not null) h.Volume.Volume = (float)volume.Value;
                Console.WriteLine($"after : {h.Process.DisplayName} pid={h.Process.Pid} volume={h.Volume.Volume:0.00} muted={h.Volume.Mute}");
            }

            return 0;
        }
        finally
        {
            foreach (var h in handles) h.Dispose();
        }
    }

    private static int CaptureLoopback(string[] args)
    {
        var name = GetArg(args, "--endpoint-name") ?? throw new ArgumentException("缺少 --endpoint-name");
        var seconds = 2.0;
        var raw = GetArg(args, "--seconds");
        if (raw is not null) double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out seconds);
        seconds = Math.Clamp(seconds, 0.5, 30);

        using var enumerator = new MMDeviceEnumerator();
        MMDevice? device = null;
        var active = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
        for (var i = 0; i < active.Count; i++)
        {
            var candidate = active[i];
            string candidateName;
            try { candidateName = candidate.FriendlyName; } catch { candidateName = string.Empty; }
            if (candidateName.Contains(name, StringComparison.OrdinalIgnoreCase) || candidate.ID.Contains(name, StringComparison.OrdinalIgnoreCase))
            {
                device = candidate;
                break;
            }

            candidate.Dispose();
        }

        if (device is null)
        {
            Console.Error.WriteLine($"未找到匹配 '{name}' 的活动播放端点。");
            return 3;
        }

        try
        {
            Console.WriteLine($"Capturing loopback from: {device.FriendlyName} (id={device.ID}) for {seconds:0.0}s");
            // The legacy helper is fine for this diagnostic probe; the app's P1 pipeline will use WasapiRecorderBuilder.
#pragma warning disable CS0618
            using var capture = new WasapiLoopbackCapture(device);
#pragma warning restore CS0618
            var gate = new object();
            double sumSquares = 0;
            long sampleCount = 0;
            long bytesSeen = 0;
            var format = capture.WaveFormat;
            capture.DataAvailable += (_, e) =>
            {
                lock (gate)
                {
                    bytesSeen += e.BytesRecorded;
                    var span = e.Buffer.AsSpan(0, e.BytesRecorded);
                    if (format.Encoding == WaveFormatEncoding.IeeeFloat && format.BitsPerSample == 32)
                    {
                        var samples = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(span);
                        foreach (var s in samples) { sumSquares += s * s; sampleCount++; }
                    }
                    else if (format.BitsPerSample == 16)
                    {
                        var samples = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(span);
                        foreach (var s in samples) { var v = s / 32768.0; sumSquares += v * v; sampleCount++; }
                    }
                }
            };

            capture.StartRecording();
            Thread.Sleep((int)(seconds * 1000));
            capture.StopRecording();
            Thread.Sleep(150);

            lock (gate)
            {
                var rms = sampleCount > 0 ? Math.Sqrt(sumSquares / sampleCount) : 0.0;
                var db = rms > 0 ? 20 * Math.Log10(rms) : -120;
                Console.WriteLine($"Format: {format.Encoding} {format.SampleRate} Hz, {format.Channels} ch, {format.BitsPerSample}-bit");
                Console.WriteLine($"Bytes={bytesSeen} samples={sampleCount} RMS={rms:0.000000} ({db:0.0} dBFS)");
                return rms > 0.001 ? 0 : 4;
            }
        }
        finally
        {
            device.Dispose();
        }
    }

    private static AudioRole ParseRole(string value) => value.ToLowerInvariant() switch
    {
        "console" => AudioRole.Console,
        "multimedia" => AudioRole.Multimedia,
        "communications" or "comm" => AudioRole.Communications,
        _ => AudioRole.Console
    };

    private static string? GetArg(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
        }

        return null;
    }

    private static uint? GetUIntArg(string[] args, string name)
    {
        var raw = GetArg(args, name);
        if (raw is null) return null;
        return uint.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : throw new ArgumentException($"{name} 需要整数：{raw}");
    }

    private static bool HasFlag(string[] args, string name)
        => args.Any(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
}
