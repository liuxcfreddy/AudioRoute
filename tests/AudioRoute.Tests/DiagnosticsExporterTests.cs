using System.IO;
using System.IO.Compression;
using System.Text;
using AudioRoute.App.Diagnostics;
using AudioRoute.App.Models;
using AudioRoute.App.Storage;
using Xunit;

namespace AudioRoute.Tests;

public sealed class DiagnosticsExporterTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "audioroute-tests", "diag-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    [Fact]
    public void Export_CreatesZipWithRedactedDiagnosticsAndNoAudio()
    {
        var paths = new AppPaths(Path.Combine(_root, "data"));
        var log = new AppLog(paths);
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var userName = Path.GetFileName(profile);
        var secretPath = Path.Combine(profile, "secret-folder", "demo.exe");

        log.Info("routing.playback", $"app path = {secretPath}");
        var snapshot = new AppSnapshot
        {
            PolicyAvailable = true,
            PolicyStatusText = "可用",
            DefaultDeviceAvailable = true,
            DefaultDeviceStatusText = "可用",
            DefaultMicName = "机身麦克风 (3- High Definition Audio Device)",
            DefaultMicId = "{mic}",
            DefaultCommMicName = "机身麦克风 (3- High Definition Audio Device)",
            DefaultCommMicId = "{mic}",
            Apps = new[]
            {
                new AudioAppItem
                {
                    Identity = new AppIdentity { Kind = "exe", Key = secretPath, DisplayName = "Demo App" },
                    DisplayName = "Demo App",
                    HasRoute = true,
                    PrimaryEndpointId = "{ep}",
                    PrimaryEndpointName = "扬声器 (JBL PS3300)",
                    RouteState = AudioRouteState.Routed,
                    RouteStatusText = $"已定向到 扬声器 (JBL PS3300)，日志位于 {secretPath}",
                    IsRunning = true,
                    IsActive = true,
                    SessionCount = 1,
                    Volume = 0.5,
                    Muted = false
                }
            },
            PlaybackDevices = new[]
            {
                new AudioDeviceItem { Id = "{ep}", Name = "扬声器 (JBL PS3300)", Kind = AudioDeviceKind.Playback, State = AudioEndpointState.Active, IsDefault = true }
            },
            CaptureDevices = Array.Empty<MicrophoneDeviceItem>(),
            ConfigWarning = "备份恢复测试"
        };
        var events = new[]
        {
            new RouteEventItem { Category = "routing.playback", Level = "INFO", Message = $"路由日志：{secretPath}" }
        };
        var exportDir = Path.Combine(_root, "exports");

        var zipPath = DiagnosticsExporter.Export(paths, log, snapshot, events, "debug", exportDir);

        Assert.True(File.Exists(zipPath));
        using var zip = ZipFile.OpenRead(zipPath);
        var names = zip.Entries.Select(e => e.FullName).ToList();
        Assert.Contains("manifest.json", names);
        Assert.Contains("diagnostics.json", names);
        Assert.Contains(names, n => n.StartsWith("logs/audio-") && n.EndsWith(".log"));
        Assert.DoesNotContain(names, n => n.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".pcm", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".raw", StringComparison.OrdinalIgnoreCase));

        var combined = new StringBuilder();
        foreach (var entry in zip.Entries)
        {
            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
            combined.Append(reader.ReadToEnd());
        }

        var text = combined.ToString();
        Assert.DoesNotContain(profile, text, StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(userName) && userName.Length >= 3)
        {
            Assert.DoesNotContain(userName, text, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Contains("%USERPROFILE%", text);
        Assert.Contains("Demo App", text);
        Assert.Contains("configWarning", text);
    }
}
