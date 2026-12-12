using System.IO;
using Sacc.Core;
using Sacc.Core.Model;

namespace Sacc.Core.Tests;

public class ProfileResilienceTests
{
    private static string Temp(string json)
    {
        var p = Path.Combine(Path.GetTempPath(), $"prof-{Guid.NewGuid():N}.json");
        File.WriteAllText(p, json);
        return p;
    }

    [Fact]
    public void CleanProfileLoadsWithSettings()
    {
        var p = Temp("""{ "version": 2, "settings": { "theme": "Dark", "mapShowWater": true } }""");
        try
        {
            var (profile, clean) = JsonStore.LoadProfileResilient(p);
            Assert.True(clean);
            Assert.Equal("Dark", profile.Settings.Theme);
            Assert.True(profile.Settings.MapShowWater);
        }
        finally { File.Delete(p); }
    }

    [Fact]
    public void CorruptProfileStillKeepsSettings()
    {
        // 'kits' is the wrong type, so the whole profile won't deserialize — but the player's settings must survive
        // (this is the upgrade case: a schema change breaks one field, settings should not be lost).
        var p = Temp("""{ "version": 2, "settings": { "theme": "Dark", "mapShowWater": true }, "kits": "oops not an array" }""");
        try
        {
            var (profile, clean) = JsonStore.LoadProfileResilient(p);
            Assert.False(clean);
            Assert.Equal("Dark", profile.Settings.Theme);
            Assert.True(profile.Settings.MapShowWater);
        }
        finally { File.Delete(p); }
    }

    [Fact]
    public void MissingFileIsACleanDefault()
    {
        var (profile, clean) = JsonStore.LoadProfileResilient(
            Path.Combine(Path.GetTempPath(), $"no-such-{Guid.NewGuid():N}.json"));
        Assert.True(clean);
        Assert.NotNull(profile.Settings);
    }
}
