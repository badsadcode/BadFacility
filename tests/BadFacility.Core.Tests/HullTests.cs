using System.Numerics;
using System.Text.Json.Nodes;
using BadFacility.Core;
using Xunit;

namespace BadFacility.Core.Tests;

/// <summary>The outside of a sunken station: closed concrete, free water for the boat, and divers who go out and come back.</summary>
public class HullTests
{
    private static readonly Lazy<Facility> Pool = new(() => Facility.Generate(new() { Site = "sunken", Seed = 3 }));
    private static readonly Lazy<Facility> Collar = new(() => Facility.Generate(new() { Site = "sunken", Seed = 11, Dock = "collar", Size = "medium" }));

    [Fact]
    public void TheConcretePassesItsProof()
    {
        foreach (var f in new[] { Pool.Value, Collar.Value })
        {
            var checks = HullProof.Run(f);
            Assert.Equal(6, checks.Count);
            Assert.All(checks, c => Assert.True(c.Passed, $"{c.Rule}: {c.Detail}"));
        }
    }

    [Fact]
    public void AStationInTheGroundHasNoHull()
    {
        var f = Facility.Generate(new() { Seed = 7, Size = "small", Depth = 1 });
        Assert.Null(f.Hull);
        Assert.DoesNotContain(f.Parts, p => p.Name.StartsWith("hull_"));
    }

    [Fact]
    public void AMissingWallIsNoticed()
    {
        var f = Facility.Generate(new() { Site = "sunken", Seed = 3 });
        var gone = f.Parts.Where(p => p.Name.StartsWith("hull_block_")).MaxBy(p => p.Solid.Count)!;
        gone.Solid.Points.Clear();
        Assert.False(HullProof.Run(f).First(c => c.Id == "hull_closed").Passed);
    }

    [Fact]
    public void AWallInFrontOfTheBoatIsNoticed()
    {
        var f = Facility.Generate(new() { Site = "sunken", Seed = 3 });
        var sea = f.Plan.Sea!;
        f.Parts.First(p => p.Name.StartsWith("hull_")).Solid.Box(Area.Around(sea.Lane().Middle, 1, 1), 0, sea.Dock.At.Y + 1);
        Assert.False(HullProof.Run(f).First(c => c.Id == "hull_boat").Passed);
    }

    [Fact]
    public void NobodyWalksOnTheRoofs()
    {
        var map = Pool.Value.Map;
        Assert.All(map.All, s => Assert.True(map.At(s)!.Value.Room >= 0));
    }

    [Fact]
    public void ADiverGoesOutAndComesBack()
    {
        var f = Pool.Value;
        var visit = new Visit(f);
        var hatch = f.Plan.Ways.First(w => w.Id == "hatch_escape");
        Vector3 inside = Geo.Flat(hatch.At - Compass.Flat(hatch.Facing) * 0.8f, hatch.Bottom + 0.03f);
        visit.Put(inside);
        Assert.Equal("go out as a diver", visit.Offer());
        visit.Use();
        Assert.True(visit.Swims);
        Assert.Null(visit.Room);
        // Up, over the platform and away: water carries, and nobody falls.
        for (int i = 0; i < 60; i++) visit.Step(new Wish(default, 1), 1 / 30f);
        float high = visit.Feet.Y;
        Assert.True(high > hatch.Bottom + 2);
        for (int i = 0; i < 60; i++) visit.Step(default, 1 / 30f);
        Assert.Equal(high, visit.Feet.Y, 2);
        for (int i = 0; i < 300; i++) visit.Step(new Wish(Compass.Flat(hatch.Facing)), 1 / 30f);
        Assert.Null(visit.Offer());
        // Straight back at the building: the concrete holds.
        visit.Put(inside); visit.Use();
        for (int i = 0; i < 90; i++) visit.Step(new Wish(-Compass.Flat(hatch.Facing)), 1 / 30f);
        Assert.True(Vector2.Dot(new Vector2(visit.Feet.X, visit.Feet.Z) - hatch.At, Compass.Flat(hatch.Facing)) > -0.1f); // in the recess of the hatch at most
        Assert.Equal("go in through the hatch", visit.Offer());
        visit.Use();
        Assert.False(visit.Swims);
        Assert.Equal(f.Plan.Sea!.Escape, visit.Room);
    }

    [Fact]
    public void ThroughThePoolOneGetsIntoTheSea()
    {
        var f = Pool.Value;
        var visit = new Visit(f);
        var dock = f.Plan.Sea!.Dock;
        // Beside the boat, where there is a gap.
        var a = dock.Opening;
        visit.Put(new(a.X0 + 0.4f, dock.Room.Floor + 0.1f, a.Z0 + 0.4f));
        for (int i = 0; i < 60 && !visit.Swims; i++) visit.Step(default, 1 / 30f);
        Assert.True(visit.Swims);
        Assert.Equal("climb out of the pool", visit.Offer());
        visit.Use();
        Assert.Equal(dock.Room, visit.Room);
    }

    [Fact]
    public void TheFilesSayWhatStandsOutside()
    {
        string folder = Directory.CreateTempSubdirectory("badfacility").FullName;
        try
        {
            Exporter.Save(Pool.Value, folder);
            byte[] glb = File.ReadAllBytes(Directory.GetFiles(folder, "*.glb").MinBy(f => f.Length)!);
            var nodes = JsonNode.Parse(glb.AsSpan(20, BitConverter.ToInt32(glb, 12)))!["nodes"]!.AsArray().Select(n => (string?)n!["name"]).ToHashSet();
            var outside = JsonNode.Parse(File.ReadAllText(Directory.GetFiles(folder, "*.facility.json").Single()))!["outside"]!;
            Assert.Equal(Pool.Value.Hull!.Masses.Count, outside["hulls"]!.AsArray().Count);
            Assert.All(outside["hulls"]!.AsArray(), h => Assert.Contains((string?)h!["node"], nodes));
            Assert.All(outside["nodes"]!.AsArray(), n => Assert.Contains((string?)n, nodes));
        }
        finally { Directory.Delete(folder, true); }
    }
}
