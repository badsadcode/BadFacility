using System.Numerics;
using BadFacility.Core;
using Xunit;

namespace BadFacility.Core.Tests;

/// <summary>The round hall that is open through several storeys. The long run is "badfacility survey 1 100 --atrium always --depth 4".</summary>
public sealed class AtriumTests
{
    private static Recipe Of(ulong seed, int depth, string purpose = "laboratory", string atrium = "always") => new() { Seed = seed, Depth = depth, Purpose = purpose, Atrium = atrium };

    [Theory]
    [InlineData("laboratory", 2), InlineData("military", 3), InlineData("shelter", 4), InlineData("power_station", 5)]
    public void Each_balcony_has_a_door_and_can_be_reached_from_the_floor(string purpose, int depth)
    {
        var f = Facility.Generate(Of(5, depth, purpose));
        Assert.True(f.Passed, string.Join("; ", f.Checks.Where(c => !c.Passed).Select(c => $"{c.Id}: {c.Detail}")));
        var hall = Assert.Single(f.Plan.Rooms, r => r.Circular);
        Assert.True(hall.Atrium);
        Assert.InRange(hall.Span, Math.Min(depth, 3), Planner.MostAtrium);
        Assert.True(hall.Level - hall.Span >= 0);
        Assert.Contains(f.Plan.Fixtures, x => x.Kind == "bridge");
        // Without leaving the hall: up the ladders, and out on the bridges.
        var map = f.Map;
        var inside = map.All.Where(s => map.At(s)!.Value is var q && q.Room == hall.Index && q.Way < 0).ToHashSet();
        var start = inside.First(s => MathF.Abs(map.Point(s).Y - hall.Floor) < 0.1f && Vector2.Distance(new(map.Point(s).X, map.Point(s).Z), hall.Middle) > hall.Radius - 1.5f);
        var found = new HashSet<Spot> { start };
        var queue = new Queue<Spot>(found);
        while (queue.TryDequeue(out var at)) foreach (var (to, _) in map.Steps(at, f.Recipe.Person, power: false)) if (inside.Contains(to) && found.Add(to)) queue.Enqueue(to);
        for (int up = 1; up < hall.Span; up++)
        {
            float floor = hall.Floor + up * Planner.Storey;
            Assert.Contains(f.Plan.WaysOf(hall), w => MathF.Abs(w.Bottom - floor) < 0.01f);
            var here = found.Select(map.Point).Where(p => MathF.Abs(p.Y - floor) < 0.1f).Select(p => Vector2.Distance(new(p.X, p.Z), hall.Middle)).ToList();
            Assert.Contains(here, d => d > hall.Radius - 1.5f);
            var machine = f.Plan.Fixtures.First(x => x.Machine);
            if (f.Plan.Fixtures.Any(x => x.Kind == "bridge" && x.Above == up * Planner.Storey)) Assert.Contains(here, d => d < machine.Core + 1.5f);
        }
    }

    /// <summary>Sight checks each storey on its own. This looks down from one to the other, on the finished mesh with every door open.</summary>
    [Fact]
    public void Nobody_sees_too_far_from_one_storey_to_another()
    {
        var f = Facility.Generate(Of(8, 4, "military"));
        var hall = f.Plan.Rooms.First(r => r.Circular);
        var near = hall.Sees.ToHashSet();
        var eyes = f.Map.All.Where(s => f.Map.At(s) is { } q && near.Contains(q.Room)).Select(s => f.Map.Point(s) + Vector3.UnitY * 1.7f).ToList();
        var rng = Rng.For(1, "eyes");
        float most = 0;
        for (int i = 0; i < 300_000; i++)
        {
            float turn = rng.Between(0, 2 * MathF.PI), down = rng.Between(-0.9f, 0.9f), flat = MathF.Sqrt(1 - down * down);
            most = MathF.Max(most, f.Map.Soup.Ray(rng.Pick(eyes), new(MathF.Cos(turn) * flat, down, MathF.Sin(turn) * flat), 80).Distance);
        }
        Assert.InRange(most, 15, PlanProof.LongestSight);
    }

    [Fact]
    public void The_setting_decides()
    {
        Assert.All(Enumerable.Range(1, 6), s => Assert.DoesNotContain(Planner.Make(Of((ulong)s, 3, atrium: "none")).Rooms, r => r.Atrium));
        var some = Enumerable.Range(1, 16).Select(s => Planner.Make(Of((ulong)s, 3, atrium: "sometimes")).Rooms.Any(r => r.Atrium)).ToList();
        Assert.Contains(true, some);
        Assert.Contains(false, some);
        Assert.Throws<ArgumentException>(() => Of(1, 2, atrium: "often").Check());
        // With a single storey there is nothing it could be open to.
        Assert.DoesNotContain(Planner.Make(Of(1, 1)).Rooms, r => r.Circular);
    }

    /// <summary>A locked atrium keeps all its storeys, whatever the setting says about others.</summary>
    [Fact]
    public void A_locked_atrium_stays()
    {
        var start = Of(5, 3);
        var before = Planner.Make(start);
        var old = before.Rooms.First(r => r.Atrium);
        var locked = start.Lock(before, old.Id);
        Assert.Contains("\"storeys\": 3", locked.ToJson());
        var next = Recipe.FromJson((locked with { Seed = 1005, Atrium = "none" }).After(locked).ToJson());
        var plan = Planner.Make(next);
        var now = plan.Room(old.Id);
        Assert.Equal((old.Bounds, old.Span, old.Dice), (now.Bounds, now.Span, now.Dice));
        Assert.Equal(before.Fixtures.Where(f => f.Room == old && f.Kind == "bridge").Select(f => (f.Id, f.Foot)), plan.Fixtures.Where(f => f.Room == now && f.Kind == "bridge").Select(f => (f.Id, f.Foot)));
        Assert.Throws<ArgumentException>(() => (next with { Locks = [next.Locks[0] with { Storeys = 4 }] }).Check());
    }
}
