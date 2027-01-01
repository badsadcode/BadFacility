using BadFacility.Core;
using Xunit;

namespace BadFacility.Core.Tests;

/// <summary>Where the locked room with the prize lies, and how far it is from the generator that opens it.</summary>
public sealed class PrizeTests
{
    private static Facility Passing(Recipe recipe)
    {
        var f = Facility.Generate(recipe);
        Assert.True(f.Passed, string.Join("; ", f.Checks.Where(c => !c.Passed).Select(c => $"{c.Id}: {c.Detail}")));
        return f;
    }

    [Theory]
    [InlineData("laboratory", 2, "small"), InlineData("military", 3, "medium"), InlineData("shelter", 4, "small")]
    public void The_prize_can_lie_on_the_deepest_floor(string purpose, int depth, string size)
    {
        var f = Passing(new() { Seed = 5, Purpose = purpose, Depth = depth, Size = size, PrizeFloor = "deepest" });
        var prize = Assert.Single(f.Plan.Rooms, r => r.Roles.Contains("prize"));
        Assert.Equal(depth, prize.Level);
        Assert.Equal(Purpose.Get(purpose).Prize.Job, prize.Job);
        // Its only door waits for the generator, as on the first floor.
        Assert.Equal("main", Assert.Single(f.Plan.WaysOf(prize)).Circuit);
    }

    /// <summary>Recipes from before 0.5 do not know these settings and have to give the station they always gave.</summary>
    [Fact]
    public void Without_a_wish_the_prize_stays_on_the_first_floor()
    {
        var old = Recipe.FromJson("""{"seed":7,"depth":3}""");
        Assert.Equal(1, Planner.Make(old).Prize!.Level);
        // With a single floor, the first is the deepest.
        static string Rooms(Recipe r) => string.Join('|', Planner.Make(r).Rooms.Select(x => $"{x.Id} {x.Bounds}"));
        Assert.Equal(Rooms(new() { Seed = 7, Depth = 1 }), Rooms(new() { Seed = 7, Depth = 1, PrizeFloor = "deepest" }));
    }

    [Fact]
    public void Any_floor_means_that_the_seed_decides()
    {
        var floors = Enumerable.Range(1, 12).Select(s => Planner.Make(new() { Seed = (ulong)s, Depth = 3, PrizeFloor = "any" }).Prize!.Level).ToList();
        Assert.Equal([1, 2, 3], floors.Distinct().Order());
    }

    [Fact]
    public void The_walk_to_the_prize_is_as_long_as_ordered()
    {
        var f = Passing(new() { Seed = 4, PrizeFloor = "deepest", PrizeWalk = 90 });
        Assert.True(PlanProof.WalkTo(f.Plan, f.Plan.Prize!) >= 90);
        Assert.Throws<ArgumentException>(() => new Recipe { PrizeWalk = 500 }.Check());
        Assert.Throws<ArgumentException>(() => new Recipe { PrizeFloor = "attic" }.Check());
        // Too far for the first floor. Where the seed decides, it chooses a deeper one.
        Assert.Throws<ArgumentException>(() => new Recipe { PrizeWalk = 80 }.Check());
        foreach (ulong seed in new ulong[] { 1, 2, 3 }) Assert.Equal(2, Planner.Make(new() { Seed = seed, PrizeFloor = "any", PrizeWalk = 80 }).Prize!.Level);
    }

    /// <summary>A locked prize decides about its floor, even where the new seed would have chosen another one.</summary>
    [Fact]
    public void A_locked_prize_stays_on_its_floor()
    {
        var recipe = new Recipe { Seed = 3, Depth = 3, PrizeFloor = "any" };
        var plan = Planner.Make(recipe);
        var locked = recipe.Lock(plan, plan.Prize!.Id);
        for (ulong seed = 101; seed < 105; seed++)
        {
            var next = Planner.Make((locked with { Seed = seed }).After(locked).Check());
            Assert.Equal((plan.Prize.Id, plan.Prize.Bounds), (next.Prize!.Id, next.Prize.Bounds));
        }
        // On another floor there is no such room.
        Assert.Empty((locked with { PrizeFloor = plan.Prize.Level == 1 ? "deepest" : "first" }).After(locked).Locks);
    }
}
