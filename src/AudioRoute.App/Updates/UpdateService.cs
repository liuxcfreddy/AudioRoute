using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using AudioRoute.App.Core;
using AudioRoute.App.Diagnostics;
using AudioRoute.App.Storage;
using Microsoft.Win32;

namespace AudioRoute.App.Updates;

public sealed class GiteeReleaseClient
{
    public const string ReleasesPageUrl = "https://gitee.com/liuxcfreddy/audio-route/releases";
    public const string LatestReleaseApiUrl = "https://gitee.com/api/v5/repos/liuxcfreddy/audio-route/releases/latest";
    private static string UserAgent => "AudioRoute/" + AppVersion.Display;

    private static readonly HttpClient SharedHttp = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = true,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
            ConnectTimeout = TimeSpan.FromSeconds(15)
        };
        return new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
    }

    public async Task<ReleaseInfo?> GetLatestAsync(CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApiUrl);
        request.Headers.UserAgent.ParseAdd(UserAgent);
        request.Headers.Accept.ParseAdd("application/json");
        using var response = await SharedHttp.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        if (response.StatusCode is HttpStatusCode.Forbidden || (int)response.StatusCode == 429)
        {
            throw new UpdateException("Gitee API 请求过于频繁（未登录时每小时限制 60 次），请稍后再试。");
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new UpdateException($"Gitee API 返回错误（HTTP {(int)response.StatusCode}）。");
        }

        var json = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
        return ParseRelease(json);
    }

    public static ReleaseInfo? ParseRelease(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var dto = JsonSerializer.Deserialize<ReleaseDto>(json, JsonOptions);
            if (dto is null || string.IsNullOrWhiteSpace(dto.TagName)) return null;

            var assets = (dto.Assets ?? new List<AssetDto>())
                .Where(a => !string.IsNullOrWhiteSpace(a.Name) && !string.IsNullOrWhiteSpace(a.BrowserDownloadUrl))
                .Select(a => new ReleaseAsset
                {
                    Name = a.Name!.Trim(),
                    DownloadUrl = a.BrowserDownloadUrl!.Trim(),
                    Size = a.Size
                })
                .ToList();
            var tag = dto.TagName.Trim();
            var htmlUrl = string.IsNullOrWhiteSpace(dto.HtmlUrl)
                ? $"{ReleasesPageUrl}/tag/{Uri.EscapeDataString(tag)}"
                : dto.HtmlUrl.Trim();
            return new ReleaseInfo
            {
                TagName = tag,
                Name = string.IsNullOrWhiteSpace(dto.Name) ? tag : dto.Name.Trim(),
                Body = dto.Body ?? string.Empty,
                HtmlUrl = htmlUrl,
                Prerelease = dto.Prerelease,
                CreatedAt = dto.CreatedAt,
                Assets = assets
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public async Task DownloadAsync(ReleaseAsset asset, string destinationPath, IProgress<UpdateDownloadProgress>? progress, CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(asset.DownloadUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new UpdateException("更新包下载地址无效。");
        }

        var directory = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        var tempPath = destinationPath + ".download";

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(30));
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.UserAgent.ParseAdd(UserAgent);
        using var response = await SharedHttp.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var total = response.Content.Headers.ContentLength ?? asset.Size;
        long received = 0;
        var lastReport = 0L;
        var stopwatch = Stopwatch.StartNew();
        try
        {
            await using (var input = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false))
            await using (var output = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                while (true)
                {
                    var read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), timeout.Token).ConfigureAwait(false);
                    if (read <= 0) break;
                    await output.WriteAsync(buffer.AsMemory(0, read), timeout.Token).ConfigureAwait(false);
                    received += read;
                    if (progress is not null && (received - lastReport >= 256 * 1024 || stopwatch.ElapsedMilliseconds >= 100))
                    {
                        lastReport = received;
                        stopwatch.Restart();
                        progress.Report(new UpdateDownloadProgress { ReceivedBytes = received, TotalBytes = total });
                    }
                }

                await output.FlushAsync(timeout.Token).ConfigureAwait(false);
            }

            File.Move(tempPath, destinationPath, overwrite: true);
            progress?.Report(new UpdateDownloadProgress { ReceivedBytes = received, TotalBytes = total ?? received });
        }
        catch
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
            throw;
        }
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private sealed class ReleaseDto
    {
        [JsonPropertyName("tag_name")] public string? TagName { get; set; }
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("body")] public string? Body { get; set; }
        [JsonPropertyName("html_url")] public string? HtmlUrl { get; set; }
        [JsonPropertyName("prerelease")] public bool Prerelease { get; set; }
        [JsonPropertyName("created_at")] public DateTimeOffset? CreatedAt { get; set; }
        [JsonPropertyName("assets")] public List<AssetDto>? Assets { get; set; }
    }

    private sealed class AssetDto
    {
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("browser_download_url")] public string? BrowserDownloadUrl { get; set; }
        [JsonPropertyName("size")] public long? Size { get; set; }
    }
}

public sealed class UpdateException : Exception
{
    public UpdateException(string message) : base(message) { }
}

public sealed class UpdateService
{
    private readonly AppPaths _paths;
    private readonly AppLog _log;
    private readonly GiteeReleaseClient _client;

    public UpdateService(AppPaths paths, AppLog log, GiteeReleaseClient? client = null, bool? installedEdition = null)
    {
        _paths = paths;
        _log = log;
        _client = client ?? new GiteeReleaseClient();
        IsInstalledEdition = installedEdition ?? DetectInstalledEdition();
    }

