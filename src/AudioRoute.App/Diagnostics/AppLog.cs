using System.Text;
using AudioRoute.App.Storage;

namespace AudioRoute.App.Diagnostics;

public enum LogLevel
{
    Debug = 0,
    Info = 1,
    Warn = 2,
    Error = 3
}

public sealed class AppLog
{
    private readonly AppPaths _paths;
    private readonly object _gate = new();
    private LogLevel _minLevel = LogLevel.Info;
    private string _component = "app";

    public AppLog(AppPaths paths)
    {
        _paths = paths;
        Directory.CreateDirectory(paths.LogsDir);
        CleanupOldLogs();
    }

    public void SetLevel(string level)
    {
        _minLevel = level.ToLowerInvariant() switch
        {
            "debug" => LogLevel.Debug,
            "warn" => LogLevel.Warn,
            "error" => LogLevel.Error,
            _ => LogLevel.Info
        };
    }

    public void SetComponent(string component) => _component = string.IsNullOrWhiteSpace(component) ? "app" : component;

    public void Debug(string message) => Write(LogLevel.Debug, _component, message);
    public void Info(string message) => Write(LogLevel.Info, _component, message);
    public void Warn(string message) => Write(LogLevel.Warn, _component, message);
    public void Error(string message) => Write(LogLevel.Error, _component, message);

    public void Debug(string component, string message) => Write(LogLevel.Debug, component, message);
    public void Info(string component, string message) => Write(LogLevel.Info, component, message);
    public void Warn(string component, string message) => Write(LogLevel.Warn, component, message);
    public void Error(string component, string message) => Write(LogLevel.Error, component, message);

    public void Write(LogLevel level, string component, string message)
    {
        if (level < _minLevel) return;
        try
        {
            var isAudio = component.StartsWith("audio", StringComparison.OrdinalIgnoreCase)
                          || component.StartsWith("routing", StringComparison.OrdinalIgnoreCase);
            var prefix = isAudio ? "audio" : "app";
            var file = Path.Combine(_paths.LogsDir, $"{prefix}-{DateTime.Now:yyyy-MM-dd}.log");
            var line = $"{DateTime.UtcNow:yyyy-MM-ddTHH:mm:ss.fffZ} {level.ToString().ToUpperInvariant()} [{component}] {Sanitize(message)}{Environment.NewLine}";
            lock (_gate)
            {
                Directory.CreateDirectory(_paths.LogsDir);
                File.AppendAllText(file, line, new UTF8Encoding(false));
            }
        }
        catch
        {
            // Logging must never break the app.
        }
    }

    public string Sanitize(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(profile))
        {
            text = text.Replace(profile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
            text = text.Replace(profile.Replace("\\", "/"), "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        }

        // Keep each log entry on one line.
        return text.Replace("\r", " ").Replace("\n", " ");
    }

    private void CleanupOldLogs()
    {
        try
        {
            var cutoff = DateTime.Now.AddDays(-7);
            foreach (var f in Directory.EnumerateFiles(_paths.LogsDir, "*.log"))
            {
                if (File.GetLastWriteTime(f) < cutoff) File.Delete(f);
            }
        }
        catch
        {
            // best effort
        }
    }
}
