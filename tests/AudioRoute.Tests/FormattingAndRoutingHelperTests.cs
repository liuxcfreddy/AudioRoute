using AudioRoute.App.Interop;
using AudioRoute.App.Models;
using AudioRoute.App.Routing;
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
}
