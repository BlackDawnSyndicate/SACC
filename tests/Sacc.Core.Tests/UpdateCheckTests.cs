using System.Text;
using Sacc.Core.Updates;

namespace Sacc.Core.Tests;

public class UpdateCheckTests
{
    private static Stream Json(string text) => new MemoryStream(Encoding.UTF8.GetBytes(text));

    private const string LatestDoc = """
        {"tag_name":"v0.8.77","name":"SACC 0.8.77","html_url":"https://github.com/BlackDawnSyndicate/SACC/releases/tag/v0.8.77",
         "body":"Notes here",
         "assets":[
           {"name":"SACC-0.8.77-source.zip","browser_download_url":"https://github.com/BlackDawnSyndicate/SACC/releases/download/v0.8.77/SACC-0.8.77-source.zip"},
           {"name":"SACC-0.8.77-win-x64.zip","browser_download_url":"https://github.com/BlackDawnSyndicate/SACC/releases/download/v0.8.77/SACC-0.8.77-win-x64.zip"}
         ]}
        """;

    [Theory]
    [InlineData("v0.8.92", 0, 8, 92)]
    [InlineData("0.8.92", 0, 8, 92)]
    [InlineData("V1.2", 1, 2, 0)]
    [InlineData(" v2 ", 2, 0, 0)]
    public void ParsesTagsWithOrWithoutTheLeadingV(string tag, int major, int minor, int build)
    {
        Assert.True(UpdateCheck.TryParseVersion(tag, out var v));
        Assert.Equal(new Version(major, minor, build, 0), v);
    }

    [Theory]
    [InlineData("")]
    [InlineData("latest")]
    [InlineData("v0.8.x")]
    [InlineData("0.8.-1")]
    [InlineData("1.2.3.4.5")]
    public void RejectsTagsThatAreNotVersions(string tag)
    {
        Assert.False(UpdateCheck.TryParseVersion(tag, out _));
    }

    [Fact]
    public void ParseLatestPicksTheWindowsZipAndSkipsTheSourceZip()
    {
        var r = UpdateCheck.ParseLatest(Json(LatestDoc));
        Assert.NotNull(r);
        Assert.Equal("v0.8.77", r!.Tag);
        Assert.Equal(new Version(0, 8, 77, 0), r.Version);
        Assert.Equal("Notes here", r.Notes);
        Assert.Equal("SACC-0.8.77-win-x64.zip", r.AssetName);
        Assert.Equal("https://github.com/BlackDawnSyndicate/SACC/releases/download/v0.8.77/SACC-0.8.77-win-x64.zip", r.AssetUrl);
    }

    [Fact]
    public void ParseLatestReturnsNullWhenThereIsNoVersionTag()
    {
        Assert.Null(UpdateCheck.ParseLatest(Json("""{"tag_name":"nightly","assets":[]}""")));
        Assert.Null(UpdateCheck.ParseLatest(Json("""{"message":"Not Found"}""")));
    }

    [Fact]
    public void ParseLatestKeepsAReleaseThatHasNoWindowsZip()
    {
        var r = UpdateCheck.ParseLatest(Json("""{"tag_name":"v1.0.0","assets":[{"name":"notes.txt"}]}"""));
        Assert.NotNull(r);
        Assert.Null(r!.AssetName);
        Assert.Null(r.AssetUrl);
    }

    [Theory]
    [InlineData("0.8.92", "0.8.77", UpdateState.AheadOfRelease)]
    [InlineData("0.8.77", "0.8.78", UpdateState.Available)]
    [InlineData("0.8.92", "0.8.92", UpdateState.UpToDate)]
    [InlineData("0.8.9", "0.8.10", UpdateState.Available)]
    [InlineData("0.9.0", "0.8.99", UpdateState.AheadOfRelease)]
    public void EvaluateComparesByMajorMinorAndBuild(string current, string latest, UpdateState expected)
    {
        Assert.True(UpdateCheck.TryParseVersion(current, out var cur));
        Assert.True(UpdateCheck.TryParseVersion(latest, out var lat));
        var release = new ReleaseInfo("v" + latest, lat, "", "", null, null);
        Assert.Equal(expected, UpdateCheck.Evaluate(cur, release));
    }

    [Theory]
    [InlineData("https://github.com/BlackDawnSyndicate/SACC/releases/download/v0.8.77/SACC-0.8.77-win-x64.zip", true)]
    [InlineData("https://github.com/SomeoneElse/SACC/releases/download/v0.8.77/SACC-0.8.77-win-x64.zip", false)]
    [InlineData("https://evil.example/SACC-0.8.77-win-x64.zip", false)]
    [InlineData("http://github.com/BlackDawnSyndicate/SACC/releases/download/v1/x.zip", false)]
    [InlineData(null, false)]
    public void OnlyTheSaccRepositoryDownloadsAreTrusted(string? url, bool expected)
    {
        Assert.Equal(expected, UpdateCheck.IsTrustedDownload(url));
    }
}
