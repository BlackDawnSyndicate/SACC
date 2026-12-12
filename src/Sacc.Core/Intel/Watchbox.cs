namespace Sacc.Core.Intel;

/// <summary>When a watchbox fires: on entities entering its area, leaving it, or both.</summary>
public enum WatchboxTrigger { Enter, Leave, Both }

/// <summary>
/// A user if-then rule tied to a drawn area (Phase D): "tell me when a player <see cref="Trigger"/>s this
/// area." Referenced by the area annotation's id so it survives the area being reshaped, and kept as plain
/// settable properties so it round-trips through the profile JSON. The engine watches; this is only the config.
/// </summary>
public sealed class Watchbox
{
    public string Id { get; set; } = "";
    /// <summary>A display name for the rule (defaults to the area's label when created).</summary>
    public string Name { get; set; } = "";
    /// <summary>The <see cref="Annotation.Id"/> of the area this rule watches.</summary>
    public string AreaId { get; set; } = "";
    public WatchboxTrigger Trigger { get; set; } = WatchboxTrigger.Enter;
    public bool Enabled { get; set; } = true;

    public static string NewId() => $"wb-{Guid.NewGuid():N}"[..11];
}

/// <summary>One fired watchbox event: an entity crossed a watched area's boundary.</summary>
/// <param name="WatchboxId">The rule that fired.</param>
/// <param name="WatchboxName">Its display name, for the message.</param>
/// <param name="EntityId">The entity (e.g. a player's SteamID64) that crossed.</param>
/// <param name="EntityName">Its display name at the time, for the message.</param>
/// <param name="Direction">Which way it crossed: <see cref="WatchboxTrigger.Enter"/> or <see cref="WatchboxTrigger.Leave"/>.</param>
public sealed record WatchboxAlert(string WatchboxId, string WatchboxName, string EntityId, string EntityName, WatchboxTrigger Direction)
{
    /// <summary>A one-line message, e.g. "Alice entered Zone 3".</summary>
    public string Message =>
        $"{(string.IsNullOrWhiteSpace(EntityName) ? EntityId : EntityName)} {(Direction == WatchboxTrigger.Leave ? "left" : "entered")} {(string.IsNullOrWhiteSpace(WatchboxName) ? "a watched area" : WatchboxName)}";
}

/// <summary>
/// Evaluates watchboxes tick to tick. The caller supplies, each tick, which entity ids are currently inside each
/// enabled watchbox's area (containment is <see cref="Geo.PointInPolygon(System.Collections.Generic.IReadOnlyList{ValueTuple{double, double}}, Sacc.Core.Model.Vec3)"/>);
/// the engine diffs that against the previous tick and emits the enter/leave <see cref="WatchboxAlert"/>s each
/// rule's <see cref="Watchbox.Trigger"/> asks for. The first time a watchbox is seen it seeds its baseline
/// silently — so arming a rule over players already standing inside doesn't fire a spurious "entered". Disabling
/// or removing a rule forgets its state, so re-arming reseeds silently too. Pure and clock-free (the caller owns
/// the tick cadence), so it is fully unit-testable.
/// </summary>
public sealed class WatchboxEngine
{
    private static readonly IReadOnlySet<string> Empty = new HashSet<string>();
    private readonly Dictionary<string, HashSet<string>> _inside = new(StringComparer.Ordinal);

    /// <summary>
    /// Diff this tick's membership against the last and return the alerts. <paramref name="insideNow"/> maps a
    /// watchbox id to the entity ids inside its area right now; a missing entry means "none inside".
    /// <paramref name="names"/> optionally maps entity id → display name for the messages.
    /// </summary>
    public IReadOnlyList<WatchboxAlert> Evaluate(
        IReadOnlyList<Watchbox> boxes,
        IReadOnlyDictionary<string, IReadOnlySet<string>> insideNow,
        IReadOnlyDictionary<string, string>? names = null)
    {
        var alerts = new List<WatchboxAlert>();
        var live = new HashSet<string>(StringComparer.Ordinal);

        foreach (var box in boxes)
        {
            if (!box.Enabled) continue;
            live.Add(box.Id);
            var now = insideNow.TryGetValue(box.Id, out var s) ? s : Empty;

            if (!_inside.TryGetValue(box.Id, out var prev))
            {
                _inside[box.Id] = new HashSet<string>(now, StringComparer.Ordinal);   // baseline, no alerts
                continue;
            }

            if (box.Trigger is WatchboxTrigger.Enter or WatchboxTrigger.Both)
                foreach (var id in now)
                    if (!prev.Contains(id)) alerts.Add(Make(box, id, WatchboxTrigger.Enter, names));

            if (box.Trigger is WatchboxTrigger.Leave or WatchboxTrigger.Both)
                foreach (var id in prev)
                    if (!now.Contains(id)) alerts.Add(Make(box, id, WatchboxTrigger.Leave, names));

            _inside[box.Id] = new HashSet<string>(now, StringComparer.Ordinal);
        }

        // Forget disabled or deleted boxes so re-arming them seeds a fresh silent baseline.
        foreach (var gone in _inside.Keys.Where(k => !live.Contains(k)).ToList())
            _inside.Remove(gone);

        return alerts;
    }

    private static WatchboxAlert Make(Watchbox box, string entityId, WatchboxTrigger dir, IReadOnlyDictionary<string, string>? names)
    {
        var name = names != null && names.TryGetValue(entityId, out var n) ? n : entityId;
        return new WatchboxAlert(box.Id, box.Name, entityId, name, dir);
    }
}
