using System.Text.Json;
using Sacc.Core.Model;

namespace Sacc.Core;

public static class JsonStore
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static T LoadOrDefault<T>(string path) where T : new()
    {
        if (!File.Exists(path)) return new T();
        using var stream = File.OpenRead(path);
        return JsonSerializer.Deserialize<T>(stream, Options) ?? new T();
    }

    /// <summary>Load the profile without ever losing the player's <see cref="Settings"/> to an upgrade: a schema change
    /// (or a corrupt kit/macro) makes the whole-profile parse throw, which would otherwise reset everything to defaults.
    /// When that happens we still salvage the <c>settings</c> block on its own, so preferences survive version upgrades
    /// and restarts. Returns the profile and whether it parsed cleanly (false = the file should be kept aside).</summary>
    public static (Profile Profile, bool Clean) LoadProfileResilient(string path)
    {
        if (!File.Exists(path)) return (new Profile(), true);
        var json = File.ReadAllText(path);
        try
        {
            return (JsonSerializer.Deserialize<Profile>(json, Options) ?? new Profile(), true);
        }
        catch (JsonException)
        {
            return (new Profile { Settings = SalvageSettings(json) ?? new Settings() }, false);
        }
    }

    /// <summary>Pull just the <c>settings</c> object out of a profile JSON that won't fully deserialize.</summary>
    private static Settings? SalvageSettings(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            foreach (var key in new[] { "settings", "Settings" })
                if (doc.RootElement.TryGetProperty(key, out var node))
                    return node.Deserialize<Settings>(Options);
        }
        catch (JsonException) { }
        return null;
    }

    /// <summary>Write to a temp file then swap it in, so a crash never leaves a half-written profile.</summary>
    public static void Save<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(value, Options));
        File.Move(tmp, path, overwrite: true);
    }

    public static CommandCatalog LoadCatalog(string path)
    {
        var catalog = LoadOrDefault<CommandCatalog>(path);
        var dupes = catalog.Commands.GroupBy(c => c.Id, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (dupes.Count > 0)
            throw new InvalidDataException($"Duplicate command ids in catalog: {string.Join(", ", dupes)}");
        return catalog;
    }
}
