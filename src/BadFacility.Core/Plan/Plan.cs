using System.Numerics;

namespace BadFacility.Core;

public enum WayKind
{
    /// <summary>Two leaves that slide into the wall.</summary>
    Door,
    /// <summary>An opening without a door.</summary>
    Open,
    /// <summary>A low opening at the end of a vent.</summary>
    Vent,
    /// <summary>Lets one see, not walk.</summary>
    Window,
    /// <summary>The doors of a lift at one of its stops.</summary>
    Landing,
    /// <summary>From a building into the open. In a sunken station, a hatch into the sea or into the boat.</summary>
    Entrance,
    /// <summary>A pressure door of a sunken station: one thick leaf, opened by turning a wheel, without power.</summary>
    Bulkhead,
}

/// <summary>An opening in the wall between two rooms. B is null for the open air.</summary>
public sealed record Way(string Id, WayKind Kind, Room A, Room? B, Vector2 At, int Facing, float Width, float Height)
{
    public int Index { get; internal set; }
    /// <summary>How thick the wall is here.</summary>
    public float Thick { get; init; } = 0.5f;
    /// <summary>The height of its lower edge above the floor of the room.</summary>
    public float Sill { get; init; }
    /// <summary>open, shut, locked or broken, as somebody finds it.</summary>
    public string State { get; init; } = "open";
    /// <summary>The circuit it needs, if it does not open by hand.</summary>
    public string? Circuit { get; init; }
    /// <summary>From this room it always opens by hand, so nobody gets locked in.</summary>
    public Room? Release { get; init; }
    /// <summary>Only a pressure door and a hatch into the sea hang on hinges: on which side of the opening, -1 or 1 along Facing + 1, and the way the leaf swings.</summary>
    public int Hinge { get; init; } = -1;
    public int Swing { get; init; } = Facing;
    /// <summary>Whether it is such a door: one thick leaf with a wheel, instead of two that slide.</summary>
    public bool Heavy { get; init; }

    public float Bottom => A.Floor + Sill;
    public float Top => Bottom + Height;
    /// <summary>Steel around an opening. Walls are cut this much wider, and the width above is what stays clear.</summary>
    public float Frame => Kind is WayKind.Vent or WayKind.Window ? 0.1f : 0.2f;
    /// <summary>The storey one is on when walking through.</summary>
    public int Level => A.Level == 0 || B?.Level == 0 ? 0 : Kind == WayKind.Landing ? B!.Level : A.Level;
    public bool Walkable => Kind != WayKind.Window;
    public bool HasLeaves => Kind is WayKind.Door or WayKind.Landing or WayKind.Entrance or WayKind.Bulkhead;
    public Room? Other(Room r) => r == A ? B : A;
    /// <summary>Where the opening meets the wall of a room.</summary>
    public Vector2 Face(Room r) => At + Compass.Flat(Facing) * (r == A ? -Thick / 2 : Thick / 2);
    /// <summary>The way from the opening into a room.</summary>
    public int Into(Room r) => r == A ? Facing + 2 & 3 : Facing;
}

/// <summary>Where a lift stops: the room, and the height of its floor.</summary>
public sealed record Stop(Room Room, float Height);

/// <summary>One lift with all its stops, or one ladder from bottom to top. Each is a single thing, not one half above and one below.</summary>
public sealed record Climb(string Id, bool Lift, Room From, Room To, Vector3 Bottom, Vector3 Top, int Facing)
{
    public string? Circuit { get; init; }
    public Room? Shaft { get; init; }
    /// <summary>All stops of a lift, the highest first. Empty for a ladder.</summary>
    public Stop[] Stops { get; init; } = [];
    /// <summary>Metres per second.</summary>
    public float Speed { get; init; }
}

public sealed record Circuit(string Id, string Source, List<string> Feeds, bool OnAtStart);

/// <summary>What the surface shows of a room below.</summary>
public sealed record Sign(string Below, string Above, string Kind, Area Foot, float Height);

/// <summary>Something that is built in, such as the generator. Its rectangle is on the floor of its room.</summary>
public sealed record Fixture(string Id, string Kind, Room Room, Area Foot, float Height, int Facing)
{
    /// <summary>How far above the floor it begins.</summary>
    public float Above { get; init; }
    /// <summary>The machine in the middle of a round hall. It is round itself, and its rectangle lies around it.</summary>
    public bool Machine => Kind is "tank" or "missile" or "cistern" or "reactor";
    /// <summary>How far a machine reaches from its middle, above the height of a man. A bridge may come this close.</summary>
    public float Core => Kind switch { "tank" => Foot.Width * 0.39f, "missile" => Foot.Width * 0.49f, "cistern" => Foot.Width / 2, _ => Foot.Width * 0.36f };
    /// <summary>What nobody can see past, or null.</summary>
    public Area? Blocks => Machine ? Foot.Grow(-0.16f * Foot.Width) : Kind is "rack" or "pillar" or "turbine" or "screen" ? Foot.Grow(-0.26f) : null;
}

