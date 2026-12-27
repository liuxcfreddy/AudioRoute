using AudioRoute.App.Updates;
using Xunit;

namespace AudioRoute.Tests;

public class UpdateTests
{
    private const string SampleReleaseJson = """
    {
      "id": 1520397,
      "tag_name": "v0.5.0",
      "prerelease": false,
      "name": "AudioRoute v0.5.0",
      "body": "## 更新\n- 示例内容",
      "created_at": "2026-12-27T10:00:00+08:00",
      "assets": [
        { "name": "SHA256SUMS.txt", "browser_download_url": "https://gitee.com/liuxcfreddy/audio-route/releases/download/v0.5.0/SHA256SUMS.txt" },
        { "name": "AudioRoute-0.5.0-win-x64-portable.zip", "browser_download_url": "https://gitee.com/liuxcfreddy/audio-route/releases/download/v0.5.0/AudioRoute-0.5.0-win-x64-portable.zip", "size": 60600000 },
        { "name": "AudioRoute-0.5.0-x64.msi", "browser_download_url": "https://gitee.com/liuxcfreddy/audio-route/releases/download/v0.5.0/AudioRoute-0.5.0-x64.msi" },
        { "name": "v0.5.0.zip", "browser_download_url": "https://gitee.com/liuxcfreddy/audio-route/archive/refs/tags/v0.5.0.zip" }
      ]
    }
    """;

    [Theory]
    [InlineData("v0.5.0", "0.5.0.0")]
    [InlineData("V1.2", "1.2.0.0")]
    [InlineData("0.4.1", "0.4.1.0")]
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
        Assert.True(UpdateVersion.Normalize(new Version(0, 4, 1)).CompareTo(UpdateVersion.Normalize(new Version(0, 4, 0))) > 0);
    }

    [Fact]
    public void ParseRelease_ReadsGiteeFieldsAndAssets()
    {
        var release = GiteeReleaseClient.ParseRelease(SampleReleaseJson);

        Assert.NotNull(release);
        Assert.Equal("v0.5.0", release!.TagName);
        Assert.Equal("AudioRoute v0.5.0", release.Name);
        Assert.Equal("## 更新\n- 示例内容", release.Body);
        Assert.Equal("https://gitee.com/liuxcfreddy/audio-route/releases/tag/v0.5.0", release.HtmlUrl);
        Assert.False(release.Prerelease);
        Assert.Equal(4, release.Assets.Count);
        Assert.Equal(60600000, release.Assets[1].Size);
    }

    [Fact]
    public void ParseRelease_ReturnsNullForInvalidJsonOrMissingTag()
    {
        Assert.Null(GiteeReleaseClient.ParseRelease(""));
        Assert.Null(GiteeReleaseClient.ParseRelease("not-json"));
        Assert.Null(GiteeReleaseClient.ParseRelease("{}"));
        Assert.Null(GiteeReleaseClient.ParseRelease("{\"name\":\"no tag\"}"));
    }

    [Fact]
    public void SelectAsset_PicksMsiForInstalledAndPortableZipForPortable()
    {
        var release = GiteeReleaseClient.ParseRelease(SampleReleaseJson)!;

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
        var release = GiteeReleaseClient.ParseRelease(SampleReleaseJson)!;

        var result = UpdateService.Evaluate(new Version(0, 4, 1, 0), release, installedEdition: true);

        Assert.Equal(UpdateCheckOutcome.UpdateAvailable, result.Outcome);
        Assert.Equal(new Version(0, 5, 0, 0), result.LatestVersion);
        Assert.Equal("AudioRoute-0.5.0-x64.msi", result.Asset?.Name);
        Assert.Equal("https://gitee.com/liuxcfreddy/audio-route/releases/tag/v0.5.0", result.ReleasePageUrl);
    }

    [Fact]
    public void Evaluate_ReportsUpToDateAndNewerThanLatest()
    {
        var release = GiteeReleaseClient.ParseRelease(SampleReleaseJson)!;

        var upToDate = UpdateService.Evaluate(new Version(0, 5, 0, 0), release, installedEdition: false);
        var newer = UpdateService.Evaluate(new Version(0, 6, 0, 0), release, installedEdition: false);

        Assert.Equal(UpdateCheckOutcome.UpToDate, upToDate.Outcome);
        Assert.Equal(UpdateCheckOutcome.NewerThanLatest, newer.Outcome);
        Assert.Null(newer.Asset);
    }

    [Fact]
    public void Evaluate_ReportsNoReleaseWhenApiReturnsNull()
    {
        var result = UpdateService.Evaluate(new Version(0, 4, 1, 0), null, installedEdition: true);

        Assert.Equal(UpdateCheckOutcome.NoRelease, result.Outcome);
        Assert.Equal(GiteeReleaseClient.ReleasesPageUrl, result.ReleasePageUrl);
        Assert.Null(result.Release);
    }

    [Fact]
    public void Evaluate_ThrowsForUnrecognizedReleaseTag()
    {
        var release = new ReleaseInfo { TagName = "latest" };

        Assert.Throws<UpdateException>(() => UpdateService.Evaluate(new Version(0, 4, 1, 0), release, installedEdition: true));
    }
}
