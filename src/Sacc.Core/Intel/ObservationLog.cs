namespace Sacc.Core.Intel;

/// <summary>
/// SACC's collection historian: an append-only log of <see cref="Observation"/>s — the generalization of the
/// old <c>tracks.csv</c>, now covering every <see cref="EntityKind"/>, not just player positions. Pure and
/// in-memory (persistence is layered on separately), it is the substrate for the temporal model and the
/// collection analytics. Edition scopes what gets fed in (PNUT: own position + readable broadcasts;
/// SACC: every read), not this class — it stores whatever observations it is given.
/// </summary>
public sealed class ObservationLog
{
    private readonly List<Observation> _items = new();

    public int Count => _items.Count;

    /// <summary>Every observation, in the order recorded.</summary>
    public IReadOnlyList<Observation> All => _items;

    /// <summary>
    /// Raised after one or more observations are appended, with just the new batch, so a persister can write
    /// them through (and the UI can react) without re-scanning the log. Not raised by <see cref="Clear"/> or by
    /// a zero-length <see cref="AddRange"/>.
    /// </summary>
    public event Action<IReadOnlyList<Observation>>? Appended;

    public void Add(Observation o)
    {
        _items.Add(o);
        Appended?.Invoke(new[] { o });
    }

    public void AddRange(IEnumerable<Observation> observations)
    {
        var batch = observations as IReadOnlyList<Observation> ?? observations.ToList();
        if (batch.Count == 0) return;
        _items.AddRange(batch);
        Appended?.Invoke(batch);
    }

    public void Clear() => _items.Clear();

    /// <summary>Every observation of one entity (kind + id), oldest first — its track through time.</summary>
    public IReadOnlyList<Observation> ForEntity(EntityKind kind, string id)
    {
        var key = $"{kind}:{id}";
        return _items.Where(o => o.EntityKey == key).OrderBy(o => o.Time).ToList();
    }

    /// <summary>All observations of a given kind, oldest first.</summary>
    public IReadOnlyList<Observation> OfKind(EntityKind kind) =>
        _items.Where(o => o.Kind == kind).OrderBy(o => o.Time).ToList();

    /// <summary>Observations whose time falls within [<paramref name="from"/>, <paramref name="to"/>] inclusive, oldest first.</summary>
    public IReadOnlyList<Observation> Between(DateTime from, DateTime to) =>
        _items.Where(o => o.Time >= from && o.Time <= to).OrderBy(o => o.Time).ToList();

    /// <summary>
    /// The most recent observation of each distinct entity, optionally <b>as of</b> a point in time
    /// (observations after <paramref name="asOf"/> are ignored). This is the "what did we last know, and
    /// when" snapshot the live map and the fresh-vs-historic / time-slider views read. Later time wins;
    /// an equal time breaks the tie toward the more recently recorded observation.
    /// </summary>
    public IReadOnlyList<Observation> LatestPerEntity(DateTime? asOf = null)
    {
        var cut = asOf ?? DateTime.MaxValue;
        var latest = new Dictionary<string, (Observation Obs, int Index)>(StringComparer.Ordinal);
        for (var i = 0; i < _items.Count; i++)
        {
            var o = _items[i];
            if (o.Time > cut) continue;
            if (!latest.TryGetValue(o.EntityKey, out var cur)
                || o.Time > cur.Obs.Time
                || (o.Time == cur.Obs.Time && i > cur.Index))
            {
                latest[o.EntityKey] = (o, i);
            }
        }
        return latest.Values.Select(v => v.Obs).ToList();
    }
}
