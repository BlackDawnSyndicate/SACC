using System.Globalization;
using System.IO;
using System.Text.Json;

namespace Sacc.Core.Updates;

/// <summary>The newest GitHub release, reduced to what the updater needs.</summary>
/// <param name="Tag">The release tag as published, e.g. "v0.8.77".</param>
/// <param name="Version">The tag read as a version (major.minor.build; the leading "v" is dropped).</param>
/// <param name="PageUrl">The release's web page, for the notes.</param>
/// <param name="Notes">The release body text (the notes written on GitHub).</param>
/// <param name="AssetName">The Windows zip's file name, or null when the release has none.</param>
/// <param name="AssetUrl">The zip's download URL, or null when the release has none.</param>
public sealed record ReleaseInfo(string Tag, Version Version, string PageUrl, string Notes, string? AssetName, string? AssetUrl);

/// <summary>How the running build compares with the latest release.</summary>
public enum UpdateState
{
    /// <summary>The running build is the latest release.</summary>
    UpToDate,
    /// <summary>A newer release exists.</summary>
    Available,
    /// <summary>The running build is newer than the latest release (a build not yet published).</summary>
    AheadOfRelease,
}

/// <summary>
/// The pure half of the updater: reads the GitHub "latest release" document, picks the Windows zip out of it, and
/// decides whether the running build is behind. The HTTP and the file work live in the app; this part is unit-tested.
/// </summary>
public static class UpdateCheck
{
    /// <summary>The release zip the updater downloads: SACC-&lt;version&gt;-win-x64.zip.</summary>
    public const string WindowsAssetSuffix = "-win-x64.zip";

    /// <summary>Downloads are only taken from the SACC repository's own release pages, so a changed API response
    /// cannot point the updater at another site.</summary>
    public const string TrustedDownloadPrefix = "https://github.com/BlackDawnSyndicate/SACC/releases/download/";

    /// <summary>Reads a tag like "v0.8.92" or "0.8.92" as a version. Up to four dotted numbers; missing parts are zero.</summary>
    public static bool TryParseVersion(string? text, out Version version)
    {
        version = new Version(0, 0, 0, 0);
        var s = (text ?? "").Trim();
        if (s.Length > 0 && (s[0] == 'v' || s[0] == 'V')) s = s[1..];
        var parts = s.Split('.');
        if (parts.Length is < 1 or > 4) return false;

        var nums = new int[4];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n < 0) return false;
            nums[i] = n;
        }

        version = new Version(nums[0], nums[1], nums[2], nums[3]);
        return true;
    }

    /// <summary>Reads the body of GitHub's <c>GET /repos/{owner}/{repo}/releases/latest</c>. Returns null when the document
    /// has no usable version tag. A release with no Windows zip still parses, with a null asset.</summary>
    /// <exception cref="JsonException">The stream is not JSON.</exception>
    public static ReleaseInfo? ParseLatest(Stream json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return null;

        var tag = Str(root, "tag_name");
        if (tag is null || !TryParseVersion(tag, out var version)) return null;

        string? assetName = null, assetUrl = null;
        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var a in assets.EnumerateArray())
            {
                var name = Str(a, "name");
                if (name is null || !name.EndsWith(WindowsAssetSuffix, StringComparison.OrdinalIgnoreCase)) continue;
                assetName = name;
                assetUrl = Str(a, "browser_download_url");
                break;
            }
        }

        return new ReleaseInfo(tag, version, Str(root, "html_url") ?? "", Str(root, "body") ?? "", assetName, assetUrl);
    }

    /// <summary>Compares the running build with the latest release by major, minor and build number.</summary>
    public static UpdateState Evaluate(Version current, ReleaseInfo latest)
    {
        var cmp = (current.Major, current.Minor, current.Build).CompareTo((latest.Version.Major, latest.Version.Minor, latest.Version.Build));
        return cmp < 0 ? UpdateState.Available : cmp > 0 ? UpdateState.AheadOfRelease : UpdateState.UpToDate;
    }

    /// <summary>True for a SHA-256 digest written as 64 hexadecimal characters (either case).</summary>
    public static bool IsValidSha256Hex(string? s) =>
        s is { Length: 64 } && s.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f') or (>= 'A' and <= 'F'));

    /// <summary>True when the URL points into the SACC repository's own release downloads.</summary>
    public static bool IsTrustedDownload(string? url) =>
        url is not null && url.StartsWith(TrustedDownloadPrefix, StringComparison.OrdinalIgnoreCase);

    private static string? Str(JsonElement e, string prop) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(prop, out var p) && p.ValueKind == JsonValueKind.String
            ? p.GetString()
            : null;
}
