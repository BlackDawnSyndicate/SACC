using System.IO;
using Sacc.Core;

namespace Sacc.Core.Tests;

public class FishDataTests
{
    private static string TempFile(string json)
    {
        var p = Path.Combine(Path.GetTempPath(), $"fishtest-{Guid.NewGuid():N}.json");
        File.WriteAllText(p, json);
        return p;
    }

    private const string Sample = """
        {
          "source": "test", "minedAt": "2026-11-30",
          "species": [
            { "name": "Carp", "display": "Carp", "icon": "Fish_Carp", "water": "fresh",
              "minMass": 5, "maxMass": 10, "maxLength": 80,
              "bait": [ { "name": "Corn", "allure": 100 }, { "name": "Cheese", "allure": 80 } ],
              "activity": [0.1,0.1,0.1,0.1,0.1,0.1,0.6,0.9,1,1,1,1,1,1,0.9,0.6,0.1,0.1,0.1,0.1,0.1,0.1,0.1,0.1] },
            { "name": "Tuna", "display": "Tuna", "icon": "Fish_Tuna", "water": "salt",
              "minMass": 10, "maxMass": 50, "maxLength": 150, "bait": [], "activity": [] }
          ]
        }
        """;

    [Fact]
    public void LoadsSpeciesWithFieldsAndWaterType()
    {
        var path = TempFile(Sample);
        try
        {
            var data = FishData.Load(path);
            Assert.Equal(2, data.Count);

            var carp = data.Species.Single(s => s.Name == "Carp");
            Assert.False(carp.IsSalt);
            Assert.Equal("Fish_Carp", carp.Icon);
            Assert.Equal(80, carp.MaxLength);
            Assert.Equal(24, carp.Activity.Count);
            Assert.Equal(2, carp.Bait.Count);
            Assert.Equal("Corn", carp.Bait[0].Name);
            Assert.Equal(100, carp.Bait[0].Allure);

            var tuna = data.Species.Single(s => s.Name == "Tuna");
            Assert.True(tuna.IsSalt);

            Assert.Single(data.OfWater(salt: true));
            Assert.Single(data.OfWater(salt: false));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void ActivityAtWrapsAndActiveAtUsesThreshold()
    {
        var path = TempFile(Sample);
        try
        {
            var carp = FishData.Load(path).Species.Single(s => s.Name == "Carp");
            Assert.Equal(1.0, carp.ActivityAt(10));     // midday peak
            Assert.Equal(0.1, carp.ActivityAt(0));      // night trough
            Assert.Equal(carp.ActivityAt(2), carp.ActivityAt(26)); // hour wraps mod 24
            Assert.True(carp.ActiveAt(10));             // 1.0 >= 0.5
            Assert.False(carp.ActiveAt(0));             // 0.1 < 0.5
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void MissingCurveMeansZeroActivity()
    {
        var path = TempFile(Sample);
        try
        {
            var tuna = FishData.Load(path).Species.Single(s => s.Name == "Tuna");
            Assert.Equal(0, tuna.ActivityAt(12));
            Assert.False(tuna.ActiveAt(12));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void MissingOrMalformedFileYieldsEmpty()
    {
        Assert.Equal(0, FishData.Load(null).Count);
        Assert.Equal(0, FishData.Load(@"X:\no\such\fish.json").Count);

        var bad = TempFile("{ not valid json ");
        try { Assert.Equal(0, FishData.Load(bad).Count); }
        finally { File.Delete(bad); }
    }
}
