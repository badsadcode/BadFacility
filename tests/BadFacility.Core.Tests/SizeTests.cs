using BadFacility.Core;
using Xunit;

namespace BadFacility.Core.Tests;

/// <summary>Medium and large stations, and deep ones. The long run is "badfacility survey 1 100 --size large".</summary>
public sealed class SizeTests
{
    private static int Rooms(Plan p) => p.Rooms.Count(r => r.Kind == RoomKind.Room);
    private static void Passes(Facility f) => Assert.True(f.Passed, string.Join("; ", f.Checks.Where(c => !c.Passed).Select(c => c.Detail)));

    [Fact]
    public void Larger_sizes_have_more_rooms()
    {
        foreach (ulong seed in new ulong[] { 3, 4 })
        {
            Plan small = Planner.Make(new() { Seed = seed }), medium = Planner.Make(new() { Seed = seed, Size = "medium" }), large = Planner.Make(new() { Seed = seed, Size = "large" });
            Assert.True(Rooms(small) * 1.3 < Rooms(medium), $"{Rooms(small)} and {Rooms(medium)} rooms");
            Assert.True(Rooms(medium) * 1.2 < Rooms(large), $"{Rooms(medium)} and {Rooms(large)} rooms");
            Assert.Equal(large.Rooms.Count, large.Rooms.Select(r => r.Id).Distinct().Count());
        }
    }

    [Fact]
    public void A_large_station_passes_and_is_always_the_same()
    {
        var recipe = new Recipe { Seed = 6, Size = "large" };
        var f = Facility.Generate(recipe);
        Passes(f);
        Assert.Equal(f.Map.ToBytes(), Facility.Generate(recipe).Map.ToBytes());
    }

    /// <summary>Its lowest floor lies more than 30 m below the first one, where the visitor was once taken for somebody who had fallen out of the world.</summary>
    [Fact]
    public void Six_storeys_can_be_walked() => Passes(Facility.Generate(new() { Seed = 1, Depth = Recipe.MostDepth }));

    [Fact]
    public void The_second_room_of_a_kind_can_be_locked_too()
    {
        var recipe = new Recipe { Seed = 6, Size = "large" };
        var plan = Planner.Make(recipe);
        string twin = plan.Rooms.First(r => r.Id.EndsWith("_2_b")).Id;
        var locked = recipe.Lock(plan, twin);
        var next = (locked with { Seed = 1006 }).After(locked).Check();
        var f = Facility.Generate(next);
        Passes(f);
        Assert.Equal(plan.Room(twin).Bounds, f.Plan.Room(twin).Bounds);
        // A small station never has a second one.
        Assert.Empty((next with { Size = "small" }).After(next).Locks);
    }
}
