namespace AudioRoute.App.Updates;

public enum UpdateSource
{
    GitHub,
    Gitee
}

public static class UpdateSources
{
    // 1 MB/s = 1,048,576 B/s; 500 KB/s = 512,000 B/s (binary KiB-based units).
    public const double GitHubMinSpeedBps = 1024.0 * 1024.0;
    public const double GiteeMinSpeedBps = 500.0 * 1024.0;

    public static string DisplayName(UpdateSource source)
        => source == UpdateSource.GitHub ? "GitHub" : "Gitee 镜像";

    public static double MinSpeedBps(UpdateSource source)
        => source == UpdateSource.GitHub ? GitHubMinSpeedBps : GiteeMinSpeedBps;

    public static string ThresholdLabel(UpdateSource source)
        => source == UpdateSource.GitHub ? "1 MB/s" : "500 KB/s";
}

public sealed class SourceProbeResult
{
    public UpdateSource Source { get; init; }
    public string DisplayName => UpdateSources.DisplayName(Source);
    public bool Success { get; init; }
    public double SpeedBps { get; init; }
    public string Message { get; init; } = string.Empty;
}

public sealed class ReleaseAsset
{
    public string Name { get; init; } = string.Empty;
    public string DownloadUrl { get; init; } = string.Empty;
    public long? Size { get; init; }
}

public sealed class ReleaseInfo
{
    public string TagName { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Body { get; init; } = string.Empty;
    public string HtmlUrl { get; init; } = string.Empty;
    public bool Prerelease { get; init; }
    public DateTimeOffset? CreatedAt { get; init; }
    public IReadOnlyList<ReleaseAsset> Assets { get; init; } = Array.Empty<ReleaseAsset>();
}

public sealed class UpdateDownloadProgress
{
    public long ReceivedBytes { get; init; }
    public long? TotalBytes { get; init; }

    public double? Percentage => TotalBytes is > 0
        ? Math.Clamp(ReceivedBytes * 100.0 / TotalBytes.Value, 0, 100)
        : null;
}

public enum UpdateCheckOutcome
{
    UpToDate,
    UpdateAvailable,
    NewerThanLatest,
    NoRelease
}

public sealed record UpdateNotification(string Title, string Body);

public sealed class UpdateCheckResult
{
    public UpdateCheckOutcome Outcome { get; init; }
    public Version CurrentVersion { get; init; } = new(0, 0, 0, 0);
    public Version? LatestVersion { get; init; }
    public ReleaseInfo? Release { get; init; }
    public ReleaseAsset? Asset { get; init; }
    public bool IsInstalledEdition { get; init; }
    public string ReleasePageUrl { get; init; } = string.Empty;
    public UpdateSource Source { get; init; }
    public string SourceDisplayName => UpdateSources.DisplayName(Source);
    public double SpeedBps { get; init; }
    public IReadOnlyList<SourceProbeResult> ProbeResults { get; init; } = Array.Empty<SourceProbeResult>();
}

public static class UpdateVersion
{
    public static Version Normalize(Version version)
        => new(
            Math.Max(0, version.Major),
            Math.Max(0, version.Minor),
            Math.Max(0, version.Build),
            Math.Max(0, version.Revision));

    public static bool TryParseTag(string? tag, out Version version)
    {
        version = new Version(0, 0, 0, 0);
        if (string.IsNullOrWhiteSpace(tag)) return false;

        var text = tag.Trim();
        if (text.StartsWith("v", StringComparison.OrdinalIgnoreCase)) text = text[1..];
        var suffix = text.IndexOfAny(new[] { '-', '+', ' ' });
        if (suffix >= 0) text = text[..suffix];
        if (!Version.TryParse(text, out var parsed)) return false;
        if (parsed.Major < 0 || parsed.Minor < 0) return false;
        version = Normalize(parsed);
        return true;
    }

    public static string FormatDisplay(Version? version, bool withPrefix = true)
    {
        if (version is null) return withPrefix ? "v—" : "—";
        var v = Normalize(version);
        var text = $"{v.Major}.{v.Minor}.{v.Build}";
        if (v.Revision > 0) text += $".{v.Revision}";
        return withPrefix ? "v" + text : text;
    }
}

public static class UpdateAssetSelector
{
    public static ReleaseAsset? Select(IEnumerable<ReleaseAsset>? assets, bool installedEdition)
    {
        if (assets is null) return null;
        var candidates = assets
            .Where(a => !string.IsNullOrWhiteSpace(a.Name) && !string.IsNullOrWhiteSpace(a.DownloadUrl))
            .Where(a => a.Name.StartsWith("AudioRoute-", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (installedEdition)
        {
            return candidates.FirstOrDefault(a => a.Name.EndsWith("-x64.msi", StringComparison.OrdinalIgnoreCase))
                   ?? candidates.FirstOrDefault(a => a.Name.EndsWith(".msi", StringComparison.OrdinalIgnoreCase));
        }

        return candidates.FirstOrDefault(a => a.Name.EndsWith("-portable.zip", StringComparison.OrdinalIgnoreCase))
               ?? candidates.FirstOrDefault(a => a.Name.EndsWith("-win-x64-portable.zip", StringComparison.OrdinalIgnoreCase));
    }
}
