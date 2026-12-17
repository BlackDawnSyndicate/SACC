using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using Sacc.App.Infrastructure;
using Sacc.Core.Intel;

namespace Sacc.App.ViewModels;

/// <summary>
/// Phase E, slice E2 — collection analytics: association / link analysis over the observation log. SACC records
/// every player read as a passive sensor; this asks "who is seen near whom?" — grouping sightings into time
/// snapshots and scoring the pairs that keep turning up close together. The pure co-location maths lives in
/// <see cref="Association"/>; this only chooses the observations, scopes to the selected player (or everyone),
/// and exposes the strongest links to the Intel panel. Gated by a toggle because it scans history on each read.
/// </summary>
public sealed partial class MainViewModel
{
    private const double AssociationRangeCm = 5000;                        // seen within ~50 m = together
    private static readonly TimeSpan AssociationBucket = TimeSpan.FromMinutes(2); // reads this close = one snapshot
    private const int MaxAssociations = 50;

    private ICommand? _clearAssociationsScope;

    /// <summary>The strongest co-location links, strongest first — for the selected player, or everyone.</summary>
    public ObservableCollection<AssociationEdgeVM> Associations { get; } = new();

    public bool HasAssociations => Associations.Count > 0;

    public string AssociationsLabel => $"Associations ({Associations.Count})";

    /// <summary>What the current link list covers, for the UI.</summary>
    public string AssociationsScopeLabel => SelectedPlayer is { } p
        ? $"Seen near {(string.IsNullOrWhiteSpace(p.Nickname) ? p.SteamId : p.Nickname)}"
        : "Players seen near each other";

    /// <summary>Intel panel: run co-location / link analysis. Persisted.</summary>
    public bool ShowAssociations
    {
        get => Settings.ShowAssociations;
        set
        {
            if (value == Settings.ShowAssociations) return;
            Settings.ShowAssociations = value;
            Raise();
            Save();
            RecomputeAssociations();
        }
    }

    /// <summary>Clears the selected player so the link list widens back to everyone.</summary>
    public ICommand ClearAssociationsScopeCommand => _clearAssociationsScope ??=
        new RelayCommand(() => SelectedPlayer = null, () => SelectedPlayer != null);

    private void InitAssociations()
    {
        // A fresh read adds observations; refresh the graph so links track the latest reads.
        _observations.Appended += _ => { if (Settings.ShowAssociations) RecomputeAssociations(); };
        if (Settings.ShowAssociations) RecomputeAssociations();
    }

    /// <summary>Rebuild the link list for the current scope, newest reads included.</summary>
    private void RecomputeAssociations()
    {
        Associations.Clear();

        if (Settings.ShowAssociations)
        {
            var graph = Association.Build(_observations.OfKind(EntityKind.Player), AssociationRangeCm, AssociationBucket);
            var focus = SelectedPlayer is { SteamId.Length: > 0 } p ? p.SteamId : null;
            IReadOnlyList<AssociationEdge> edges = focus is null ? graph.Edges : graph.For(focus);
            foreach (var e in edges.Take(MaxAssociations))
                Associations.Add(new AssociationEdgeVM(e, focus));
        }

        Raise(nameof(HasAssociations));
        Raise(nameof(AssociationsLabel));
        Raise(nameof(AssociationsScopeLabel));
    }
}

/// <summary>View-model for one association edge, optionally focused on one player so the "other" party leads.</summary>
public sealed class AssociationEdgeVM
{
    public AssociationEdgeVM(AssociationEdge model, string? focusId)
    {
        Model = model;
        _focusId = focusId;
    }

    private readonly string? _focusId;

    public AssociationEdge Model { get; }

    /// <summary>When a player is in focus, name the other party; otherwise both names joined.</summary>
    public string Title
    {
        get
        {
            if (_focusId == Model.AId) return NameB;
            if (_focusId == Model.BId) return NameA;
            return $"{NameA} ↔ {NameB}";
        }
    }

    public string Detail => $"near in {Model.Encounters} of {Model.CoPresent} reads · {Model.Score:P0}";

    private string NameA => string.IsNullOrWhiteSpace(Model.AName) ? Model.AId : Model.AName;
    private string NameB => string.IsNullOrWhiteSpace(Model.BName) ? Model.BId : Model.BName;
}
