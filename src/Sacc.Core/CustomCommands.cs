using System.Text.RegularExpressions;
using Sacc.Core.Model;

namespace Sacc.Core;

/// <summary>User-defined console commands: one chat line with {placeholders}, each placeholder becoming a parameter.
/// They are saved to the user's own file and listed in the Console under the "Custom" category.</summary>
public static partial class CustomCommands
{
    public const string Category = "Custom";
    public const string IdPrefix = "custom-";

    [GeneratedRegex(@"\{(\w+)\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex NonSlug();

    /// <summary>Distinct placeholder names in the order they first appear in the template.</summary>
    public static IReadOnlyList<string> PlaceholdersIn(string template) =>
        Placeholder().Matches(template).Select(m => m.Groups[1].Value)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>One parameter per placeholder, keeping the settings of any parameter that already exists by that name.</summary>
    public static List<ParamDef> ParamsFor(string template, IEnumerable<ParamDef> existing)
    {
        var known = existing.ToList();
        return PlaceholdersIn(template)
            .Select(n => known.FirstOrDefault(p => string.Equals(p.Name, n, StringComparison.OrdinalIgnoreCase))
                         ?? new ParamDef { Name = n })
            .ToList();
    }

    /// <summary>Problems that would stop the command from saving or sending. Empty when it is good to go.</summary>
    public static List<string> Validate(string name, string template, IReadOnlyList<ParamDef> parameters)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(name)) errors.Add("Give the command a name.");
        if (string.IsNullOrWhiteSpace(template)) errors.Add("Write the chat line to send.");
        else if (template.Any(char.IsControl)) errors.Add("The chat line can't contain a line break.");
        foreach (var p in PlaceholdersIn(template))
            if (!parameters.Any(x => string.Equals(x.Name, p, StringComparison.OrdinalIgnoreCase)))
                errors.Add($"{{{p}}} has no parameter.");
        foreach (var p in parameters.Where(p => p.Source != ParamSource.Typed && p.Kind != ParamKind.Message))
            errors.Add($"{{{p.Name}}} is filled in automatically, so it must be a Message (a coordinate).");
        return errors;
    }

    /// <summary>A position as the game wants it in a chat line: "X Y Z", plain numbers, dot decimals.</summary>
    public static string Coords(Vec3 v) =>
        string.Join(" ", new[] { v.X, v.Y, v.Z }.Select(n => n.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)));

    /// <summary>A stable id from the name, unique among <paramref name="takenIds"/>.</summary>
    public static string NewId(string name, IEnumerable<string> takenIds)
    {
        var slug = NonSlug().Replace(name.ToLowerInvariant(), "-").Trim('-');
        if (slug.Length == 0) slug = "command";
        var taken = takenIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var id = IdPrefix + slug;
        for (var n = 2; taken.Contains(id); n++) id = $"{IdPrefix}{slug}-{n}";
        return id;
    }

    public static CommandDef Build(string id, string name, string template, string description, bool dangerous,
                                   IReadOnlyList<ParamDef> parameters) => new()
    {
        Id = id,
        Name = name.Trim(),
        Category = Category,
        Template = template.Trim(),
        Description = description.Trim(),
        Notes = "Defined by you in SACC.",
        Confidence = Model.Confidence.Unverified,
        Dangerous = dangerous,
        Params = parameters.Select(p => new ParamDef
        {
            Name = p.Name, Kind = p.Kind, Source = p.Source, Optional = p.Optional, Default = p.Default, Hint = p.Hint,
        }).ToList(),
    };

    /// <summary>The custom commands saved in <paramref name="path"/>; a missing file means none.</summary>
    public static List<CommandDef> Load(string path) =>
        JsonStore.LoadOrDefault<CommandCatalog>(path).Commands
            .Where(c => c.Id.StartsWith(IdPrefix, StringComparison.OrdinalIgnoreCase))
            .Select(c => { c.Category = Category; return c; })
            .ToList();

    public static void Save(string path, IEnumerable<CommandDef> commands) =>
        JsonStore.Save(path, new CommandCatalog { Commands = commands.ToList() });
}
