using System.Numerics;
using System.Text.Json.Nodes;
using Xunit;

namespace BadFacility.Core.Tests;

/// <summary>Stations on the sea bed: what the proof promises, and that it notices when a promise is broken.</summary>
public class SunkenTests
{
    private static readonly Recipe Start = new() { Site = "sunken", Seed = 4 };
    private static Check Of(Plan plan, string id) => SunkenProof.Run(plan).First(c => c.Id == id);

    [Theory]
    [InlineData("small", 2, "pool", 0.4f)]
    [InlineData("medium", 1, "pool", 0.3f)]
    [InlineData("large", 3, "collar", 0.6f)]
    [InlineData("medium", 2, "collar", 0)]
    public void EveryKindPassesItsProof(string size, int depth, string dock, float water)
    {
        for (ulong seed = 1; seed <= 4; seed++)
        {
            var plan = Planner.Make(Start with { Seed = seed, Size = size, Depth = depth, Dock = dock, Water = water });
            Assert.All(plan.Checks, c => Assert.True(c.Passed, $"{c.Rule}: {c.Detail}"));
            Assert.Equal(dock, plan.Sea!.Dock.Kind);
            Assert.Equal(water > 0, plan.Sea.Sections.Any(s => s.Water is not null));
            Assert.Equal(plan.Rooms.Count, plan.Rooms.Select(r => r.Id).Distinct().Count());
        }
    }

    [Fact]
    public void TheSameRecipeGivesTheSameFiles()
    {
        var (a, b) = (SunkenData.Files(Planner.Make(Start)), SunkenData.Files(Planner.Make(Start)));
        Assert.Equal(a.Select(f => f.Name), b.Select(f => f.Name));
        for (int i = 0; i < a.Count; i++) Assert.Equal(a[i].Bytes, b[i].Bytes);
    }

    [Fact]
    public void AMissingPumpIsNoticed()
    {
        var plan = Planner.Make(Start);
        plan.Sea!.Sections.First(s => s.Water is not null).Pump = null;
        Assert.False(Of(plan, "pumps").Passed);
    }

    [Fact]
    public void AFloodedGeneratorIsNoticed()
    {
        var plan = Planner.Make(Start);
        var section = plan.Sea!.Of(plan.Room("generator_hall"));
        section.Water = section.Top;
        Assert.False(Of(plan, "dry_start").Passed);
    }

    [Fact]
    public void AWayAroundAnAirlockIsNoticed()
    {
        var plan = Planner.Make(Start);
        var lockRoom = plan.Sea!.Airlocks.First(a => a.Id == "airlock_dock");
        plan.Add(new Way("door_wrong", WayKind.Door, plan.Sea.Dock.Room, lockRoom.Inner.Other(lockRoom.Room), plan.Sea.Dock.Room.Middle, 0, 1.8f, 2.5f));
        Assert.False(Of(plan, "airlocks").Passed);
    }

    [Fact]
    public void AnOpenPressureDoorInTheWaterIsNoticed()
    {
        // A seed whose water stands against a pressure door.
        var plan = Enumerable.Range(1, 40).Select(s => Planner.Make(Start with { Seed = (ulong)s })).First(p => p.Ways.Any(w => w.Kind == WayKind.Bulkhead && (p.Sea!.Of(w.A).Water > w.Bottom || p.Sea.Of(w.B!).Water > w.Bottom)));
        int at = plan.Ways.FindIndex(w => w.Kind == WayKind.Bulkhead && (plan.Sea!.Of(w.A).Water > w.Bottom || plan.Sea.Of(w.B!).Water > w.Bottom));
        plan.Ways[at] = plan.Ways[at] with { State = "open" };
        Assert.False(Of(plan, "airlocks").Passed);
    }

    [Fact]
    public void AScreenAcrossTheWayIsNoticed()
    {
        var plan = Planner.Make(Start);
        var passage = plan.Rooms.First(r => r.Job == "passage" && SunkenProof.Round(plan).Contains(r));
        Assert.True(SunkenProof.FitsThrough(plan, passage, SunkenProof.Stalker));
        plan.Fixtures.Add(new("screen_wrong", "screen", passage, passage.Bounds.Metres, 3, 0));
        Assert.False(Of(plan, "stalker").Passed);
    }

    [Fact]
    public void TheDataTellsHowTheWaterRises()
    {
        var plan = Planner.Make(Start with { Depth = 3, Size = "medium" });
        var data = SunkenData.About(plan);
        foreach (var s in data["sections"]!.AsArray())
        {
            var levels = s!["levels"]!.AsArray().Select(l => ((decimal)l![0]!, (decimal)l[1]!)).ToList();
            Assert.True(levels.Zip(levels.Skip(1)).All(p => p.First.Item1 < p.Second.Item1 && p.First.Item2 <= p.Second.Item2));
            Assert.Equal((decimal)s["volume"]!, levels[^1].Item2);
            Assert.Equal(s["water"] is null, (string)s["state"]! == "dry");
            Assert.Equal(s["water"] is null, s["pump"] is null);
        }
        Assert.Equal(plan.Rooms.Count, data["sections"]!.AsArray().Sum(s => s!["rooms"]!.AsArray().Count));
        Assert.All(data["airlocks"]!.AsArray(), a => Assert.Equal(2, a!["doors"]!.AsArray().Count));
    }

    [Fact]
    public void ThePoolFitsTheBoat()
    {
        var plan = Planner.Make(Start with { Boat = new(5, 9, 3) });
        var opening = plan.Sea!.Dock.Opening;
        Assert.True(MathF.Min(opening.Width, opening.Length) >= 6 && MathF.Max(opening.Width, opening.Length) >= 10);
        Assert.True(plan.Sea.Dock.Room.HoldsAll(opening.Grow(1.2f)));
    }

    [Fact]
    public void WhatDoesNotExistYetIsRefused()
    {
        foreach (var wrong in new[] { Start with { Depth = 4 }, Start with { PrizeWalk = 20 }, Start with { Atrium = "always" }, Start with { Water = 0.9f }, Start with { Dock = "beach" }, Start with { Site = "orbital" } })
            Assert.Throws<ArgumentException>(() => wrong.Check());
    }

    [Fact]
    public void ARecipeWithoutASiteStaysInTheGround()
    {
        var old = Recipe.FromJson("""{ "seed": 7 }""");
        Assert.False(old.Sunken);
        Assert.Null(Planner.Make(old).Sea);
        Assert.Equal(Start, Recipe.FromJson(Start.ToJson()) with { Locks = Start.Locks, Ways = Start.Ways, Enemies = Start.Enemies });
    }
}