/// <summary>
/// Room for a prop, not the prop. The words are those of BadProps, docs/prop-types.md: `badprops slot` can fill it.
/// Size is width, height and depth; At is the middle of the base, or the point of contact on a wall; it looks towards Facing.
/// </summary>
public sealed record Place(string Id, Room Room, string Type, Vector3 Size, string Mount, Vector3 At, int Facing, string[] Tags, uint Seed)
{
    /// <summary>What it covers of the floor.</summary>
    public Area Foot => Area.Around(new(At.X, At.Z), Facing % 2 == 0 ? Size.Z : Size.X, Facing % 2 == 0 ? Size.X : Size.Z);
}

/// <summary>Somewhere to do something: a switch, a lift button.</summary>
public sealed record Control(string Id, string Kind, string Works, Vector3 At, int Facing);

/// <summary>What the game has to do to its ground.</summary>
public sealed record GroundWork(List<(Area Outline, float Height, float Soft)> Level, List<(Area Outline, float Slack)> Holes, List<Area> Clear);

/// <summary>A building over a shaft: the room inside and the box around it.</summary>
public sealed record Building(string Id, Room Inside, Area Outer, float Roof, Way Door);

/// <summary>The whole place as data, for both halves. Everything that is built comes from here.</summary>
public sealed class Plan(Recipe recipe)
{
    public Recipe Recipe { get; } = recipe;
    public List<Room> Rooms { get; } = [];
    public List<Way> Ways { get; } = [];
    public List<Climb> Climbs { get; } = [];
    public List<Circuit> Circuits { get; } = [];
    public List<Sign> Signs { get; } = [];
    public List<Fixture> Fixtures { get; } = [];
    public List<Control> Controls { get; } = [];
    public List<Place> Places { get; } = [];
    public List<Building> Buildings { get; } = [];
    public GroundWork Ground { get; } = new([], [], []);
    /// <summary>What only a station on the sea bed has: sections, airlocks, the dock. Null for one in the ground.</summary>
    public Sea? Sea { get; internal init; }
    /// <summary>The proof on the drawing. A plan with a failure is never built.</summary>
    public List<Check> Checks { get; internal set; } = [];
    /// <summary>How many layouts were thrown away before this one, and why.</summary>
    public SortedDictionary<string, int> Rejected { get; } = [];

    /// <summary>The height of the floors in the buildings above the levelled ground, which lies at 0.</summary>
    public const float Sill = 0.15f;
    /// <summary>The first floor. The others lie Planner.Storey below each other.</summary>
    public float FloorBelow => -Recipe.FloorDepth;
    /// <summary>The height of a storey: 1 is the first below the ground, or the highest of a sunken station.</summary>
    public float FloorOf(int level) => Sea is null ? FloorBelow - (level - 1) * Planner.Storey : Rooms.First(r => r.Level == level).Floor;
    /// <summary>From one floor to the next.</summary>
    public float StoreyHeight => Sea is null ? Planner.Storey : Sea.FloorToFloor;
    /// <summary>The number of the lowest storey.</summary>
    public int Lowest => Rooms.Max(r => r.Level);

    public Room Room(string id) => Rooms.First(r => r.Id == id);
    public Fixture Fixture(string kind) => Fixtures.First(f => f.Kind == kind);
    /// <summary>Where the first ride down ends, whatever other stops the lift has.</summary>
    public Room Arrival => Room("lift_lobby");
    /// <summary>The room with the prize, or null while its floor is not planned yet.</summary>
    public Room? Prize => Rooms.FirstOrDefault(r => r.Roles.Contains("prize"));
    public Climb Lift => Climbs.First(c => c.Id == "lift_a");
    public Climb Ladder => Climbs.First(c => c.Id == "ladder_a");
    public IEnumerable<Way> WaysOf(Room r) => Ways.Where(w => w.A == r || w.B == r);

    internal Room Add(Room r) { r.Index = Rooms.Count; Rooms.Add(r); return r; }
    internal Way Add(Way w) { w.Index = Ways.Count; Ways.Add(w); return w; }
}

/// <param name="Id">Short and fixed, so that the survey can count.</param>
public sealed record Check(string Id, string Rule, bool Passed, string Detail);

public sealed class NoLayoutException(ulong seed, IReadOnlyDictionary<string, int> why, int locks = 0, float walk = 0) : Exception($"Seed {seed} found no layout{(walk > 0 ? $" with {walk:0} m to the prize. A deeper floor or a shorter walk makes it easier. Also" : "")}{(locks > 0 ? $" around {locks} locked rooms. Try another seed or unlock one. What went wrong" : "")}: {string.Join(", ", why.OrderByDescending(w => w.Value).Take(4).Select(w => $"{w.Key} {w.Value}x"))}")
{
    public IReadOnlyDictionary<string, int> Why { get; } = why;
}
