using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using AudioRoute.App.Core;

namespace AudioRoute.App.Updates;

public interface IUpdateReleaseClient
{
    Task<ReleaseInfo?> GetLatestAsync(UpdateSource source, CancellationToken cancellationToken);

    Task<double> MeasureDownloadSpeedBpsAsync(UpdateSource source, string downloadUrl, CancellationToken cancellationToken);

    Task DownloadAsync(ReleaseAsset asset, string destinationPath, IProgress<UpdateDownloadProgress>? progress, CancellationToken cancellationToken);
}

public sealed class ReleaseApiClient : IUpdateReleaseClient
{
    public const string GitHubLatestApiUrl = "https://api.github.com/repos/liuxcfreddy/AudioRoute/releases/latest";
    public const string GiteeLatestApiUrl = "https://gitee.com/api/v5/repos/liuxcfreddy/AudioRoute/releases/latest";
    public const string GitHubReleasesPageUrl = "https://github.com/liuxcfreddy/AudioRoute/releases";
    public const string GiteeReleasesPageUrl = "https://gitee.com/liuxcfreddy/AudioRoute/releases";

    private const long ProbeMaxBytes = 4L * 1024 * 1024;
    private static readonly TimeSpan ProbeSampleDuration = TimeSpan.FromSeconds(6);

    private static string UserAgent => "AudioRoute/" + AppVersion.Display;

    private static readonly HttpClient SharedHttp = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = true,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
            ConnectTimeout = TimeSpan.FromSeconds(10)
        };
        return new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
    }

    public static string GetLatestApiUrl(UpdateSource source)
        => source == UpdateSource.GitHub ? GitHubLatestApiUrl : GiteeLatestApiUrl;

    public static string GetReleasesPageUrl(UpdateSource source)
        => source == UpdateSource.GitHub ? GitHubReleasesPageUrl : GiteeReleasesPageUrl;

    public async Task<ReleaseInfo?> GetLatestAsync(UpdateSource source, CancellationToken cancellationToken)
    {
        var display = UpdateSources.DisplayName(source);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        using var request = new HttpRequestMessage(HttpMethod.Get, GetLatestApiUrl(source));
        request.Headers.UserAgent.ParseAdd(UserAgent);
        if (source == UpdateSource.GitHub)
        {
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
        }
        else
        {
            request.Headers.Accept.ParseAdd("application/json");
        }

        using var response = await SharedHttp.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        if (response.StatusCode is HttpStatusCode.Forbidden || (int)response.StatusCode == 429)
        {
            throw new UpdateException($"{display} API 请求过于频繁或受限，请稍后再试。");
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new UpdateException($"{display} API 返回错误（HTTP {(int)response.StatusCode}）。");
        }

        var json = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
        return ParseRelease(json, source)
               ?? throw new UpdateException($"无法解析 {display} 返回的发行版信息。");
    }

    public async Task<double> MeasureDownloadSpeedBpsAsync(UpdateSource source, string downloadUrl, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(downloadUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new UpdateException("测速下载地址无效。");
        }

        using var headerCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        headerCts.CancelAfter(TimeSpan.FromSeconds(12));
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.UserAgent.ParseAdd(UserAgent);
        request.Headers.Range = new RangeHeaderValue(0, ProbeMaxBytes - 1);

        using var response = await SharedHttp.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, headerCts.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);

        // Header stage finished; measure body throughput on its own timer so slow handshakes don't skew Mbps.
        headerCts.CancelAfter(Timeout.InfiniteTimeSpan);
        using var bodyCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        bodyCts.CancelAfter(ProbeSampleDuration);

        long total = 0;
        var buffer = new byte[65536];
        var stopwatch = Stopwatch.StartNew();
        while (total < ProbeMaxBytes)
        {
            var toRead = (int)Math.Min(buffer.Length, ProbeMaxBytes - total);
            int read;
            try
            {
                read = await input.ReadAsync(buffer.AsMemory(0, toRead), bodyCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // Sampling window finished; use bytes received so far to compute throughput.
                break;
            }

            if (read <= 0) break;
            total += read;
        }

        stopwatch.Stop();
        if (total <= 0) throw new UpdateException("测速未获取到有效下载数据。");
        return total / Math.Max(stopwatch.Elapsed.TotalSeconds, 0.05);
    }

    public async Task DownloadAsync(ReleaseAsset asset, string destinationPath, IProgress<UpdateDownloadProgress>? progress, CancellationToken cancellationToken)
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

    public static ReleaseInfo? ParseRelease(string json, UpdateSource source = UpdateSource.Gitee)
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
                ? $"{GetReleasesPageUrl(source)}/tag/{Uri.EscapeDataString(tag)}"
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
