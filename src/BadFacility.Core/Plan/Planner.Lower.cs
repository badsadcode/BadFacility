using System.Numerics;

namespace BadFacility.Core;

/// <summary>
/// The storeys below the first one. Each is reached by a big staircase with its own hall, and has a ladder somewhere else that leads back
/// up, so that whoever holds the stairs does not hold everybody below. Down here are the big spaces: open halls on pillars and warehouses.
/// </summary>
public sealed partial class Planner
{
    /// <summary>From one floor down to the next, in metres.</summary>
    public const float Storey = 8;
    private const float LowerHeight = 6.6f, FlightWidth = 3.5f, FlightRun = 7, BalconyDepth = 4;

    /// <summary>Walls that a flight of stairs leans on: no opening can be there.</summary>
    private readonly List<(Room Room, int Way, float From, float To)> _shut = [];

    /// <param name="from">Rooms of the storey above that a staircase may start from.</param>
    private void Lower(int level, List<Room> from)
    {
        var stairs = Staircase(level, from);
        _level = level;
        // Behind the stairs comes a big space, directly or after a corridor.
        var rooms = new List<Room>();
        var start = stairs;
        if (_rng.Chance(0.35f)) rooms.Add(start = Attach(stairs, NewCorridor(3.8f), (11, 21), (MainCorridor, MainCorridor), WayKind.Open));
        bool hallFirst = _rng.Chance(0.5f);
        var first = Big(hallFirst, start);
        // Two big rooms side by side share a door; sometimes a corridor lies between them.
        var between = _rng.Chance(0.45f) ? Attach(first, NewCorridor(3.8f), (9, 17), (MainCorridor, MainCorridor), WayKind.Door) : first;
        if (between != first) rooms.Add(between);
        var second = Big(!hallFirst, between);
        var (hall, warehouse) = hallFirst ? (first, second) : (second, first);
        rooms.AddRange([first, second]);

        var sides = new List<(string Job, string Department, (int, int) Along, (int, int) Across)>
        {
            ("barracks", "living", (12, 17), (15, 23)), ("workshop", "technical", (12, 17), (14, 21)), ("archive", "command", (11, 15), (13, 19)), ("pump_room", "energy", (11, 15), (12, 17)),
        };
        _rng.Shuffle(sides);
        foreach (var (job, department, along, across) in sides.Take(_rng.Whole(2, 3)))
        {
            var room = Attach(_rng.Pick(rooms), NewRoom(job, department, _rng.Pick(new[] { 3.6f, 4.0f })), along, across, WayKind.Door);
            rooms.Add(room);
        }
        if (_rng.Chance(_recipe.Loops)) { var (a, b) = (_rng.Pick(rooms), _rng.Pick(rooms)); if (a != b && a.Kind == RoomKind.Room && b.Kind == RoomKind.Room) Corridor(a, b, needed: false); }

        LadderUp(level, stairs, rooms, from);
        _level = level;
        hall.Roles.Add("arena");
        warehouse.Roles.Add("storage");
        _lowest = [.. rooms.Where(r => r.Kind == RoomKind.Room)];
    }

    private List<Room> _lowest = [];

    /// <summary>Shapes rooms and fills the big ones. Only when all storeys stand, because each may still open a door into the one above it.</summary>
    private void FinishLower()
    {
        foreach (var r in _plan.Rooms.Where(r => r.Level > 1 && r.Kind == RoomKind.Room && r.Hole is null && r.Job is not ("stairwell" or "great_hall" or "warehouse")).ToList()) Shape(r);
        foreach (var r in _plan.Rooms.Where(r => r.Job == "great_hall")) { Bevel(r, _rng.Chance(_recipe.Angles) ? 1 / 3f : 0, Needs(r)); Pillars(r); }
        foreach (var r in _plan.Rooms.Where(r => r.Job == "warehouse")) { Bevel(r, _rng.Chance(_recipe.Angles) ? 0.2f : 0, Needs(r)); Racks(r); }
    }

    private Room Big(bool open, Room parent) => open
        ? Attach(parent, NewRoom("great_hall", "living", LowerHeight), (36, 50), (31, 43), WayKind.Open, wide: parent.Kind == RoomKind.Room)
        : Attach(parent, NewRoom("warehouse", "technical", LowerHeight), (36, 50), (29, 39), WayKind.Door);

