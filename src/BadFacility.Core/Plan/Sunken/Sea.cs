using System.Numerics;

namespace BadFacility.Core;

/// <summary>What docks: the boat the game brings along. Metres.</summary>
public sealed record Boat(float Width, float Length, float Height);

/// <summary>One building of a sunken station: rooms on one to three floors, in one watertight shell of concrete.</summary>
public sealed class Block(int index, string theme)
{
    public int Index { get; } = index;
    /// <summary>dock, escape, landmark, energy, living, command or purpose: what its rooms are for.</summary>
    public string Theme { get; } = theme;
    public string Id => $"block_{Index + 1}";
    public List<Room> Rooms { get; } = [];
    public IEnumerable<Room> On(int level) => Rooms.Where(r => r.Reaches(level));
}

/// <summary>
/// What fills with water as one: a building, a passage between two, or an airlock. Every way out of it is a pressure door or leads into the sea.
/// </summary>
public sealed class Section(string id, List<Room> rooms)
{
    public string Id { get; } = id;
    public List<Room> Rooms { get; } = rooms;
    /// <summary>How high the water stands at the start, in the same heights as the floors. Null if it is dry.</summary>
    public float? Water { get; internal set; }
    /// <summary>The control that pumps it dry, if it is not.</summary>
    public Control? Pump { get; internal set; }
    public float Bottom => Rooms.Min(r => r.Floor);
    public float Top => Rooms.Max(r => r.Ceiling);
    /// <summary>dry, part or flooded.</summary>
    public string State => Water is not { } w ? "dry" : w >= Top - 0.01f ? "flooded" : "part";
    public float DepthIn(Room r) => Water is { } w ? MathF.Max(0, w - r.Floor) : 0;
    /// <summary>Cubic metres below this height, without what stands in the rooms.</summary>
    public float VolumeBelow(float height) => Rooms.Sum(r => r.Size * Math.Clamp(height - r.Floor, 0, r.Height));
}

/// <summary>Two doors that may never be open together, and the room between them.</summary>
public sealed record Airlock(string Id, Room Room, Way Inner, Way Outer);

/// <summary>Where the boat lies. A pool is a hole in the floor of the dock, a collar a hatch in its wall.</summary>
/// <param name="Opening">The pool on the plan, or the hatch.</param>
/// <param name="Clear">What has to stay free of rock for the boat, seen from above.</param>
/// <param name="At">The middle of the docked boat.</param>
public sealed record Dock(string Kind, Room Room, Area Opening, Area Clear, Vector3 At, int Facing);

/// <summary>Somewhere to hide from what walks past: a locker, or a niche for two.</summary>
public sealed record Hide(string Id, string Kind, Room Room, Vector2 At, int Facing, int Fits)
{
    public Area Foot => Area.Before(At, Facing, Kind == "niche" ? 1.8f : 1.0f, 0.7f);
}

/// <summary>Everything that only a station on the sea bed has. Heights are above the sea bed under the dock.</summary>
public sealed class Sea
{
    /// <summary>From one floor to the next, and the height of an ordinary room.</summary>
    public const float FloorToFloor = 4.5f, RoomHeight = 3.6f;
    /// <summary>A pressure door is worked by a wheel: how often one turns it, how long that takes, and how far it is heard.</summary>
    public const int WheelTurns = 6;
    public const float WheelSeconds = 8, WheelHeard = 30;
    /// <summary>Through water up to here one can wade.</summary>
    public const float Wade = 1.0f;

    /// <summary>The leaf of a pressure door: how thick it is, how far it reaches past its opening on each side, and how far its hinge lies from the middle of the wall.</summary>
    public const float LeafThick = 0.14f, LeafOver = 0.1f, LeafOff = 0.3f;
    /// <summary>What an open leaf covers of the floor, with its wheels.</summary>
    public static Area OpenLeaf(Way w)
    {
        Vector2 along = Compass.Flat(w.Facing + 1) * w.Hinge, swing = Compass.Flat(w.Swing), hinge = w.At + along * (w.Width / 2 + LeafOver) + swing * LeafOff;
        Vector2 a = hinge - along * 0.1f, b = hinge + along * (LeafThick + 0.14f) + swing * (w.Width + 2 * LeafOver);
        return new(MathF.Min(a.X, b.X), MathF.Min(a.Y, b.Y), MathF.Max(a.X, b.X), MathF.Max(a.Y, b.Y));
    }

