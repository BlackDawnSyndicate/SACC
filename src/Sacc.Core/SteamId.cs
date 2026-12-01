using System.Text.RegularExpressions;

namespace Sacc.Core;

/// <summary>
/// Pure helpers for the local player's Steam identity. The Windows registry / file reads that actually
/// find it live in the app layer (SteamIdentity); kept here are the bits worth unit-testing: turning a
/// 32-bit account id into a SteamID64, and parsing Steam's <c>loginusers.vdf</c>.
/// </summary>
public static class SteamId
{
    /// <summary>Offset for the public universe + individual account type (STEAM_0:*): SteamID64 = base + accountId.</summary>
    public const ulong IndividualBase = 76561197960265728UL;

    /// <summary>A 17-digit SteamID64 as text, from a 32-bit account id (e.g. registry ActiveUser). Null if the id is not positive.</summary>
    public static string? FromAccountId(long accountId) =>
        accountId > 0 ? (IndividualBase + (ulong)accountId).ToString() : null;

    /// <summary>A loosely-valid SteamID64 (17 digits, in the individual range). Doesn't prove the account exists.</summary>
    public static bool LooksLikeSteamId64(string? value) =>
        !string.IsNullOrEmpty(value) && value.Length == 17 && ulong.TryParse(value, out var n) && n >= IndividualBase;

    private static readonly Regex UserBlock = new(
        "\"(?<id>\\d{17})\"\\s*\\{(?<body>[^}]*)\\}",
        RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex KeyValue = new(
        "\"(?<k>[^\"]+)\"\\s+\"(?<v>[^\"]*)\"",
        RegexOptions.Compiled);

    /// <summary>One account from <c>config/loginusers.vdf</c>: its SteamID64 and PersonaName.</summary>
    public readonly record struct LoginUser(string SteamId64, string? PersonaName);

    /// <summary>
    /// The account most likely signed in, parsed from <c>loginusers.vdf</c> text: the one flagged
    /// <c>MostRecent 1</c> (else <c>AutoLogin 1</c>, else the only/first). Null if none can be read.
    /// </summary>
    public static LoginUser? MostRecent(string? vdfText)
    {
        if (string.IsNullOrWhiteSpace(vdfText)) return null;

        LoginUser? first = null, autoLogin = null;
        foreach (Match m in UserBlock.Matches(vdfText))
        {
            var id = m.Groups["id"].Value;
            var body = m.Groups["body"].Value;
            string? persona = null, mostRecent = null, auto = null;
            foreach (Match kv in KeyValue.Matches(body))
            {
                switch (kv.Groups["k"].Value.ToLowerInvariant())
                {
                    case "personaname": persona = kv.Groups["v"].Value; break;
                    case "mostrecent": mostRecent = kv.Groups["v"].Value; break;
                    case "autologin": auto = kv.Groups["v"].Value; break;
                }
            }
            var user = new LoginUser(id, string.IsNullOrWhiteSpace(persona) ? null : persona);
            if (mostRecent == "1") return user;         // the definitive signal
            first ??= user;
            if (auto == "1") autoLogin ??= user;
        }
        return autoLogin ?? first;
    }
}
