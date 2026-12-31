using System.Text.Json;
using BadFacility.Core;
using Xunit;

namespace BadFacility.Core.Tests;

/// <summary>What must stay true of every station. The long run over 200 seeds is "badfacility survey 1 200".</summary>
public sealed class StationTests
{
    private static Recipe Of(ulong seed, int depth = 2) => new() { Seed = seed, Depth = depth };
    private static string Why(Facility f) => string.Join("; ", f.Checks.Where(c => !c.Passed).Select(c => $"{c.Id}: {c.Detail}"));

    [Theory]
    [InlineData(1, 1), InlineData(2, 1), InlineData(3, 2), InlineData(4, 2), InlineData(39, 2), InlineData(5, 3)]
    public void Passes_its_proof(ulong seed, int depth)
    {
        var f = Facility.Generate(Of(seed, depth));
        Assert.True(f.Passed, Why(f));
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
    [InlineData("""{"depth":4}"""), InlineData("""{"floorDepth":40}"""), InlineData("""{"ownerColor":"red"}""")]
    public void A_recipe_it_cannot_build_is_refused(string json) => Assert.ThrowsAny<Exception>(() => Recipe.FromJson(json));

    [Fact]
    public void Without_power_the_lift_stands_and_the_ladder_works()
    {
        var f = Facility.Generate(Of(3));
        var visit = new Visit(f, power: false);
        float height = visit.CarHeight;
        visit.Send(0);
        for (int i = 0; i < 120; i++) visit.Step(default, 1 / 60f);
        Assert.Equal(height, visit.CarHeight);
        Assert.Equal(0, f.Map.Links.Count(l => !l.Climb.Lift && l.Bottom == l.Top));
        var below = f.Map.Nearest(f.Plan.Lift.Bottom)!.Value;
        var reach = f.Map.Reach([below], f.Recipe.Person, power: false);
        Assert.Contains(reach.Keys, s => s.Level == 0);
    }
}