    /// <summary>
    /// One comes in on a balcony, goes down along one wall to a platform at the far end, turns, and comes down along the other wall.
    /// The room belongs to the lower storey but takes its place on both.
    /// </summary>
    private Room Staircase(int level, List<Room> from)
    {
        _level = level - 1;
        int across = _rng.Pick(new[] { 17, 19, 21, 23 });
        var candidates = from.ToList();
        _rng.Shuffle(candidates);
        foreach (var parent in candidates)
        {
            var hall = new Room(Named("stairwell", level), "stairwell", "entrance", RoomKind.Room, FloorOf(level), Storey + 4) { Level = level, Span = 2 };
            try { Attach(parent, hall, (30, 30), (across, across), WayKind.Open, middle: true, also: (r, _) => Free(r.Grow(1), level)); }
            catch (Stuck) { continue; }
            var way = _plan.WaysOf(hall).First();
            // S runs away from the entrance, C from the wall of the lower flight to that of the upper one.
            int ahead = way.Into(hall), side = ahead + (_rng.Chance(0.5f) ? 1 : 3) & 3;
            var m = hall.Bounds.Metres;
            float length = ahead % 2 == 0 ? m.Width : m.Length, width = ahead % 2 == 0 ? m.Length : m.Width;
            Vector2 S = Compass.Flat(ahead), C = Compass.Flat(side), corner = m.Middle - S * (length / 2) - C * (width / 2);
            Area Part(float s0, float s1, float c0, float c1) { Vector2 a = corner + S * s0 + C * c0, b = corner + S * s1 + C * c1; return new(MathF.Min(a.X, b.X), MathF.Min(a.Y, b.Y), MathF.Max(a.X, b.X), MathF.Max(a.Y, b.Y)); }
            const float half = Storey / 2, turn = BalconyDepth + FlightRun;
            void Add(string what, string kind, Area foot, float height, int facing, float above) => _plan.Fixtures.Add(new($"{hall.Id}_{what}", kind, hall, foot, height, facing) { Above = above });
            Add("lower", "stairs", Part(BalconyDepth, turn, 0, FlightWidth), half, ahead, 0);
            Add("platform", "slab", Part(turn, length, 0, width), 0.35f, ahead, half);
            Add("upper", "stairs", Part(BalconyDepth, turn, width - FlightWidth, width), half, ahead + 2 & 3, half);
            Add("balcony", "slab", Part(0, BalconyDepth, 0, width), 0.35f, ahead, Storey);
            float Along(float s) => Vector2.Dot(corner + S * s, new(MathF.Abs(S.X), MathF.Abs(S.Y)));
            float p = Along(BalconyDepth - 0.3f), q = Along(turn + 0.3f);
            _shut.Add((hall, side + 2 & 3, MathF.Min(p, q), MathF.Max(p, q)));
            Take(hall, level);
            return hall;
        }
        throw new Stuck("a staircase");
    }

    /// <summary>The second way up: a shaft with a ladder, and a small room around its upper end that is joined to the storey above.</summary>
    private void LadderUp(int level, Room stairs, List<Room> rooms, List<Room> above)
    {
        const int before = 4, beside = 2;
        static Rect Upper(Rect w, int facing) => facing switch
        {
            0 => new Rect(w.X0 - beside, w.Z0 - beside, w.X1 + before, w.Z1 + beside),
            1 => new Rect(w.X0 - beside, w.Z0 - beside, w.X1 + beside, w.Z1 + before),
            2 => new Rect(w.X0 - before, w.Z0 - beside, w.X1 + beside, w.Z1 + beside),
            _ => new Rect(w.X0 - beside, w.Z0 - before, w.X1 + beside, w.Z1 + beside),
        };
        _level = level;
        var candidates = rooms.ToList();
        _rng.Shuffle(candidates);
        foreach (var parent in candidates)
        {
            // Far from the stairs, or it would be no second way.
            bool Fits(Rect r, int way) => Vector2.Distance(r.Metres.Middle, stairs.Middle) > 14 && Free(Upper(r, way).Grow(1), level - 1) && above.Any(a => a.Bounds.Metres.Grow(15).Touches(Upper(r, way).Metres));
            var shaft = new Room(Named("ladder_shaft", level), "ladder_shaft", "technical", RoomKind.Shaft, FloorOf(level), Storey) { Level = level, Span = 2 };
            try { Attach(parent, shaft, (LadderShaft, LadderShaft), (LadderShaft, LadderShaft), WayKind.Open, narrow: true, also: Fits); }
            catch (Stuck) { continue; }
            int facing = _plan.WaysOf(shaft).First().Into(shaft);
            _level = level - 1;
            var top = Take(new Room(Named("ladder_room", level), "ladder_room", "technical", RoomKind.Room, FloorOf(level - 1), 3.6f) { Level = level - 1, Hole = shaft }.Fill(Upper(shaft.Bounds, facing)));
            var wall = shaft.Middle + Compass.Flat(facing) * (LadderShaft * Compass.Square / 2 - 0.12f);
            _plan.Climbs.Add(new(Named("ladder", level), false, shaft, top, Geo.Flat(wall, FloorOf(level)), Geo.Flat(wall, FloorOf(level - 1)), facing) { Shaft = shaft });
            // The nearest rooms first, because a long corridor seldom finds a way through.
            var goals = above.OrderBy(a => Vector2.Distance(a.Middle, top.Middle)).ToList();
            int ways = _plan.Ways.Count;
            foreach (var goal in goals.Take(3)) { Corridor(top, goal, needed: false, longest: 90); if (_plan.Ways.Count > ways) return; }
            throw new Stuck("a corridor to the upper end of a ladder");
        }
        throw new Stuck("a ladder up");
    }

