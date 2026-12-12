using Sacc.Core;

namespace Sacc.App.ViewModels;

/// <summary>
/// Phase D targeting: spatial selection over the areas you've drawn. For each area annotation it counts the
/// online players standing inside it (shown as a badge in the Annotate list), and when an area is selected it
/// spotlights that area's occupants on the map (a ring around each). Pure containment comes from
/// <see cref="Geo.PointInPolygon(System.Collections.Generic.IReadOnlyList{ValueTuple{double, double}}, Sacc.Core.Model.Vec3)"/>;
/// this class only gathers the online set and drives the view. Occupancy reflects the live reads, not the
/// historic time-slider snapshot.
/// </summary>
public sealed partial class MainViewModel
{
    private IReadOnlySet<string>? _spotlightPlayerIds;

    /// <summary>SteamIDs of the online players inside the selected area — the map rings them. Null = no spotlight.</summary>
    public IReadOnlySet<string>? SpotlightPlayerIds => _spotlightPlayerIds;

    /// <summary>
    /// Recompute per-area occupancy and the selected area's spotlight set. Cheap (areas × online players
    /// point-in-polygon); called whenever the players or the annotation shapes or the selection change.
    /// </summary>
    private void RecomputeAreaTargeting()
    {
        if (Annotations.Count == 0)
        {
            if (_spotlightPlayerIds != null) { _spotlightPlayerIds = null; Raise(nameof(SpotlightPlayerIds)); MapChanged?.Invoke(); }
            return;
        }

        // The "who's here now" set: online players (in the last read) that carry a position.
        var online = Players
            .Where(p => p.Location is not null && _profile.PlayersListedAt is { } at && p.LastSeen >= at)
            .ToList();

        foreach (var vm in Annotations)
        {
            if (!vm.IsArea || vm.Model.Points.Count < 3) { vm.Occupancy = 0; continue; }
            var poly = vm.Model.Points;
            var n = 0;
            foreach (var p in online)
                if (Geo.PointInPolygon(poly, p.Location!.Value)) n++;
            vm.Occupancy = n;
        }

        IReadOnlySet<string>? spot = null;
        if (_selectedAnnotation is { IsArea: true } sel && sel.Model.Points.Count >= 3)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in online)
                if (p.SteamId.Length > 0 && Geo.PointInPolygon(sel.Model.Points, p.Location!.Value)) ids.Add(p.SteamId);
            spot = ids;
        }

        if (!SpotlightEquals(_spotlightPlayerIds, spot))
        {
            _spotlightPlayerIds = spot;
            Raise(nameof(SpotlightPlayerIds));
            MapChanged?.Invoke();
        }
    }

    private static bool SpotlightEquals(IReadOnlySet<string>? a, IReadOnlySet<string>? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null) return false;
        if (a.Count != b.Count) return false;
        foreach (var s in a) if (!b.Contains(s)) return false;
        return true;
    }
}
