using System.IO.Compression;
using System.Text;
using AudioRoute.App.Models;
using AudioRoute.App.Storage;

namespace AudioRoute.App.Diagnostics;

public static class DiagnosticsExporter
{
    public static string Export(AppPaths paths, AppLog log, AppSnapshot snapshot, IReadOnlyList<RouteEventItem> events, string logLevel, string? exportDirectory = null)
    {
        paths.EnsureCreated();
        var targetDir = string.IsNullOrWhiteSpace(exportDirectory) ? paths.DocumentsExportDirectory : exportDirectory;
        Directory.CreateDirectory(targetDir);
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var zipPath = Path.Combine(targetDir, $"audioroute-diagnostics-{stamp}.zip");
        var suffix = 2;
        while (File.Exists(zipPath))
        {
            zipPath = Path.Combine(targetDir, $"audioroute-diagnostics-{stamp}-{suffix++}.zip");
        }

        var version = typeof(DiagnosticsExporter).Assembly.GetName().Version?.ToString() ?? "0.3.0";
        var safe = new Func<string?, string?>(s => s is null ? null : log.Sanitize(s));

        var manifest = new
        {
            schemaVersion = 1,
            generatedAt = DateTimeOffset.Now.ToString("O"),
            appVersion = version,
            windows = Environment.OSVersion.VersionString,
            osDescription = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
            processArchitecture = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString(),
            logLevel,
            files = new[] { "manifest.json", "diagnostics.json", "logs/<recent logs>" }
        };

        var diagnostics = new
        {
            generatedAt = DateTimeOffset.Now.ToString("O"),
            capabilities = new
            {
                perAppPlaybackPolicy = new { available = snapshot.PolicyAvailable, status = snapshot.PolicyStatusText },
                defaultMicrophoneSwitch = new { available = snapshot.DefaultDeviceAvailable, status = snapshot.DefaultDeviceStatusText }
            },
            defaultDevices = new
            {
                playback = new { id = snapshot.DefaultPlaybackId, name = safe(snapshot.DefaultPlaybackName) },
                multimediaPlayback = new { id = snapshot.DefaultPlaybackMultimediaId },
                communicationsPlayback = new { id = snapshot.DefaultPlaybackCommId, name = safe(snapshot.DefaultPlaybackCommName) },
                microphone = new { id = snapshot.DefaultMicId, name = safe(snapshot.DefaultMicName) },
                communicationsMicrophone = new { id = snapshot.DefaultCommMicId, name = safe(snapshot.DefaultCommMicName) }
            },
            endpointVolume = new
            {
                output = new { available = snapshot.OutputVolumeAvailable, volume = snapshot.OutputVolume, muted = snapshot.OutputMuted },
                input = new { available = snapshot.InputVolumeAvailable, volume = snapshot.InputVolume, muted = snapshot.InputMuted }
            },
            playbackDevices = snapshot.PlaybackDevices.Select(d => new
            {
                id = d.Id,
                name = safe(d.Name),
                state = d.State.ToString(),
                isDefault = d.IsDefault,
                hidden = d.IsHidden,
                bluetooth = d.IsBluetooth
            }),
            microphones = snapshot.CaptureDevices.Select(d => new
            {
                id = d.Id,
                name = safe(d.Name),
                state = d.State.ToString(),
                isDefaultInput = d.IsDefault,
                isDefaultCommunication = d.IsDefaultCommunication,
                hidden = d.IsHidden,
                bluetooth = d.IsBluetooth
            }),
            apps = snapshot.Apps.Select(a => new
            {
                key = safe(a.Key),
                displayName = safe(a.DisplayName),
                running = a.IsRunning,
                active = a.IsActive,
                sessions = a.SessionCount,
                hasRoute = a.HasRoute,
                primaryEndpointId = a.PrimaryEndpointId,
                primaryEndpointName = safe(a.PrimaryEndpointName),
                routeState = a.RouteState.ToString(),
                routeStatus = safe(a.RouteStatusText)
            }),
            events = events.Select(e => new
            {
                time = e.Timestamp.ToString("O"),
                level = e.Level,
                category = e.Category,
                message = safe(e.Message)
            }),
            configWarning = safe(snapshot.ConfigWarning)
        };

        var options = new System.Text.Json.JsonSerializerOptions(AtomicJsonFile.Options) { WriteIndented = true };
        using var fs = new FileStream(zipPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);
        WriteEntry(zip, "manifest.json", System.Text.Json.JsonSerializer.Serialize(manifest, options));
        WriteEntry(zip, "diagnostics.json", System.Text.Json.JsonSerializer.Serialize(diagnostics, options));

        if (Directory.Exists(paths.LogsDir))
        {
            var cutoff = DateTime.Now.AddDays(-2);
            foreach (var file in Directory.EnumerateFiles(paths.LogsDir, "*.log").Where(f => File.GetLastWriteTime(f) >= cutoff))
            {
                zip.CreateEntryFromFile(file, "logs/" + Path.GetFileName(file), CompressionLevel.Optimal);
            }
        }

        log.Info("diagnostics", $"已导出诊断包：{zipPath}");
        return zipPath;
    }

    private static void WriteEntry(ZipArchive zip, string name, string content)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var stream = entry.Open();
        var bytes = new UTF8Encoding(false).GetBytes(content);
        stream.Write(bytes, 0, bytes.Length);
    }
}
