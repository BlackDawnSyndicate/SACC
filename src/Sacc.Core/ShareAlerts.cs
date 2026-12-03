namespace Sacc.Core;

/// <summary>A noteworthy change in the shared-locations picture, worth a gentle chime.</summary>
public enum ShareAlert
{
    /// <summary>A friend's tracking pin just came online (started broadcasting, or returned after going quiet).</summary>
    FriendOnline,
    /// <summary>A friend's tracking pin just went offline (stopped, closed, or timed out).</summary>
    FriendOffline,
    /// <summary>A friend's marker was just flagged as a suspected imposter (a new identity conflict).</summary>
    Imposter,
    /// <summary>A friend just raised a MAYDAY status.</summary>
    Mayday,
    /// <summary>A friend just raised a "need a ride" status.</summary>
    NeedRide,
}

/// <summary>
/// Turns each poll of friends into alert chimes, on transitions only (so a steady picture is silent). It owns the
/// online / imposter / mayday / need-a-ride edges; departures (<see cref="ShareAlert.FriendOffline"/>) come from
/// <see cref="DepartureTracker"/>, which already dedupes the live → gone edge, and are raised alongside it — this
/// tracker does not re-derive them. The first <see cref="Update"/> only primes state (no burst of chimes on startup);
/// a friend who disappears is forgotten, so a later return chimes again. Pure and stateful, so the edge logic is
/// unit-tested; feed it the live friends (self excluded) and the ids currently flagged suspicious each tick.
/// </summary>
public sealed class ShareAlertTracker
{
    private readonly HashSet<string> _online = new(StringComparer.Ordinal);
    private readonly HashSet<string> _suspect = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ShareStatusTag> _tag = new(StringComparer.Ordinal);
    private bool _primed;

    /// <summary>Feed the current friends and the set of suspicious ids; returns the alerts to chime now.</summary>
    public IReadOnlyList<ShareAlert> Update(IReadOnlyList<SharedLocation> friends, ISet<string> suspectIds)
    {
        var alerts = new List<ShareAlert>();
        var live = new HashSet<string>(StringComparer.Ordinal);

        foreach (var f in friends)
        {
            if (f.Depart != DepartReason.None) continue;   // a final "stopped/closed" broadcast isn't a live pin
            if (!live.Add(f.Id)) continue;                 // one entry per id

            if (_online.Add(f.Id) && _primed) alerts.Add(ShareAlert.FriendOnline);

            var suspect = suspectIds.Contains(f.Id);
            if (suspect && _suspect.Add(f.Id) && _primed) alerts.Add(ShareAlert.Imposter);
            if (!suspect) _suspect.Remove(f.Id);           // cleared → re-arm so a later re-flag chimes again

            _tag.TryGetValue(f.Id, out var prev);
            if (_primed && f.Tag != prev)
            {
                if (f.Tag == ShareStatusTag.Mayday) alerts.Add(ShareAlert.Mayday);
                else if (f.Tag == ShareStatusTag.NeedRide) alerts.Add(ShareAlert.NeedRide);
            }
            _tag[f.Id] = f.Tag;
        }

        // Forget friends no longer live, so a return re-chimes online and re-fires their tag.
        _online.IntersectWith(live);
        _suspect.IntersectWith(live);
        foreach (var id in _tag.Keys.Where(id => !live.Contains(id)).ToList()) _tag.Remove(id);

        _primed = true;
        return alerts;
    }
}
