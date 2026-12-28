using AudioRoute.App.Interop;
using AudioRoute.App.Models;
using AudioRoute.App.Routing;
using AudioRoute.App.Views;
using Xunit;

namespace AudioRoute.Tests;

public class FormattingAndRoutingHelperTests
{
    [Theory]
    [InlineData("1 - Q27G2SD (4- AMD High Definition Audio Device)", "Q27G2SD")]
    [InlineData("机身麦克风 (3- High Definition Audio Device)", "机身麦克风")]
    [InlineData("麦克风阵列 (Realtek(R) Audio)", "麦克风阵列")]
    [InlineData("耳机 (小米 Air4 SE Hands-Free)", "耳机")]
    [InlineData("扬声器 (JBL PS3300)", "扬声器 (JBL PS3300)")]
    [InlineData("耳机 (Spark MINI Audio)", "耳机 (Spark MINI Audio)")]
    [InlineData("Digital Audio (HDMI) (2- High Definition Audio Device)", "Digital Audio (HDMI)")]
    [InlineData("", "未知设备")]
    public void ShortName_ProducesReadableCompactLabels(string input, string expected)
    {
        Assert.Equal(expected, DeviceDisplay.ShortName(input));
    }

    [Fact]
    public void PolicyEndpoint_PackAndUnpack_RoundTrip()
    {
        const string id = "{0.0.0.00000000}.{b4e74d2d-2093-46d9-abc8-96f513c30faa}";
        var packed = PolicyAdapter.PackEndpointId(id);

        Assert.Equal(@"\\?\SWD#MMDEVAPI#" + id + "#{e6327cad-dcec-4949-ae8a-991e976a79d2}", packed);
        Assert.Equal(id, PolicyAdapter.UnpackEndpointId(packed));
        Assert.Equal(packed, PolicyAdapter.PackEndpointId(packed));
        Assert.Equal(id, PolicyAdapter.UnpackEndpointId(id));
        Assert.Equal(string.Empty, PolicyAdapter.UnpackEndpointId(null));
        Assert.Equal(string.Empty, PolicyAdapter.UnpackEndpointId(""));
        Assert.Equal(string.Empty, PolicyAdapter.UnpackEndpointId("   "));
    }

    [Fact]
    public void FormatBytes_UsesProperDecimalPlaceholder()
    {
        Assert.Equal("57.8 MB", SettingsView.FormatBytes(60_589_030L));
        Assert.Equal("47.9 MB", SettingsView.FormatBytes(50_227_822L));
        Assert.Equal("500 KB", SettingsView.FormatBytes(512_000L));
        Assert.Equal("512 B", SettingsView.FormatBytes(512L));
    }

    [Fact]
    public void ProcessResolver_NormalizesWindowsPathsForStableAppIdentity()
    {
        Assert.Equal(@"c:\program files\app\app.exe", ProcessResolver.NormalizePathKey(@"  C:\Program Files\App\App.exe "));
        Assert.Equal(@"d:\tools\app.exe", ProcessResolver.NormalizePathKey("D:/tools/app.exe"));
    }

    [Fact]
    public void AppIdentity_SameAs_IsCaseInsensitiveForKeysButNotKind()
    {
        var a = new AppIdentity { Kind = "exe", Key = @"C:\Apps\Demo.exe", DisplayName = "Demo" };
        var b = new AppIdentity { Kind = "EXE", Key = @"c:\apps\demo.exe", DisplayName = "Other name" };
        var c = new AppIdentity { Kind = "aumid", Key = @"c:\apps\demo.exe", DisplayName = "Demo" };

        Assert.True(a.SameAs(b));
        Assert.False(a.SameAs(c));
        Assert.False(a.SameAs(null));
    }

    [Fact]
    public void PlaybackOutputList_ForSwitcher_PutsCurrentDefaultFirstAndKeepsHiddenDefault()
    {
        var devices = new[]
        {
            new AudioDeviceItem { Id = "a", Name = "ZJBL", State = AudioEndpointState.Active },
            new AudioDeviceItem { Id = "b", Name = "Q27G2SD", State = AudioEndpointState.Active },
            new AudioDeviceItem { Id = "c", Name = "USB Headset", State = AudioEndpointState.Active },
            new AudioDeviceItem { Id = "d", Name = "Hidden Default", IsHidden = true, IsDefault = true, State = AudioEndpointState.Active },
            new AudioDeviceItem { Id = "e", Name = "Disabled Speaker", State = AudioEndpointState.Disabled },
            new AudioDeviceItem { Id = "f", Name = "Hidden Speaker", IsHidden = true, State = AudioEndpointState.Active }
        };

        var ordered = PlaybackOutputList.ForSwitcher(devices);

        Assert.Equal(new[] { "d", "b", "c", "a" }, ordered.Select(d => d.Id).ToArray());
    }

    [Fact]
    public void PlaybackOutputList_ForSwitcher_IncludesOfflineDefaultSoCurrentOutputRemainsVisible()
    {
        var devices = new[]
        {
            new AudioDeviceItem { Id = "old-default", Name = "Bluetooth Buds", IsDefault = true, State = AudioEndpointState.Unplugged },
            new AudioDeviceItem { Id = "speaker", Name = "Speakers", State = AudioEndpointState.Active }
        };

        var ordered = PlaybackOutputList.ForSwitcher(devices);

        Assert.Equal(2, ordered.Count);
        Assert.Equal("old-default", ordered[0].Id);
        Assert.False(ordered[0].IsOnline);
        Assert.Equal("speaker", ordered[1].Id);
    }

    [Fact]
    public void PlaybackOutputList_ForSwitcher_EmptyWhenOnlyHiddenOrOfflineNonDefaults()
    {
        var devices = new[]
        {
            new AudioDeviceItem { Id = "h", Name = "Hidden", IsHidden = true, State = AudioEndpointState.Active },
            new AudioDeviceItem { Id = "u", Name = "Unplugged", State = AudioEndpointState.Unplugged }
        };

        Assert.Empty(PlaybackOutputList.ForSwitcher(devices));
    }
}
