using BadFacility.Core;
using Xunit;

namespace BadFacility.Core.Tests;

/// <summary>Rooms that somebody locked have to stay, and a recipe has to give the station that was on the screen. The long run is "badfacility survey 1 100 --lock 3".</summary>
public sealed class LockTests
{
    private static readonly Recipe Start = new() { Seed = 3, Atrium = "none" };
    private static readonly Plan Before = Planner.Make(Start);

    private static Recipe Locking(params string[] ids) => ids.Aggregate(Start, (r, id) => r.Lock(Before, id));
    private static Recipe Shuffled(Recipe r, ulong seed = 1003) => (r with { Seed = seed }).After(r).Check();
    private static string Picture(Plan p) => string.Join("\n", p.Rooms.Select(r => $"{r.Id} {r.Bounds} {r.Size}").Concat(p.Ways.Select(w => $"{w.Id} {w.At} {w.State}")).Concat(p.Fixtures.Select(f => $"{f.Id} {f.Foot}")).Concat(p.Places.Select(x => $"{x.Type} {x.At} {x.Facing} {x.Seed}")));

    [Fact]
    public void Locked_rooms_stay_and_the_rest_is_new()
    {
        var recipe = Shuffled(Locking("generator_hall", "containment_hall_2"));
        var f = Facility.Generate(recipe);
        Assert.True(f.Passed, string.Join("; ", f.Checks.Where(c => !c.Passed).Select(c => c.Detail)));
        foreach (string id in new[] { "generator_hall", "containment_hall_2" })
        {
            Room old = Before.Room(id), now = f.Plan.Room(id);
            Assert.Equal(old.Bounds, now.Bounds);
            Assert.Equal(old.Cells.OrderBy(c => c.Key), now.Cells.OrderBy(c => c.Key));
            Assert.Equal(old.Dice, now.Dice);
        }
        Assert.NotEqual(Before.Room("store").Bounds, f.Plan.Room("store").Bounds);
    }

    /// <summary>In this one, beds stood on both sides of the narrow leg of an L, with the only way to five rooms between them.</summary>
    [Fact]
    public void Furniture_never_walls_off_the_leg_of_an_L()
    {
        var start = new Recipe { Seed = 124, Purpose = "shelter", Size = "large" };
        var before = Planner.Make(start);
        var locked = new[] { "mess_hall", "kitchen", "school_room_2" }.Aggregate(start, (r, id) => r.Lock(before, id));
        var f = Facility.Generate(Shuffled(locked, 1000124));
        Assert.True(f.Passed, string.Join("; ", f.Checks.Where(c => !c.Passed).Select(c => c.Detail)));
    }

    /// <summary>All doors keep clear of them, so nothing can push them away.</summary>
    [Fact]
    public void The_generator_and_the_catwalk_of_a_locked_hall_never_move()
    {
        static string[] Big(Plan p) => [.. p.Fixtures.Where(f => f.Room.Id == "generator_hall").Select(f => $"{f.Id} {f.Foot} {f.Facing}")];
        foreach (ulong seed in new ulong[] { 11, 12, 13 }) Assert.Equal(Big(Before), Big(Planner.Make(Shuffled(Locking("generator_hall"), seed))));
    }

    [Fact]
    public void Locking_and_unlocking_change_nothing_until_something_else_changes()
    {
        var locked = Locking("store", "guard_post");
        Assert.True(locked.SamePlace(Start));
        Assert.Equal(Picture(Before), Picture(Planner.Make(locked)));
        // Another colour does not move a wall, so it does not count as a change either.
        var painted = locked with { OwnerColor = "#123456" };
        Assert.Same(painted, painted.After(locked));

        var next = Shuffled(locked);
        var plan = Planner.Make(next);
        var unlocked = next.Unlock("store");
        Assert.False(unlocked.Keeps("store"));
        Assert.True(unlocked.SamePlace(next));
        Assert.Equal(Picture(plan), Picture(Planner.Make(unlocked)));
        // Locked again, as if nothing had happened.
        Assert.Equal(next.ToJson(), unlocked.Lock(plan, "store").ToJson());
        Assert.DoesNotContain(Shuffled(unlocked, 5).Locks, l => l.Room == "store");
    }

