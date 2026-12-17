using System;
using System.Collections.Generic;
using System.Linq;
using Sacc.Core.Intel;
using Sacc.Core.Model;
using Xunit;

namespace Sacc.Core.Tests;

public class AssociationTests
{
    private static readonly DateTime T0 = new(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Bucket = TimeSpan.FromMinutes(2);
    private const double Range = 5000; // 50 m

    private static Observation P(string id, double x, double y, DateTime t, string? name = null) =>
        new(EntityKind.Player, id, t, new Vec3(x, y, 0), name);

    [Fact]
    public void EmptyInputIsEmpty() =>
        Assert.True(Association.Build(Array.Empty<Observation>(), Range, Bucket).IsEmpty);

    [Fact]
    public void NonPositiveRangeIsEmpty() =>
        Assert.True(Association.Build(new[] { P("a", 0, 0, T0), P("b", 10, 10, T0) }, 0, Bucket).IsEmpty);

    [Fact]
    public void NonPositiveBucketIsEmpty() =>
        Assert.True(Association.Build(new[] { P("a", 0, 0, T0), P("b", 10, 10, T0) }, Range, TimeSpan.Zero).IsEmpty);

    [Fact]
    public void ConsistentlyNearPairScoresOne()
    {
        // Three reads, 10 minutes apart; a and b always within 50 m.
        var obs = new List<Observation>();
        for (var i = 0; i < 3; i++)
        {
            var t = T0.AddMinutes(10 * i);
            obs.Add(P("a", 0, 0, t));
            obs.Add(P("b", 1000, 0, t)); // 10 m apart
        }
        var r = Association.Build(obs, Range, Bucket);
        var e = Assert.Single(r.Edges);
        Assert.Equal("a", e.AId);
        Assert.Equal("b", e.BId);
        Assert.Equal(3, e.Encounters);
        Assert.Equal(3, e.CoPresent);
        Assert.Equal(1.0, e.Score);
    }

    [Fact]
    public void CoPresentButAlwaysFarYieldsNoEdge()
    {
        var obs = new List<Observation>();
        for (var i = 0; i < 3; i++)
        {
            var t = T0.AddMinutes(10 * i);
            obs.Add(P("a", 0, 0, t));
            obs.Add(P("b", 100000, 0, t)); // 1 km apart — never near
        }
        Assert.True(Association.Build(obs, Range, Bucket).IsEmpty);
    }

    [Fact]
    public void PartialColocationGivesFractionalScore()
    {
        // 4 snapshots: near in 3, far in 1.
        var obs = new List<Observation>();
        for (var i = 0; i < 4; i++)
        {
            var t = T0.AddMinutes(10 * i);
            obs.Add(P("a", 0, 0, t));
            obs.Add(P("b", i == 3 ? 100000 : 500, 0, t));
        }
        var e = Assert.Single(Association.Build(obs, Range, Bucket).Edges);
        Assert.Equal(3, e.Encounters);
        Assert.Equal(4, e.CoPresent);
        Assert.Equal(0.75, e.Score);
    }

    [Fact]
    public void SightingsInDifferentBucketsAreNotSimultaneous()
    {
        // a and b each seen once, but 10 minutes apart — never in the same snapshot.
        var obs = new[] { P("a", 0, 0, T0), P("b", 500, 0, T0.AddMinutes(10)) };
        Assert.True(Association.Build(obs, Range, Bucket).IsEmpty);
    }

    [Fact]
    public void ObservationsWithinBucketCountAsOneSnapshot()
    {
        // Two observations of each player seconds apart (same bucket) must not double-count.
        var obs = new[]
        {
            P("a", 0, 0, T0), P("a", 0, 0, T0.AddSeconds(5)),
            P("b", 500, 0, T0), P("b", 500, 0, T0.AddSeconds(5)),
        };
        var e = Assert.Single(Association.Build(obs, Range, Bucket).Edges);
        Assert.Equal(1, e.Encounters);
        Assert.Equal(1, e.CoPresent);
    }

    [Fact]
    public void NonPlayerObservationsAreIgnored()
    {
        var obs = new[]
        {
            P("a", 0, 0, T0),
            new Observation(EntityKind.Vehicle, "v", T0, new Vec3(500, 0, 0)),
        };
        Assert.True(Association.Build(obs, Range, Bucket).IsEmpty);
    }

    [Fact]
    public void ObservationsWithoutPositionAreIgnored()
    {
        var obs = new[]
        {
            P("a", 0, 0, T0),
            new Observation(EntityKind.Player, "b", T0, null),
        };
        Assert.True(Association.Build(obs, Range, Bucket).IsEmpty);
    }

    [Fact]
    public void WindowBoundsFilterObservations()
    {
        var obs = new[]
        {
            P("a", 0, 0, T0), P("b", 500, 0, T0),                           // inside
            P("a", 0, 0, T0.AddDays(2)), P("b", 500, 0, T0.AddDays(2)),      // after 'to'
        };
        var e = Assert.Single(Association.Build(obs, Range, Bucket, T0.AddMinutes(-1), T0.AddMinutes(1)).Edges);
        Assert.Equal(1, e.Encounters);
        Assert.Equal(1, e.CoPresent);
    }

    [Fact]
    public void PairIsCanonicalRegardlessOfOrderAndUsesLatestName()
    {
        // Feed b before a, and give stale then fresh names; expect A<B ordering and the latest names.
        var obs = new[]
        {
            P("b", 500, 0, T0, "OldBob"),
            P("a", 0, 0, T0, "OldAnn"),
            P("b", 500, 0, T0.AddMinutes(10), "Bob"),
            P("a", 0, 0, T0.AddMinutes(10), "Ann"),
        };
        var e = Assert.Single(Association.Build(obs, Range, Bucket).Edges);
        Assert.Equal("a", e.AId);
        Assert.Equal("Ann", e.AName);
        Assert.Equal("b", e.BId);
        Assert.Equal("Bob", e.BName);
    }

    [Fact]
    public void ThreeNearPlayersGiveThreeEdgesSortedByStrength()
    {
        var obs = new List<Observation>();
        // a&b together in 3 snapshots; c joins them in only 1.
        for (var i = 0; i < 3; i++)
        {
            var t = T0.AddMinutes(10 * i);
            obs.Add(P("a", 0, 0, t));
            obs.Add(P("b", 500, 0, t));
            if (i == 0) obs.Add(P("c", 1000, 0, t));
        }
        var r = Association.Build(obs, Range, Bucket);
        Assert.Equal(3, r.Edges.Count);
        // Strongest first: a-b (3 encounters) before the two c pairs (1 each).
        Assert.Equal(3, r.Edges[0].Encounters);
        Assert.Contains("c", new[] { r.Edges[1].AId, r.Edges[1].BId });

        var forC = r.For("c");
        Assert.Equal(2, forC.Count);
        Assert.All(forC, e => Assert.True(e.AId == "c" || e.BId == "c"));
    }
}
