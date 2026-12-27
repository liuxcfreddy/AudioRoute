namespace AudioRoute.App.Storage;

public sealed class AppPaths
{
    public AppPaths(string? root = null)
    {
        var env = Environment.GetEnvironmentVariable("AUDIOROUTE_DATA_DIR");
        Root = Path.GetFullPath(string.IsNullOrWhiteSpace(root)
            ? (!string.IsNullOrWhiteSpace(env) ? env : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AudioRoute"))
            : root);

        ConfigDir = Path.Combine(Root, "config");
        BackupsDir = Path.Combine(Root, "backups");
        LogsDir = Path.Combine(Root, "logs");
        CacheIconsDir = Path.Combine(Root, "cache", "icons");
        ExportsDir = Path.Combine(Root, "exports");
        UpdatesDir = Path.Combine(Root, "updates");
        RoutesPath = Path.Combine(ConfigDir, "routes.json");
        UiPath = Path.Combine(ConfigDir, "ui.json");
    }

    public string Root { get; }
    public string ConfigDir { get; }
    public string BackupsDir { get; }
    public string LogsDir { get; }
    public string CacheIconsDir { get; }
    public string ExportsDir { get; }
    public string UpdatesDir { get; }
    public string RoutesPath { get; }
    public string UiPath { get; }

    public void EnsureCreated()
    {
        Directory.CreateDirectory(ConfigDir);
        Directory.CreateDirectory(BackupsDir);
        Directory.CreateDirectory(LogsDir);
        Directory.CreateDirectory(CacheIconsDir);
        Directory.CreateDirectory(ExportsDir);
        Directory.CreateDirectory(UpdatesDir);
    }

    public string DocumentsExportDirectory
    {
        get
        {
            var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (string.IsNullOrWhiteSpace(docs)) docs = Root;
            return Path.Combine(docs, "AudioRoute", "exports");
        }
    }
}
