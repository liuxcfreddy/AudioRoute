using System.IO;
using System.Net.Http;
using AudioRoute.App.Core;
using AudioRoute.App.Diagnostics;
using AudioRoute.App.Storage;
using AudioRoute.App.Updates;
using Xunit;

namespace AudioRoute.Tests;

public sealed class UpdateTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "audioroute-update-tests", Guid.NewGuid().ToString("N"));

    private const string SampleReleaseJson = """
    {
      "id": 1520397,
      "tag_name": "v0.5.0",
      "prerelease": false,
      "name": "AudioRoute v0.5.0",
      "body": "## 更新\n- 示例内容",
      "created_at": "2026-12-27T10:00:00+08:00",
      "assets": [
        { "name": "SHA256SUMS.txt", "browser_download_url": "https://gitee.com/liuxcfreddy/AudioRoute/releases/download/v0.5.0/SHA256SUMS.txt" },
        { "name": "AudioRoute-0.5.0-win-x64-portable.zip", "browser_download_url": "https://gitee.com/liuxcfreddy/AudioRoute/releases/download/v0.5.0/AudioRoute-0.5.0-win-x64-portable.zip", "size": 60600000 },
        { "name": "AudioRoute-0.5.0-x64.msi", "browser_download_url": "https://gitee.com/liuxcfreddy/AudioRoute/releases/download/v0.5.0/AudioRoute-0.5.0-x64.msi" },
        { "name": "v0.5.0.zip", "browser_download_url": "https://gitee.com/liuxcfreddy/AudioRoute/archive/refs/tags/v0.5.0.zip" }
      ]
    }
    """;

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private UpdateService NewService(IUpdateReleaseClient client, bool installedEdition = false)
    {
        var paths = new AppPaths(Path.Combine(_root, Guid.NewGuid().ToString("N")));
        var log = new AppLog(paths);
        return new UpdateService(paths, log, client, installedEdition);
    }

    private static ReleaseInfo MakeRelease(string version, string baseUrl, bool includeExpectedAsset = true)
    {
        var assets = new List<ReleaseAsset>
        {
            new() { Name = "SHA256SUMS.txt", DownloadUrl = $"{baseUrl}/SHA256SUMS.txt" }
        };
        if (includeExpectedAsset)
        {
            assets.Add(new ReleaseAsset { Name = $"AudioRoute-{version}-x64.msi", DownloadUrl = $"{baseUrl}/AudioRoute-{version}-x64.msi", Size = 50_000_000 });
            assets.Add(new ReleaseAsset { Name = $"AudioRoute-{version}-win-x64-portable.zip", DownloadUrl = $"{baseUrl}/AudioRoute-{version}-win-x64-portable.zip", Size = 60_000_000 });
        }

        return new ReleaseInfo
        {
            TagName = "v" + version,
            Name = "AudioRoute v" + version,
            Body = "release notes",
            HtmlUrl = $"{baseUrl}/tag/v{version}",
            Assets = assets
        };
    }

    [Theory]
    [InlineData("v0.5.0", "0.5.0.0")]
    [InlineData("V1.2", "1.2.0.0")]
    [InlineData("0.4.2", "0.4.2.0")]
    [InlineData("1.2.3.4", "1.2.3.4")]
    [InlineData("v0.5.0-beta.1", "0.5.0.0")]
    [InlineData("v0.5.0+build7", "0.5.0.0")]
    public void TryParseTag_ParsesVersionsAndSuffixes(string tag, string expected)
    {
        Assert.True(UpdateVersion.TryParseTag(tag, out var version));
        Assert.Equal(Version.Parse(expected), version);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("latest")]
    [InlineData("vnext")]
    [InlineData("v0.x.0")]
    public void TryParseTag_RejectsInvalidTags(string? tag)
    {
        Assert.False(UpdateVersion.TryParseTag(tag, out _));
    }

    [Fact]
    public void VersionComparison_IgnoresMissingComponents()
    {
        Assert.Equal(0, UpdateVersion.Normalize(new Version(0, 5)).CompareTo(UpdateVersion.Normalize(new Version(0, 5, 0, 0))));
        Assert.True(UpdateVersion.Normalize(new Version(0, 10, 0)).CompareTo(UpdateVersion.Normalize(new Version(0, 9, 9))) > 0);
    }

    [Fact]
    public void ParseRelease_ReadsGiteeFieldsAndFallbackHtmlUrl()
    {
        var release = ReleaseApiClient.ParseRelease(SampleReleaseJson, UpdateSource.Gitee);

        Assert.NotNull(release);
        Assert.Equal("v0.5.0", release!.TagName);
        Assert.Equal("AudioRoute v0.5.0", release.Name);
        Assert.Equal("## 更新\n- 示例内容", release.Body);
        Assert.Equal("https://gitee.com/liuxcfreddy/AudioRoute/releases/tag/v0.5.0", release.HtmlUrl);
        Assert.Equal(4, release.Assets.Count);
        Assert.Equal(60600000, release.Assets[1].Size);
    }

    [Fact]
    public void ParseRelease_PreservesGitHubHtmlUrlAndApiUrls()
    {
        const string json = "{\"tag_name\":\"v0.4.2\",\"html_url\":\"https://github.com/liuxcfreddy/AudioRoute/releases/tag/v0.4.2\",\"assets\":[]}";
        var release = ReleaseApiClient.ParseRelease(json, UpdateSource.GitHub);

        Assert.NotNull(release);
        Assert.Equal("https://github.com/liuxcfreddy/AudioRoute/releases/tag/v0.4.2", release!.HtmlUrl);
        Assert.Equal("https://api.github.com/repos/liuxcfreddy/AudioRoute/releases/latest", ReleaseApiClient.GetLatestApiUrl(UpdateSource.GitHub));
        Assert.Equal("https://gitee.com/api/v5/repos/liuxcfreddy/AudioRoute/releases/latest", ReleaseApiClient.GetLatestApiUrl(UpdateSource.Gitee));
    }

    [Fact]
    public void ParseRelease_ReturnsNullForInvalidJsonOrMissingTag()
    {
        Assert.Null(ReleaseApiClient.ParseRelease(""));
        Assert.Null(ReleaseApiClient.ParseRelease("not-json"));
        Assert.Null(ReleaseApiClient.ParseRelease("{}"));
        Assert.Null(ReleaseApiClient.ParseRelease("{\"name\":\"no tag\"}"));
    }

    [Fact]
    public void SelectAsset_PicksMsiForInstalledAndPortableZipForPortable()
    {
        var release = ReleaseApiClient.ParseRelease(SampleReleaseJson)!;

        var installed = UpdateAssetSelector.Select(release.Assets, installedEdition: true);
        var portable = UpdateAssetSelector.Select(release.Assets, installedEdition: false);

        Assert.Equal("AudioRoute-0.5.0-x64.msi", installed?.Name);
        Assert.Equal("AudioRoute-0.5.0-win-x64-portable.zip", portable?.Name);
    }

    [Fact]
    public void SelectAsset_ReturnsNullWhenMatchingAssetIsMissing()
    {
        var assets = new[]
        {
            new ReleaseAsset { Name = "SHA256SUMS.txt", DownloadUrl = "https://example.test/SHA256SUMS.txt" },
            new ReleaseAsset { Name = "v0.5.0.zip", DownloadUrl = "https://example.test/v0.5.0.zip" }
        };

        Assert.Null(UpdateAssetSelector.Select(assets, installedEdition: true));
        Assert.Null(UpdateAssetSelector.Select(assets, installedEdition: false));
    }

    [Fact]
    public void Evaluate_ReportsUpdateAvailableWithSelectedAsset()
    {
        var release = ReleaseApiClient.ParseRelease(SampleReleaseJson)!;

        var result = UpdateService.Evaluate(new Version(0, 4, 2, 0), release, installedEdition: true, source: UpdateSource.Gitee, speedBps: 800_000);

        Assert.Equal(UpdateCheckOutcome.UpdateAvailable, result.Outcome);
        Assert.Equal(new Version(0, 5, 0, 0), result.LatestVersion);
        Assert.Equal("AudioRoute-0.5.0-x64.msi", result.Asset?.Name);
        Assert.Equal("https://gitee.com/liuxcfreddy/AudioRoute/releases/tag/v0.5.0", result.ReleasePageUrl);
        Assert.Equal(UpdateSource.Gitee, result.Source);
        Assert.Equal("Gitee 镜像", result.SourceDisplayName);
    }

    [Fact]
    public void Evaluate_ReportsUpToDateAndNewerThanLatest()
    {
        var release = ReleaseApiClient.ParseRelease(SampleReleaseJson)!;

        var upToDate = UpdateService.Evaluate(new Version(0, 5, 0, 0), release, installedEdition: false);
        var newer = UpdateService.Evaluate(new Version(0, 6, 0, 0), release, installedEdition: false);

        Assert.Equal(UpdateCheckOutcome.UpToDate, upToDate.Outcome);
        Assert.Equal(UpdateCheckOutcome.NewerThanLatest, newer.Outcome);
        Assert.Null(newer.Asset);
    }

    [Fact]
    public void Evaluate_ReportsNoReleaseWithSelectedSourcePageUrl()
    {
        var result = UpdateService.Evaluate(new Version(0, 4, 2, 0), null, installedEdition: true, source: UpdateSource.GitHub);

        Assert.Equal(UpdateCheckOutcome.NoRelease, result.Outcome);
        Assert.Equal(ReleaseApiClient.GitHubReleasesPageUrl, result.ReleasePageUrl);
        Assert.Equal(UpdateSource.GitHub, result.Source);
    }

    [Fact]
    public void Evaluate_ThrowsForUnrecognizedReleaseTag()
    {
        var release = new ReleaseInfo { TagName = "latest" };

        Assert.Throws<UpdateException>(() => UpdateService.Evaluate(new Version(0, 4, 2, 0), release, installedEdition: true));
    }

    [Theory]
    [InlineData(UpdateSource.GitHub, 1024 * 1024, true)]
    [InlineData(UpdateSource.GitHub, 1024 * 1024 - 1, false)]
    [InlineData(UpdateSource.GitHub, 0, false)]
    [InlineData(UpdateSource.Gitee, 500 * 1024, true)]
    [InlineData(UpdateSource.Gitee, 500 * 1024 - 1, false)]
    [InlineData(UpdateSource.Gitee, 0, false)]
    public void IsSourceSpeedAcceptable_UsesRequestedThresholds(UpdateSource source, double bps, bool expected)
    {
        Assert.Equal(expected, UpdateService.IsSourceSpeedAcceptable(source, bps));
    }

    [Theory]
    [InlineData(2 * 1024 * 1024, "2.00 MB/s")]
    [InlineData(512 * 1024, "512 KB/s")]
    [InlineData(500 * 1024, "500 KB/s")]
    public void FormatSpeed_UsesReadableUnits(double bps, string expected)
    {
        Assert.Equal(expected, UpdateService.FormatSpeed(bps));
    }

    [Theory]
    [InlineData(false, "https://github-dl.test/AudioRoute-9.9.9-win-x64-portable.zip")]
    [InlineData(true, "https://github-dl.test/AudioRoute-9.9.9-x64.msi")]
    public async Task Check_GitHubPassingSpeed_UsesGitHubAndSkipsGitee(bool installedEdition, string expectedAssetUrl)
    {
        var ghRelease = MakeRelease("9.9.9", "https://github-dl.test");
        var fake = new FakeReleaseClient
        {
            OnGetLatest = (source, _) => Task.FromResult<ReleaseInfo?>(source == UpdateSource.GitHub ? ghRelease : MakeRelease("9.9.9", "https://gitee-dl.test")),
            OnMeasure = (source, _) => Task.FromResult(3 * 1024.0 * 1024.0)
        };
        var service = NewService(fake, installedEdition);

        var result = await service.CheckForUpdatesAsync();

        Assert.Equal(UpdateCheckOutcome.UpdateAvailable, result.Outcome);
        Assert.Equal(UpdateSource.GitHub, result.Source);
        Assert.Same(ghRelease, result.Release);
        Assert.Equal(expectedAssetUrl, result.Asset?.DownloadUrl);
        Assert.Equal(new[] { UpdateSource.GitHub }, fake.LatestCalls);
        Assert.Equal(new[] { UpdateSource.GitHub }, fake.MeasureCalls.Select(c => c.Source));
        Assert.Equal(expectedAssetUrl, fake.MeasureCalls[0].Url);
    }

    [Fact]
    public async Task Check_GitHubSlow_FallsBackToGiteeEvenWhenGiteeSlowerThanGitHubButAboveGiteeThreshold()
    {
        // GitHub = 0.8 MB/s (fails 1 MB/s); Gitee = 0.8 MB/s (passes 500 KB/s).
        const double speed = 0.8 * 1024 * 1024;
        var fake = new FakeReleaseClient
        {
            OnGetLatest = (source, _) => Task.FromResult<ReleaseInfo?>(
                source == UpdateSource.GitHub ? MakeRelease("9.9.9", "https://github-dl.test") : MakeRelease("9.9.9", "https://gitee-dl.test")),
            OnMeasure = (source, _) => Task.FromResult(speed)
        };
        var service = NewService(fake, installedEdition: true);

        var result = await service.CheckForUpdatesAsync();

        Assert.Equal(UpdateSource.Gitee, result.Source);
        Assert.StartsWith("https://gitee-dl.test/", result.Asset?.DownloadUrl);
        Assert.EndsWith("-x64.msi", result.Asset?.Name);
        Assert.Equal(new[] { UpdateSource.GitHub, UpdateSource.Gitee }, fake.LatestCalls);
        Assert.Equal(2, result.ProbeResults.Count);
        Assert.False(result.ProbeResults[0].Success);
        Assert.True(result.ProbeResults[1].Success);
    }

    [Fact]
    public async Task Check_GitHubApiUnreachable_FallsBackToGitee()
    {
        var fake = new FakeReleaseClient
        {
            OnGetLatest = (source, _) => source == UpdateSource.GitHub
                ? throw new HttpRequestException("simulated GitHub unreachable")
                : Task.FromResult<ReleaseInfo?>(MakeRelease("9.9.9", "https://gitee-dl.test")),
            OnMeasure = (source, _) => Task.FromResult(600.0 * 1024.0)
        };
        var service = NewService(fake, installedEdition: false);

        var result = await service.CheckForUpdatesAsync();

        Assert.Equal(UpdateSource.Gitee, result.Source);
        Assert.Equal(new[] { UpdateSource.GitHub, UpdateSource.Gitee }, fake.LatestCalls);
        Assert.Equal(new[] { UpdateSource.Gitee }, fake.MeasureCalls.Select(c => c.Source));
    }

    [Fact]
    public async Task Check_GitHubTimedOutDuringApiCheck_StillTriesGitee()
    {
        var fake = new FakeReleaseClient
        {
            OnGetLatest = (source, _) => source == UpdateSource.GitHub
                ? throw new OperationCanceledException("API timeout")
                : Task.FromResult<ReleaseInfo?>(MakeRelease("9.9.9", "https://gitee-dl.test")),
            OnMeasure = (source, _) => Task.FromResult(2.0 * 1024.0 * 1024.0)
        };
        var service = NewService(fake, installedEdition: false);

        var result = await service.CheckForUpdatesAsync(new CancellationToken(false));

        Assert.Equal(UpdateSource.Gitee, result.Source);
        Assert.Equal(new[] { UpdateSource.GitHub, UpdateSource.Gitee }, fake.LatestCalls);
    }

    [Fact]
    public async Task Check_BothSourcesBelowSpeedThreshold_ThrowsCheckFailedWithBothSpeeds()
    {
        var fake = new FakeReleaseClient
        {
            OnGetLatest = (source, _) => Task.FromResult<ReleaseInfo?>(MakeRelease("9.9.9", source == UpdateSource.GitHub ? "https://github-dl.test" : "https://gitee-dl.test")),
            OnMeasure = (source, _) => Task.FromResult(source == UpdateSource.GitHub ? 900.0 * 1024.0 : 400.0 * 1024.0)
        };
        var service = NewService(fake, installedEdition: false);

        var ex = await Assert.ThrowsAsync<UpdateException>(() => service.CheckForUpdatesAsync());

        Assert.StartsWith("检查失败：", ex.Message);
        Assert.Contains("GitHub", ex.Message);
        Assert.Contains("Gitee 镜像", ex.Message);
        Assert.Contains("900 KB/s", ex.Message);
        Assert.Contains("400 KB/s", ex.Message);
        Assert.Equal(new[] { UpdateSource.GitHub, UpdateSource.Gitee }, fake.LatestCalls);
    }

    [Fact]
    public async Task Check_BothSourcesUnreachable_ThrowsCheckFailed()
    {
        var fake = new FakeReleaseClient
        {
            OnGetLatest = (source, _) => throw new HttpRequestException("offline"),
            OnMeasure = (source, _) => Task.FromResult(0.0)
        };
        var service = NewService(fake, installedEdition: false);

        var ex = await Assert.ThrowsAsync<UpdateException>(() => service.CheckForUpdatesAsync());

        Assert.StartsWith("检查失败：", ex.Message);
        Assert.Contains("GitHub", ex.Message);
        Assert.Contains("Gitee 镜像", ex.Message);
    }

    [Fact]
    public async Task Check_MissingMatchingAsset_SkipsSpeedProbeForThatSourceAndFallsBack()
    {
        var fake = new FakeReleaseClient
        {
            OnGetLatest = (source, _) => Task.FromResult<ReleaseInfo?>(
                source == UpdateSource.GitHub ? MakeRelease("9.9.9", "https://github-dl.test", includeExpectedAsset: false) : MakeRelease("9.9.9", "https://gitee-dl.test")),
            OnMeasure = (source, _) => Task.FromResult(2.0 * 1024.0 * 1024.0)
        };
        var service = NewService(fake, installedEdition: true);

        var result = await service.CheckForUpdatesAsync();

        Assert.Equal(UpdateSource.Gitee, result.Source);
        Assert.Equal(new[] { UpdateSource.Gitee }, fake.MeasureCalls.Select(c => c.Source));
    }

    [Fact]
    public async Task Check_UserCancellation_IsNotTreatedAsSourceFailureOrFallback()
    {
        using var cts = new CancellationTokenSource();
        var fake = new FakeReleaseClient
        {
            OnGetLatest = (source, _) => Task.FromResult<ReleaseInfo?>(MakeRelease("9.9.9", "https://github-dl.test")),
            OnMeasure = (source, _) =>
            {
                cts.Cancel();
                throw new OperationCanceledException();
            }
        };
        var service = NewService(fake, installedEdition: false);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.CheckForUpdatesAsync(cts.Token));
        Assert.Equal(new[] { UpdateSource.GitHub }, fake.LatestCalls);
    }

    [Fact]
    public async Task StartupCheck_UsesGitHubWithoutSpeedProbe()
    {
        var fake = new FakeReleaseClient
        {
            OnGetLatest = (source, _) => Task.FromResult<ReleaseInfo?>(
                source == UpdateSource.GitHub ? MakeRelease("9.9.9", "https://github-dl.test") : MakeRelease("9.9.9", "https://gitee-dl.test"))
        };
        var service = NewService(fake, installedEdition: false);

        var result = await service.CheckForUpdatesOnStartupAsync();

        Assert.NotNull(result);
        Assert.Equal(UpdateCheckOutcome.UpdateAvailable, result!.Outcome);
        Assert.Equal(UpdateSource.GitHub, result.Source);
        Assert.Empty(fake.MeasureCalls);
        Assert.Equal(new[] { UpdateSource.GitHub }, fake.LatestCalls);
    }

    [Fact]
    public async Task StartupCheck_FallsBackToGiteeWhenGitHubUnavailable()
    {
        var fake = new FakeReleaseClient
        {
            OnGetLatest = (source, _) =>
            {
                if (source == UpdateSource.GitHub) throw new HttpRequestException("offline");
                return Task.FromResult<ReleaseInfo?>(MakeRelease("9.9.9", "https://gitee-dl.test"));
            }
        };
        var service = NewService(fake, installedEdition: false);

        var result = await service.CheckForUpdatesOnStartupAsync();

        Assert.NotNull(result);
        Assert.Equal(UpdateSource.Gitee, result!.Source);
        Assert.Equal(new[] { UpdateSource.GitHub, UpdateSource.Gitee }, fake.LatestCalls);
    }

    [Fact]
    public async Task StartupCheck_UpToDateProducesNoNotification()
    {
        var current = UpdateVersion.FormatDisplay(AppVersion.Current, withPrefix: false);
        var release = MakeRelease(current, "https://github-dl.test");
        var fake = new FakeReleaseClient
        {
            OnGetLatest = (_, _) => Task.FromResult<ReleaseInfo?>(release)
        };
        var service = NewService(fake, installedEdition: false);

        var result = await service.CheckForUpdatesOnStartupAsync();

        Assert.NotNull(result);
        Assert.Equal(UpdateCheckOutcome.UpToDate, result!.Outcome);
        Assert.Null(UpdateService.CreateStartupUpdateNotification(result));
    }

    [Fact]
    public async Task StartupCheck_UpdateAvailableProducesNotificationWithVersions()
    {
        var release = MakeRelease("9.9.9", "https://github-dl.test");
        var fake = new FakeReleaseClient
        {
            OnGetLatest = (_, _) => Task.FromResult<ReleaseInfo?>(release)
        };
        var service = NewService(fake, installedEdition: false);

        var result = await service.CheckForUpdatesOnStartupAsync();
        var notification = UpdateService.CreateStartupUpdateNotification(result!);

        Assert.NotNull(notification);
        Assert.Contains("9.9.9", notification!.Title + notification.Body);
        Assert.Contains(AppVersion.Display, notification.Body);
    }

    private sealed class FakeReleaseClient : IUpdateReleaseClient
    {
        public Func<UpdateSource, CancellationToken, Task<ReleaseInfo?>> OnGetLatest { get; init; } = (_, _) => Task.FromResult<ReleaseInfo?>(null);
        public Func<UpdateSource, string, Task<double>> OnMeasure { get; init; } = (_, _) => Task.FromResult(0.0);

        public List<UpdateSource> LatestCalls { get; } = new();
        public List<(UpdateSource Source, string Url)> MeasureCalls { get; } = new();

        public Task<ReleaseInfo?> GetLatestAsync(UpdateSource source, CancellationToken cancellationToken)
        {
            LatestCalls.Add(source);
            return OnGetLatest(source, cancellationToken);
        }

        public Task<double> MeasureDownloadSpeedBpsAsync(UpdateSource source, string downloadUrl, CancellationToken cancellationToken)
        {
            MeasureCalls.Add((source, downloadUrl));
            return OnMeasure(source, downloadUrl);
        }

        public Task DownloadAsync(ReleaseAsset asset, string destinationPath, IProgress<UpdateDownloadProgress>? progress, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
