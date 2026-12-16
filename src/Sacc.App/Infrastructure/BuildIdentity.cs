using System.IO;
using System.Security.Cryptography;

namespace Sacc.App.Infrastructure;

/// <summary>
/// This running build's identity: its version, and the SHA-256 of the SACC.exe it runs from. PNUT broadcasts both, and
/// About shows them, so a user can compare them with the hash published for that version on the release page.
/// </summary>
public static class BuildIdentity
{
    private static readonly Lazy<string> Hash = new(ComputeHash);

    /// <summary>The version as release tags write it, e.g. "0.8.92" (the assembly's revision is always 0).</summary>
    public static string Version
    {
        get
        {
            var v = typeof(BuildIdentity).Assembly.GetName().Version ?? new Version(0, 0, 0, 0);
            return $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }

    /// <summary>The SHA-256 of the running SACC.exe as 64 lowercase hex characters, or "" if the file could not be read.</summary>
    public static string ExeHash => Hash.Value;

    private static string ComputeHash()
    {
        try
        {
            var path = Environment.ProcessPath;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                FileLog.Write("WARN", "Build hash unavailable: the running program's path was not found.");
                return "";
            }

            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            FileLog.Write("WARN", $"Build hash unavailable: {ex.Message}");
            return "";
        }
    }
}
