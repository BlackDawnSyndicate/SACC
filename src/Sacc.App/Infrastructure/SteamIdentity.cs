using System.IO;
using Microsoft.Win32;
using Sacc.Core;

namespace Sacc.App.Infrastructure;

/// <summary>Who's logged into Steam on this PC: the SteamID64 and the Steam persona name, as far as we can tell.</summary>
public readonly record struct SteamUser(string SteamId64, string? PersonaName);

/// <summary>
/// Best-effort local detection of the player's Steam account, for stamping shared locations with a real in-game
/// identity. Reads only HKCU Valve\Steam registry values and the local <c>loginusers.vdf</c> — nothing is sent
/// anywhere. Never throws; returns null when Steam isn't installed, no one is logged in, or anything goes wrong.
/// </summary>
public static class SteamIdentity
{
    public static SteamUser? Detect()
    {
        try
        {
            var steamPath = RegString(@"Software\Valve\Steam", "SteamPath");
            var autoLogin = RegString(@"Software\Valve\Steam", "AutoLoginUser");

            // 1) The account Steam is running as right now: ActiveProcess\ActiveUser is the 32-bit account id (0 when closed).
            var activeId64 = SteamId.FromAccountId(ActiveAccountId());
            if (activeId64 is not null)
                return new SteamUser(activeId64, PersonaFor(steamPath, activeId64) ?? autoLogin);

            // 2) Steam closed: fall back to the most-recently-logged-in account recorded in loginusers.vdf.
            if (ReadLoginUsers(steamPath) is { } vdf && SteamId.MostRecent(vdf) is { } u)
                return new SteamUser(u.SteamId64, u.PersonaName ?? autoLogin);
        }
        catch { /* best-effort: detection is optional */ }
        return null;
    }

    private static long ActiveAccountId()
    {
        using var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\ActiveProcess");
        return k?.GetValue("ActiveUser") switch { int i => i, long l => l, _ => 0 };
    }

    private static string? RegString(string subKey, string name)
    {
        using var k = Registry.CurrentUser.OpenSubKey(subKey);
        return k?.GetValue(name) as string;
    }

    private static string? ReadLoginUsers(string? steamPath)
    {
        if (string.IsNullOrWhiteSpace(steamPath)) return null;
        var path = Path.Combine(steamPath.Replace('/', Path.DirectorySeparatorChar), "config", "loginusers.vdf");
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    /// <summary>The PersonaName for a specific SteamID64 from loginusers.vdf, when the live account matches a recorded one.</summary>
    private static string? PersonaFor(string? steamPath, string steamId64)
    {
        if (ReadLoginUsers(steamPath) is not { } vdf) return null;
        var recent = SteamId.MostRecent(vdf);
        return recent is { } u && u.SteamId64 == steamId64 ? u.PersonaName : null;
    }
}
