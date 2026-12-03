using Sacc.Core.Model;

namespace Sacc.Core.Intel;

/// <summary>The kind of battlefield object an <see cref="Observation"/> describes.</summary>
/// <remarks>
/// These generalize the existing records: <see cref="Player"/> ≈ PlayerRecord, <see cref="Vehicle"/> ≈
/// VehicleRecord, <see cref="Flag"/> ≈ FlagRecord, <see cref="SharedPing"/> ≈ a PNUT SharedLocation, and
/// <see cref="Marker"/> ≈ a user bookmark/annotation. One unified kind set lets every layer, filter and
/// analytic treat them uniformly.
/// </remarks>
public enum EntityKind { Player, Vehicle, Flag, SharedPing, Marker }

/// <summary>
/// One time-stamped sighting of an entity, tagged with the feed that produced it — the atom SACC records
/// as a sensor and stores in the <see cref="ObservationLog"/>. Immutable. <see cref="Time"/> is UTC.
/// </summary>
/// <param name="Kind">What kind of thing was seen.</param>
/// <param name="Id">The entity's stable id within its kind (SteamID64 for players, vehicle id, flag id, …).</param>
/// <param name="Time">When it was seen (UTC).</param>
/// <param name="Position">Where it was, in world centimetres, if known.</param>
/// <param name="Name">A display name at the time of sighting, if known.</param>
/// <param name="Source">The <see cref="IFeed.Id"/> that produced this observation (provenance).</param>
/// <param name="Attributes">Optional extra facts captured at sighting (fame, gold, owner, …).</param>
public sealed record Observation(
    EntityKind Kind,
    string Id,
    DateTime Time,
    Vec3? Position = null,
    string? Name = null,
    string Source = "",
    IReadOnlyDictionary<string, string>? Attributes = null)
{
    /// <summary>Stable key grouping every observation of the same real-world entity: kind + id.</summary>
    public string EntityKey => $"{Kind}:{Id}";
}