    public bool IsInstalledEdition { get; }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default)
    {
        _log.Info("update", "开始检查更新。");
        var release = await _client.GetLatestAsync(cancellationToken).ConfigureAwait(false);
        var result = Evaluate(AppVersion.Current, release, IsInstalledEdition);
        var summary = result.Outcome switch
        {
            UpdateCheckOutcome.NoRelease => "Gitee Releases 暂无已发布版本。",
            UpdateCheckOutcome.UpToDate => $"已是最新版本（{UpdateVersion.FormatDisplay(result.LatestVersion)}）。",
            UpdateCheckOutcome.NewerThanLatest => $"当前版本 {AppVersion.Display} 高于 Gitee 最新发布 {UpdateVersion.FormatDisplay(result.LatestVersion)}。",
            _ => $"发现新版本 {UpdateVersion.FormatDisplay(result.LatestVersion)}。"
        };
        _log.Info("update", summary);
        return result;
    }

    public async Task<string> DownloadUpdateAsync(UpdateCheckResult result, IProgress<UpdateDownloadProgress>? progress, CancellationToken cancellationToken = default)
    {
        var asset = result.Asset ?? throw new InvalidOperationException("没有可下载的更新包。");
        var fileName = SanitizeFileName(asset.Name);
        if (string.IsNullOrWhiteSpace(fileName)) throw new UpdateException("更新包文件名无效。");
        Directory.CreateDirectory(_paths.UpdatesDir);
        var destination = Path.Combine(_paths.UpdatesDir, fileName);
        _log.Info("update", $"开始下载更新包：{fileName}");
        await _client.DownloadAsync(asset, destination, progress, cancellationToken).ConfigureAwait(false);
        _log.Info("update", $"更新包下载完成：{destination}");
        return destination;
    }

    public static UpdateCheckResult Evaluate(Version currentVersion, ReleaseInfo? release, bool installedEdition)
    {
        var current = UpdateVersion.Normalize(currentVersion);
        if (release is null)
        {
            return new UpdateCheckResult
            {
                Outcome = UpdateCheckOutcome.NoRelease,
                CurrentVersion = current,
                IsInstalledEdition = installedEdition,
                ReleasePageUrl = GiteeReleaseClient.ReleasesPageUrl
            };
        }

        if (!UpdateVersion.TryParseTag(release.TagName, out var latest))
        {
            throw new UpdateException($"无法识别 Gitee Release 的版本号：{release.TagName}");
        }

        var pageUrl = string.IsNullOrWhiteSpace(release.HtmlUrl) ? GiteeReleaseClient.ReleasesPageUrl : release.HtmlUrl;
        var comparison = current.CompareTo(latest);
        if (comparison < 0)
        {
            return new UpdateCheckResult
            {
                Outcome = UpdateCheckOutcome.UpdateAvailable,
                CurrentVersion = current,
                LatestVersion = latest,
                Release = release,
                Asset = UpdateAssetSelector.Select(release.Assets, installedEdition),
                IsInstalledEdition = installedEdition,
                ReleasePageUrl = pageUrl
            };
        }

        return new UpdateCheckResult
        {
            Outcome = comparison > 0 ? UpdateCheckOutcome.NewerThanLatest : UpdateCheckOutcome.UpToDate,
            CurrentVersion = current,
            LatestVersion = latest,
            Release = release,
            IsInstalledEdition = installedEdition,
            ReleasePageUrl = pageUrl
        };
    }

    public static bool DetectInstalledEdition()
    {
        try
        {
            var baseDir = NormalizeDirectory(AppContext.BaseDirectory);
            if (string.IsNullOrEmpty(baseDir)) return false;

            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var uninstall = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            if (uninstall is null) return false;
            foreach (var name in uninstall.GetSubKeyNames())
            {
                try
                {
                    using var sub = uninstall.OpenSubKey(name);
                    if (sub?.GetValue("DisplayName") is not string displayName) continue;
                    if (!string.Equals(displayName.Trim(), "AudioRoute", StringComparison.OrdinalIgnoreCase)) continue;
                    if (sub.GetValue("InstallLocation") is not string location) continue;
                    if (string.Equals(NormalizeDirectory(location), baseDir, StringComparison.OrdinalIgnoreCase)) return true;
                }
                catch
                {
                    // Skip malformed ARP entries.
                }
            }
        }
        catch
        {
            // Registry unavailable; fall back to portable behavior.
        }

        return false;
    }

    public static void LaunchInstaller(string msiPath)
    {
        if (!File.Exists(msiPath)) throw new FileNotFoundException("更新安装包不存在。", msiPath);
        var startInfo = new ProcessStartInfo("msiexec.exe")
        {
            Arguments = $"/i \"{msiPath}\"",
            UseShellExecute = true,
            Verb = "runas"
        };
        Process.Start(startInfo);
    }

    public static void OpenFileLocation(string path)
    {
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
    }

    public static void OpenUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new UpdateException("链接地址无效。");
        }

        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
    }

    private static string SanitizeFileName(string name)
    {
        var file = Path.GetFileName(name.Trim());
        foreach (var c in Path.GetInvalidFileNameChars())
        {
            file = file.Replace(c, '_');
        }

        return file;
    }

    private static string NormalizeDirectory(string path)
    {
        try
        {
            return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        }
        catch
        {
            return string.Empty;
        }
    }
}