    [Fact]
    public void Ways_between_locked_rooms_stay()
    {
        var all = Purpose.Get(Start.Purpose).Lockable(Start.Size, Start.Depth).Select(r => r.Id).Where(id => Before.Rooms.Any(r => r.Id == id)).ToArray();
        var recipe = Shuffled(Locking(all));
        Assert.NotEmpty(recipe.Ways);
        var plan = Planner.Make(recipe);
        foreach (var d in recipe.Ways.SelectMany(w => w.Doors)) Assert.Contains(plan.Ways, w => w.At == new System.Numerics.Vector2(d.X, d.Z) && w.Kind == d.Kind);
        // Without one of the rooms, its corridors go too.
        Assert.All(recipe.Unlock("store").Ways, w => Assert.Equal(w.Rooms.Contains("store"), w.State == LockState.Released));
    }

    [Fact]
    public void A_recipe_with_locks_survives_its_file()
    {
        var recipe = Shuffled(Locking("generator_hall", "control_room", "store", "laboratory"));
        var again = Recipe.FromJson(recipe.ToJson());
        Assert.Equal(recipe.ToJson(), again.ToJson());
        Assert.Equal(Picture(Planner.Make(recipe)), Picture(Planner.Make(again)));
    }

    [Fact]
    public void The_control_room_and_the_hall_go_together()
    {
        var both = Locking("control_room");
        Assert.True(both.Keeps("generator_hall"));
        Assert.Contains(both.Ways, w => w.Doors.Any(d => d.Kind == WayKind.Window));
        Assert.False(both.Unlock("generator_hall").Keeps("control_room"));
    }

    [Fact]
    public void Locks_go_when_their_room_cannot_exist()
    {
        var recipe = Locking("store", "laboratory", "containment_hall_2");
        Assert.Equal(["store"], (recipe with { Purpose = "military" }).After(recipe).Check().Locks.Select(l => l.Room));
        Assert.Equal(["store", "laboratory"], (recipe with { Depth = 1 }).After(recipe).Check().Locks.Select(l => l.Room));
    }

    [Fact]
    public void Refuses_locks_that_cannot_be()
    {
        var store = RoomLock.Of(Before.Room("store"));
        void Refused(string part, params RoomLock[] locks) => Assert.Contains(part, Assert.Throws<ArgumentException>(() => (Start with { Locks = locks }).Check()).Message);
        Refused("no room 'stairwell_2'", store with { Room = "stairwell_2" });
        Refused("twice", store, store);
        Refused("each other's way", store, store with { Room = "guard_post" });
        Refused("generator_hall", RoomLock.Of(Before.Room("control_room")));
        Refused("8 to 60", store with { Width = 3 });
        Refused("too little", store with { Corners = [new("north_west", 9, 9, false)] });
        Assert.Throws<ArgumentException>(() => (Start with { Ways = Locking("control_room").Ways }).Check());
    }

    [Fact]
    public void Corridors_come_back_from_their_outline()
    {
        foreach (ulong seed in new ulong[] { 3, 4, 5 })
            foreach (var r in Planner.Make(Start with { Seed = seed }).Rooms.Where(r => r.Kind is RoomKind.Corridor or RoomKind.Vent))
            {
                if (r.Outline() is not { } outline) continue;
                var again = new Room(r.Id, r.Job, r.Department, r.Kind, r.Floor, r.Height).FillOutline(outline);
                Assert.Equal(r.Cells.OrderBy(c => c.Key), again.Cells.OrderBy(c => c.Key));
            }
    }
}