    /// <summary>Places in front of openings, which stay empty.</summary>
    private List<Area> Mouths(Room r) => [.. _plan.WaysOf(r).Where(w => w.Walkable).Select(w => Area.Before(w.Face(r), w.Into(r), w.Width + 0.8f, 3.2f))];

    private void Pillars(Room r)
    {
        var b = r.Bounds.Metres;
        var clear = Mouths(r);
        int nx = Math.Max(2, (int)MathF.Round(b.Width / 6.5f)), nz = Math.Max(2, (int)MathF.Round(b.Length / 6.5f)), n = 0;
        for (int i = 1; i < nx; i++) for (int j = 1; j < nz; j++)
        {
            var foot = Area.Around(new(b.X0 + b.Width * i / nx, b.Z0 + b.Length * j / nz), 0.9f, 0.9f);
            if (!clear.Any(c => c.Touches(foot)) && r.HoldsAll(foot.Grow(1.2f))) _plan.Fixtures.Add(new($"{r.Id}_pillar_{++n}", "pillar", r, foot, r.Height, 0));
        }
    }

    /// <summary>Rows of high racks. The aisles are wide enough for the widest enemy, and one runs across the middle.</summary>
    private void Racks(Room r)
    {
        const float deep = 1.3f, aisle = 3.0f, margin = 2.6f, bay = 2.7f;
        var b = r.Bounds.Metres;
        var clear = Mouths(r);
        bool alongX = b.Width >= b.Length;
        float length = alongX ? b.Width : b.Length, width = alongX ? b.Length : b.Width;
        int rows = (int)((width - 2 * margin + aisle) / (deep + aisle)), bays = (int)((length - 2 * margin - aisle) / 2 / bay), n = 0;
        float first = (width - rows * deep - (rows - 1) * aisle) / 2;
        for (int i = 0; i < rows; i++) for (int half = 0; half < 2; half++)
        {
            if (_rng.Chance(0.12f)) continue; // somebody has cleared this one out
            float w0 = first + i * (deep + aisle), l0 = half == 0 ? length / 2 - aisle / 2 - bays * bay : length / 2 + aisle / 2;
            // A rack in front of a door gets shorter from its outer end.
            for (int k = bays; k > 0; k--)
            {
                float s0 = half == 0 ? l0 + (bays - k) * bay : l0, s1 = s0 + k * bay;
                var foot = alongX ? new Area(b.X0 + s0, b.Z0 + w0, b.X0 + s1, b.Z0 + w0 + deep) : new Area(b.X0 + w0, b.Z0 + s0, b.X0 + w0 + deep, b.Z0 + s1);
                if (clear.Any(c => c.Touches(foot)) || !r.HoldsAll(foot.Grow(1.3f))) continue;
                _plan.Fixtures.Add(new($"{r.Id}_rack_{++n}", "rack", r, foot, 4.6f, alongX ? 1 : 0));
                break;
            }
        }
        if (n < 3) throw new Stuck("racks");
    }
}
