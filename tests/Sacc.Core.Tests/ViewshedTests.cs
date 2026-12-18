using System;
using System.Linq;
using Sacc.Core.Intel;
using Xunit;

namespace Sacc.Core.Tests;

public class ViewshedTests
{
    private const double Step = 100;

    // Flat ground at sea level.
    private static readonly Func<double, double, double?> Flat = (_, _) => 0.0;

    private static ViewshedResult Sweep(Func<double, double, double?> ground, double radius = 1000,
        int rays = 8, double obsH = 180, double tgtH = 0, double earthR = 0) =>
        Viewshed.Compute(0, 0, obsH, ground, radius, rays, Step, tgtH, earthR);

    [Fact]
    public void FlatGroundIsVisibleAllAround()
    {
        var r = Sweep(Flat, radius: 1000, rays: 8);
        Assert.False(r.IsEmpty);
        Assert.Equal(8, r.Rays.Count);
        foreach (var ray in r.Rays)
        {
            var span = Assert.Single(ray.Spans);
            Assert.Equal(0, span.FromCm, 0.001);
            Assert.Equal(1000, span.ToCm, 0.001);
        }
    }

    [Fact]
    public void DegenerateRequestsAreEmpty()
    {
        Assert.True(Viewshed.Compute(0, 0, 180, Flat, 0, 8, Step).IsEmpty);      // no radius
        Assert.True(Viewshed.Compute(0, 0, 180, Flat, 1000, 0, Step).IsEmpty);   // no rays
        Assert.True(Viewshed.Compute(0, 0, 180, Flat, 1000, 8, 0).IsEmpty);      // no step
    }

    [Fact]
    public void NoGroundUnderObserverIsEmpty()
    {
        Assert.True(Sweep((_, _) => null).IsEmpty);
    }

    [Fact]
    public void RayEndsWhereTheGridDoes()
    {
        // Ground only within 500 cm of the origin; beyond that the ray falls off the grid.
        Func<double, double, double?> disc = (x, y) => Math.Sqrt(x * x + y * y) <= 500 ? 0.0 : (double?)null;
        var r = Sweep(disc, radius: 1000, rays: 4);
        foreach (var ray in r.Rays)
        {
            var span = Assert.Single(ray.Spans);
            Assert.True(span.ToCm <= 600, $"ray reached {span.ToCm}");   // stops near the 500 cm edge
        }
    }

    [Fact]
    public void AWallCastsAShadow()
    {
        // A tall wall on the +X axis between 400 and 500 cm; eyes at ground height can't see past it along +X.
        Func<double, double, double?> wall = (x, y) => x is >= 400 and < 600 && Math.Abs(y) < 50 ? 100000.0 : 0.0;
        var r = Sweep(wall, radius: 1000, rays: 8, obsH: 10);

        // The +X ray (bearing 0) is cut short at the wall.
        var east = r.Rays[0];
        Assert.Equal(0, east.Bearing, 0.001);
        Assert.True(east.Spans.Sum(s => s.ToCm - s.FromCm) < 600, "east ray should be shadowed past the wall");

        // A ray not aimed at the wall still sees the full radius.
        var north = r.Rays[2];   // bearing π/2
        Assert.Equal(1000, north.Spans.Single().ToCm, 0.001);
    }

    [Fact]
    public void AFarHilltopReappearsPastARidge()
    {
        // Along +X: flat, then a low ridge, then flat, then a hilltop taller than the ridge.
        // The ridge shadows the dip behind it, but the hilltop pokes back above the sight line → two spans.
        Func<double, double, double?> profile = (x, y) =>
        {
            if (Math.Abs(y) > 50) return 0.0;                // only shape the +X corridor
            if (x is >= 200 and < 300) return 300.0;         // ridge at ~250 cm
            if (x is >= 700 and < 800) return 5000.0;        // tall hilltop
            return 0.0;
        };
        var r = Viewshed.Compute(0, 0, 50, profile, 1000, 8, Step, targetHeightCm: 0);
        var east = r.Rays[0];
        Assert.True(east.Spans.Count >= 2, $"expected a re-emergent far span, got {east.Spans.Count}");
        // The last span covers the hilltop.
        Assert.InRange(east.Spans[^1].ToCm, 700, 1000);
    }

    [Fact]
    public void TargetHeightWidensWhatIsVisible()
    {
        // A gentle rise along +X that hides the ground just behind its crest.
        Func<double, double, double?> slope = (x, y) =>
        {
            if (Math.Abs(y) > 50) return 0.0;
            if (x is >= 300 and < 400) return 200.0;   // a 2 m hump
            return 0.0;
        };
        var ground = Viewshed.Compute(0, 0, 50, slope, 1000, 8, Step, targetHeightCm: 0).Rays[0];
        var tall = Viewshed.Compute(0, 0, 50, slope, 1000, 8, Step, targetHeightCm: 300).Rays[0];

        // A 3 m-tall target behind the hump is seen over more of the ray than bare ground.
        Assert.True(tall.Spans.Sum(s => s.ToCm - s.FromCm) >= ground.Spans.Sum(s => s.ToCm - s.FromCm));
    }

    [Fact]
    public void BearingsAreEvenlySpacedFromZero()
    {
        var r = Sweep(Flat, rays: 4);
        Assert.Equal(0, r.Rays[0].Bearing, 1e-9);
        Assert.Equal(Math.PI / 2, r.Rays[1].Bearing, 1e-9);
        Assert.Equal(Math.PI, r.Rays[2].Bearing, 1e-9);
        Assert.Equal(3 * Math.PI / 2, r.Rays[3].Bearing, 1e-9);
    }

    [Fact]
    public void RadiusAndObserverArePreserved()
    {
        var r = Viewshed.Compute(1234, 5678, 180, Flat, 2500, 16, Step);
        Assert.Equal(1234, r.ObserverX);
        Assert.Equal(5678, r.ObserverY);
        Assert.Equal(2500, r.RadiusCm);
        Assert.Equal(16, r.RayCount);
    }
}
