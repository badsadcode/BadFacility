using System.Text.Json;
using BadFacility.Core;
using Xunit;

namespace BadFacility.Core.Tests;

/// <summary>What must stay true of every station. The long run over 200 seeds is "badfacility survey 1 200".</summary>
public sealed class StationTests
{
    /// <summary>Until 0.4 they ended 0.6 m before a wall, and because of the ladder beside them no rule noticed. Seed 2 then had them walled in by crates.</summary>
    [Theory]
    [InlineData(2), InlineData(3), InlineData(396397)]
    public void The_stairs_to_the_catwalk_can_be_walked(ulong seed)
    {
        var f = Facility.Generate(new() { Seed = seed });
        Assert.True(f.Checks.Single(c => c.Id == "mesh_stairs").Passed);
        var stairs = f.Plan.Fixtures.Single(x => x.Id == "stairs_1").Foot;
        var hall = f.Plan.Room("generator_hall").Bounds.Metres;
        Assert.True(MathF.Min(MathF.Min(stairs.X0 - hall.X0, hall.X1 - stairs.X1), MathF.Min(stairs.Z0 - hall.Z0, hall.Z1 - stairs.Z1)) > 1.7f);
    }

    private static Recipe Of(ulong seed, int depth = 2) => new() { Seed = seed, Depth = depth };
    private static Recipe For(string purpose, ulong seed, string condition = "abandoned") => Of(seed) with { Purpose = purpose, Condition = condition };
    private static string Why(Facility f) => string.Join("; ", f.Checks.Where(c => !c.Passed).Select(c => $"{c.Id}: {c.Detail}"));

    [Theory]
    [InlineData(1, 1), InlineData(2, 1), InlineData(3, 2), InlineData(4, 2), InlineData(39, 2), InlineData(5, 3)]
    public void Passes_its_proof(ulong seed, int depth)
    {
        var f = Facility.Generate(Of(seed, depth));
        Assert.True(f.Passed, Why(f));
    }

    [Theory]
    [InlineData("military", 1, "abandoned"), InlineData("shelter", 2, "working"), InlineData("power_station", 3, "abandoned")]
    public void Every_purpose_passes_its_proof(string purpose, ulong seed, string condition)
    {
        var f = Facility.Generate(For(purpose, seed, condition));
        Assert.True(f.Passed, Why(f));
    }

    /// <summary>In 62 a vent stepped half a metre to the side, and cutting its corners left no way through. In 82 two cells closed a door off.</summary>
    [Theory]
    [InlineData(62), InlineData(82)]
    public void Seeds_that_once_failed_pass(ulong seed)
    {
        var f = Facility.Generate(For("military", seed));
        Assert.True(f.Passed, Why(f));
    }

    [Fact]
    public void Every_purpose_has_its_prize_and_its_machine_in_a_round_hall()
    {
        foreach (var p in Purpose.All)
        {
            var plan = Planner.Make(For(p.Id, 4) with { Atrium = "none" });
            Assert.Contains(plan.Rooms, r => r.Job == p.Prize.Job && r.Roles.Contains("prize"));
            var hall = Assert.Single(plan.Rooms, r => r.Circular);
            Assert.Equal(p.Round.Job, hall.Job);
            Assert.Equal(2, hall.Span);
            Assert.Contains(plan.Fixtures, f => f.Room == hall && f.Kind == p.Machine);
            // A little less than a circle, because its walls are straight pieces.
            Assert.InRange(hall.Size / (MathF.PI * hall.Radius * hall.Radius), 0.95f, 1);
        }
    }

    /// <summary>Whoever rides down stops at floor 1 first, and from there at every storey the lift reaches.</summary>
    [Fact]
    public void The_lift_stops_at_every_storey_it_reaches()
    {
        var f = Enumerable.Range(1, 20).Select(s => Planner.Make(Of((ulong)s, 3))).First(p => p.Lift.Stops.Length == 4);
        Assert.Equal([0, 1, 2, 3], f.Lift.Stops.Select(s => s.Room.Level));
        Assert.All(f.Lift.Stops, s => Assert.Equal(s.Room.Floor, s.Height, 0.01f));
        Assert.True(f.Room("lift_shaft").Reaches(3));
    }

