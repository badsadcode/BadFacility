using System.Numerics;
using System.Text.Json.Nodes;
using Xunit;

namespace BadFacility.Core.Tests;

/// <summary>The finished rooms of a station on the sea bed: the model, walking through it, and the files.</summary>
public class SunkenInsideTests
{
    private static readonly Recipe Start = new() { Site = "sunken", Seed = 3 };
    private static readonly Lazy<Facility> One = new(() => Facility.Generate(Start));

    [Theory]
    [InlineData("small", 2, "pool", 0.4f)]
    [InlineData("medium", 1, "pool", 0)]
    [InlineData("large", 3, "collar", 0.6f)]
    public void EveryKindCanBeWalked(string size, int depth, string dock, float water)
    {
        for (ulong seed = 1; seed <= 2; seed++)
        {
            var f = Facility.Generate(Start with { Seed = seed, Size = size, Depth = depth, Dock = dock, Water = water });
            Assert.All(f.Checks, c => Assert.True(c.Passed, $"seed {seed}, {c.Rule}: {c.Detail}"));
            Assert.Contains(f.Checks, c => c.Id == "walked");
        }
    }

    [Fact]
    public void PressureDoorsTurnAndOrdinaryOnesSlide()
    {
        var f = One.Value;
        foreach (var w in f.Plan.Ways.Where(w => w.Kind == WayKind.Bulkhead))
            Assert.Contains(f.Parts, p => p.Move is { Turns: true } m && m.Works == w.Id);
        Assert.Contains(f.Parts, p => p.Move is { Turns: false });
    }

    [Fact]
    public void ThePumpLowersTheWater()
    {
        var f = One.Value;
        var visit = new Visit(f, power: true, running: true);
        var section = f.Plan.Sea!.Order.First(s => s.Water is not null);
        Assert.Equal(section.Water, visit.LevelOf(section));
        var pump = section.Pump!;
        visit.Put(pump.At with { Y = pump.At.Y - 1.3f } + Compass.Vector(pump.Facing) * 0.7f);
        Assert.Equal("start the pump", visit.Offer());
        visit.Use();
        Assert.True(visit.Pumping(section));
        for (int i = 0; i < 30 * 25; i++) visit.Step(default, 1 / 30f);
        Assert.Null(visit.LevelOf(section));
    }

    [Fact]
    public void OneStepsOutOfTheBoatOntoDryFloor()
    {
        foreach (var dock in Recipe.Docks)
        {
            var plan = Planner.Make(Start with { Dock = dock });
            var (at, _) = Sea.Arrival(plan);
            Assert.True(plan.Sea!.Dock.Room.Holds(new Vector2(at.X, at.Z)));
            Assert.Equal(plan.Sea.Dock.Room.Floor, at.Y);
            Assert.False(dock == "pool" && plan.Sea.Dock.Opening.Holds(new Vector2(at.X, at.Z)));
        }
    }

    [Fact]
    public void TheFilesHaveTheDockAndNoWater()
    {
        string folder = Directory.CreateTempSubdirectory("badfacility").FullName;
        try
        {
            Exporter.Save(One.Value, folder);
            byte[] glb = File.ReadAllBytes(Directory.GetFiles(folder, "*.glb").MinBy(f => f.Length)!);
            var model = JsonNode.Parse(glb.AsSpan(20, BitConverter.ToInt32(glb, 12)))!;
            var nodes = model["nodes"]!.AsArray();
            Assert.Single(nodes, n => (string?)n!["name"] == "Dock");
            // The game draws the water, so these nodes only say where it stands.
            var water = nodes.Where(n => ((string?)n!["name"])?.StartsWith("Water_") == true).ToList();
            Assert.Equal(One.Value.Plan.Sea!.Sections.Count(s => s.Water is not null), water.Count);
            Assert.All(water, n => Assert.Null(n!["mesh"]));
            Assert.Equal(One.Value.Plan.Sea.Hides.Count, nodes.Count(n => ((string?)n!["name"])?.StartsWith("Hide_") == true));
            var about = JsonNode.Parse(File.ReadAllText(Directory.GetFiles(folder, "*.facility.json").Single()))!;
            Assert.True((bool)about["model"]!);
        }
        finally { Directory.Delete(folder, true); }
    }
}