    /// <summary>The floor that all passages lie on. The dock and the escape are on it too.</summary>
    public int Main { get; init; }
    public List<Block> Blocks { get; } = [];
    public List<Section> Sections { get; } = [];
    public List<Airlock> Airlocks { get; } = [];
    public List<Hide> Hides { get; } = [];
    /// <summary>Concrete fins on the outside, from the lowest floor of their building to its roof.</summary>
    public List<(Block Block, Area Foot, int Level)> Buttresses { get; } = [];
    public Dock Dock { get; internal set; } = null!;
    /// <summary>The order in which the planner expects the sections to be pumped out.</summary>
    public List<Section> Order { get; } = [];
    /// <summary>The way of the boat to the dock, seen from above: from where it lies 25 m out into the sea, away from the station.</summary>
    public Area Lane()
    {
        var dock = Dock.Room;
        var outwards = dock.Middle - Of(dock).Rooms.Concat(Airlocks.Select(a => a.Room)).First(r => r.Job == "airlock").Middle;
        int towards = MathF.Abs(outwards.X) > MathF.Abs(outwards.Y) ? outwards.X > 0 ? 0 : 2 : outwards.Y > 0 ? 1 : 3;
        var lane = Dock.Clear;
        var end = lane.Middle + Compass.Flat(towards) * 25;
        return new(MathF.Min(lane.X0, end.X - lane.Width / 2), MathF.Min(lane.Z0, end.Y - lane.Length / 2), MathF.Max(lane.X1, end.X + lane.Width / 2), MathF.Max(lane.Z1, end.Y + lane.Length / 2));
    }
    public Section Of(Room r) => Sections.First(s => s.Rooms.Contains(r));
    /// <summary>Where somebody stands who has just stepped out of the boat, and which way they look.</summary>
    public static (Vector3 At, int Facing) Arrival(Plan plan)
    {
        var (dock, room) = (plan.Sea!.Dock, plan.Sea.Dock.Room);
        if (dock.Kind == "collar")
        {
            var hatch = plan.WaysOf(room).First(w => w.B is null && w.Kind == WayKind.Entrance);
            return (Geo.Flat(hatch.Face(room) + Compass.Flat(hatch.Into(room)) * 1.2f, room.Floor), hatch.Into(room));
        }
        var full = plan.Fixtures.Where(f => f.Room == room && f.Kind != "slab").Select(f => f.Foot).Concat(plan.Places.Where(p => p.Room == room).Select(p => p.Foot)).Concat(plan.Sea.Hides.Where(h => h.Room == room).Select(h => h.Foot)).ToList();
        var hole = dock.Opening;
        var door = plan.WaysOf(room).Where(w => w.B is not null && w.Walkable).OrderByDescending(w => w.Heavy).Select(w => w.At).FirstOrDefault(hole.Middle);
        foreach (float along in new[] { 0f, 1, -1, 2, -2, 3, -3 }) foreach (float off in new[] { 1.1f, 0.9f }) for (int way = 0; way < 4; way++)
        {
            var at = hole.Middle + Compass.Flat(way) * ((way % 2 == 0 ? hole.Width : hole.Length) / 2 + off) + Compass.Flat(way + 1) * along;
            var body = Area.Around(at, 0.9f, 0.9f);
            if (room.HoldsAll(body) && !full.Any(f => f.Touches(body))) return (Geo.Flat(at, room.Floor), Enumerable.Range(0, 4).MaxBy(to => MathF.Min(Free(to), 4) * 10 + Vector2.Dot(Compass.Flat(to), door - at)));

            // One looks along free floor towards the way into the station, not at the nearest wall.
            float Free(int to)
            {
                float far = 0;
                while (far < 30 && at + Compass.Flat(to) * far is var p && room.Holds(p) && !hole.Holds(p)) far += 0.5f;
                return far;
            }
        }
        return (Geo.Flat(hole.Middle + Compass.Flat(dock.Facing) * ((dock.Facing % 2 == 0 ? hole.Width : hole.Length) / 2 + 1), room.Floor), dock.Facing);
    }

    public Room Escape => Airlocks.First(a => a.Id == "airlock_escape").Room;
}