    [Fact]
    public void In_a_working_station_the_generator_runs()
    {
        var f = Facility.Generate(For("laboratory", 3, "working"));
        var visit = new Visit(f);
        Assert.True(visit.Started);
        Assert.All(f.Lamps, l => Assert.Equal(l.State == "on", visit.Lit(l)));
        Assert.DoesNotContain(f.Plan.Ways, w => w.State == "broken");
    }

    [Theory]
    [InlineData(3), InlineData(18)]
    public void The_same_recipe_gives_the_same_bytes(ulong seed)
    {
        var first = Exporter.Files(Facility.Generate(Of(seed)));
        var second = Exporter.Files(Facility.Generate(Recipe.FromJson(Of(seed).ToJson())));
        Assert.Equal(first.Select(f => f.Name), second.Select(f => f.Name));
        foreach (var (a, b) in first.Zip(second)) Assert.True(a.Bytes.AsSpan().SequenceEqual(b.Bytes), a.Name + " differs");
    }

    [Fact]
    public void Other_seeds_give_other_layouts()
    {
        var layouts = Enumerable.Range(1, 10).Select(s => string.Join('|', Planner.Make(Of((ulong)s)).Rooms.Select(r => $"{r.Job} {r.Bounds}"))).ToList();
        Assert.Equal(10, layouts.Distinct().Count());
    }

    /// <summary>The surface has dice of its own, so that a base above can change later without moving a wall below.</summary>
    [Fact]
    public void Another_surface_leaves_everything_below_as_it_was()
    {
        static string Below(Plan p) => string.Join('|', p.Rooms.Where(r => r.Level > 0).Select(r => $"{r.Id} {r.Bounds} {r.Size}")) + string.Join('|', p.Ways.Where(w => w.Level > 0).Select(w => $"{w.Id} {w.At} {w.State}"));
        Assert.Equal(Below(Planner.Make(Of(3))), Below(Planner.Make(Of(3), surface: 99)));
    }

    [Fact]
    public void The_manifest_names_the_files_that_are_there()
    {
        var f = Facility.Generate(Of(3));
        var files = Exporter.Files(f);
        using var manifest = JsonDocument.Parse(files.Single(x => x.Name.EndsWith(".noor.json")).Bytes);
        var names = files.Select(x => x.Name).ToHashSet();
        var lods = manifest.RootElement.GetProperty("lods").EnumerateArray().ToList();
        Assert.Equal(3, lods.Count);
        var listed = manifest.RootElement.GetProperty("files").EnumerateArray().Select(x => x.GetProperty("path").GetString()!).ToHashSet();
        Assert.Equal(names.Where(n => !n.EndsWith(".noor.json")).Order(), listed.Order());
        for (int l = 0; l < 3; l++) Assert.Equal(f.Parts.Sum(p => p.Triangles(l)), lods[l].GetProperty("triangles").GetInt32());
    }

    [Theory]
    [InlineData("""{"depth":7}"""), InlineData("""{"floorDepth":40}"""), InlineData("""{"ownerColor":"red"}"""), InlineData("""{"purpose":"bakery"}"""), InlineData("""{"condition":"burnt"}""")]
    public void A_recipe_it_cannot_build_is_refused(string json) => Assert.ThrowsAny<Exception>(() => Recipe.FromJson(json));

    [Fact]
    public void Without_power_the_lift_stands_and_the_ladder_works()
    {
        var f = Facility.Generate(Of(3));
        var visit = new Visit(f, power: false);
        float height = visit.CarHeight;
        visit.Ride(f.Plan.Lift.Bottom.Y);
        for (int i = 0; i < 120; i++) visit.Step(default, 1 / 60f);
        Assert.Equal(height, visit.CarHeight);
        Assert.Equal(0, f.Map.Links.Count(l => !l.Climb.Lift && l.Bottom == l.Top));
        var below = f.Map.Nearest(f.Plan.Lift.Bottom)!.Value;
        var reach = f.Map.Reach([below], f.Recipe.Person, power: false);
        Assert.Contains(reach.Keys, s => s.Level == 0);
    }
}
