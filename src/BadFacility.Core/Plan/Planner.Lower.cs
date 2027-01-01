using System.Numerics;

namespace BadFacility.Core;

/// <summary>
/// The storeys below the first one. Each is reached by a big staircase with its own hall, and has a ladder somewhere else that leads back
/// up, so that whoever holds the stairs does not hold everybody below. Down here are the big spaces: open halls, halls full of racks,
/// and one round hall that is two storeys high, or more if it is an atrium.
/// </summary>
public sealed partial class Planner
{
    /// <summary>From one floor down to the next, in metres.</summary>
    public const float Storey = 8;
    /// <summary>The balcony around a round hall lies on the storey above.</summary>
    public const float RingWidth = 2.3f;
    /// <summary>From the uppermost balcony of a round hall to its ceiling.</summary>
    private const float TopHeight = 5.6f;
    private enum Big { Open, Racks, Round }
    /// <summary>The lowest storey the lift reaches, and the one with the round hall, or 0.</summary>
    private int _liftTo = 1, _roundOn;

    private const float LowerHeight = 6.6f, FlightWidth = 3.5f, FlightRun = 7, BalconyDepth = 4;

    /// <summary>Walls that a flight of stairs leans on: no opening can be there.</summary>
    private readonly List<(Room Room, int Way, float From, float To)> _shut = [];

    /// <param name="from">Rooms of the storey above that a staircase may start from.</param>
    private void Lower(int level, List<Room> from)
    {
        _level = level;
        SettleLocked();
        // The lift comes first, because nothing may stand in front of its doors. All stops below lie on the same side of the car.
        int front = _plan.Ways.First(w => w.Kind == WayKind.Landing).Facing;
        var lobby = level > _liftTo ? null : Attach(_plan.Room("lift_shaft"), NewRoom("lift_lobby"), (11, 14), (13, 19), WayKind.Landing, also: (_, way) => way == front);
        var stairs = Staircase(level, from);
        _level = level;
        // Behind the stairs comes a big space, directly or after a corridor.
        var rooms = new List<Room>();
        var start = stairs;
        bool Stays(Big kind) => Locked((kind switch { Big.Open => _purpose.Hall, Big.Racks => _purpose.Racks, _ => _purpose.Round }).Job);
        var other = _rng.Chance(0.5f) ? Big.Open : Big.Racks;
        if (Stays(Big.Open) || Stays(Big.Racks)) other = Stays(Big.Open) ? Big.Open : Big.Racks;
        var kinds = level == _roundOn ? new List<Big> { Big.Round, other } : [Big.Open, Big.Racks];
        _rng.Shuffle(kinds);
        // A locked hall gets a corridor that finds its way there. One that only runs straight ahead would end in the rock.
        if (_rng.Chance(0.35f) && !Stays(kinds[0])) rooms.Add(start = Attach(stairs, NewCorridor(3.8f), (11, 21), (MainCorridor, MainCorridor), WayKind.Open));
        var first = Space(kinds[0], start);
        // Two big rooms side by side share a door; sometimes a corridor lies between them.
        var between = _rng.Chance(0.45f) && !Stays(kinds[1]) ? Attach(first, NewCorridor(3.8f), (9, 17), (MainCorridor, MainCorridor), WayKind.Door) : first;
        if (between != first) rooms.Add(between);
        var second = Space(kinds[1], between);
        rooms.AddRange([first, second]);

        var sides = _purpose.Sides.ToList();
        _rng.Shuffle(sides);
        foreach (var wish in LockedFirst(sides, _rng.Whole(2, 3))) rooms.Add(Attach(_rng.Pick(rooms), wish));
        if (lobby is not null)
        {
            if (!Group(lobby).Contains(first) && !JoinTo(lobby, rooms.Where(r => r.Kind == RoomKind.Room))) throw new Stuck("a corridor to the lift");
            rooms.Add(lobby);
        }
        if (_rng.Chance(_recipe.Loops)) { var (a, b) = (_rng.Pick(rooms), _rng.Pick(rooms)); if (a != b && a.Kind == RoomKind.Room && b.Kind == RoomKind.Room) Corridor(a, b); }

        LadderUp(level, stairs, rooms, from);
        _level = level;
        if (level == _prizeOn) Prize(rooms, [stairs, .. lobby is null ? Array.Empty<Room>() : [lobby], _plan.Room(Named("ladder_shaft", level))]);
        if (new[] { first, second }.FirstOrDefault(r => r.Circular) is { } round) { if (round.Atrium) Balconies(round); else Ring(round, from); }
        _level = level;
        JoinLocked(rooms);
        _lowest = [.. rooms.Where(r => r.Kind == RoomKind.Room)];
    }

    private List<Room> _lowest = [];

    /// <summary>The floor of the room with the prize.</summary>
    private int _prizeOn = 1;

    /// <summary>It is the same in every attempt, and never a floor too high up for the walk that is asked for. A locked prize stays on its floor, whatever the seed says.</summary>
    private int PrizeLevel()
    {
        if (_purpose.Lockable(_recipe).FirstOrDefault(r => r.Job == _purpose.Prize.Job && _locks.ContainsKey(r.Id)) is { Id: not null } held) return held.Level;
        return _recipe.PrizeFloor switch { "deepest" => _recipe.Depth, "any" => Rng.For(_recipe.Seed, "prize").Whole(Enumerable.Range(1, _recipe.Depth).First(l => _recipe.PrizeWalk <= Recipe.LongestWalkOn(l)), _recipe.Depth), _ => 1 };
    }

    /// <summary>Puts the room with the prize as far as possible from all ways down. It is no part of the pool, because nobody may walk through it.</summary>
    private void Prize(List<Room> rooms, Room[] waysDown)
    {
        foreach (var parent in rooms.Where(r => r.Kind == RoomKind.Room && !waysDown.Contains(r)).OrderByDescending(r => waysDown.Min(w => Vector2.Distance(w.Middle, r.Middle))).ToList())
        {
            try { Attach(parent, _purpose.Prize, "main").Roles.Add("prize"); return; }
            catch (Stuck) { }
        }
        throw new Stuck("the prize");
    }

    /// <summary>Shapes rooms and fills the big ones. Only when all storeys stand, because each may still open a door into the one above it.</summary>
    private void FinishLower()
    {
        foreach (var r in _plan.Rooms.Where(r => r.Level > 1 && r.Kind == RoomKind.Room && r.Hole is null && !r.Circular && r.Job != "stairwell" && (r.Roles.Count == 0 || r.Roles.Contains("prize"))).ToList()) Shape(r);
        foreach (var r in _plan.Rooms.Where(r => r.Roles.Contains("arena")))
        {
            Bevel(r, 1 / 3f, Needs(r));
            if (_purpose.HallHolds == "turbines") Turbines(r); else Pillars(r);
        }
        foreach (var r in _plan.Rooms.Where(r => r.Roles.Contains("storage"))) { Bevel(r, 0.2f, Needs(r)); Racks(r); }
    }

    /// <param name="another">Whether it comes in addition to the two that every lower storey has.</param>
    private Room Space(Big kind, Room parent, bool another = false)
    {
        if (kind == Big.Round) return RoundHall(parent);
        var wish = kind == Big.Open ? _purpose.Hall : _purpose.Racks;
        // A round wall has no space for a wide opening.
        var room = Attach(parent, NewRoom(wish.Job, another ? FreeId(wish.Job) : null), wish.Along, wish.Across, kind == Big.Open ? WayKind.Open : WayKind.Door, wide: kind == Big.Open && parent.Kind == RoomKind.Room && !parent.Circular);
        return room;
    }

    /// <summary>A round hall that takes its place on two storeys or more. Its machine comes along with it, see Settle.</summary>
    private Room RoundHall(Room parent) => Attach(parent, NewRoom(_purpose.Round.Job), (33, 39), (1, 1), WayKind.Door, also: (r, _) => Free(r.Grow(1), _level - 1));

    private void Machine(Room hall)
    {
        float height = _purpose.Machine switch { "tank" => 6.4f, "missile" => 11.6f, "cistern" => 7.2f, _ => 9.4f };
        // In an atrium it ends above the heads of those on the uppermost balcony, and nobody can step onto it from there.
        if (hall.Atrium) height = (hall.Span - 1) * Storey + (_purpose.Machine == "missile" ? 3.6f : 3.2f);
        _plan.Fixtures.Add(new($"{hall.Id}_{_purpose.Machine}", _purpose.Machine, hall, Area.Around(hall.Middle, _purpose.MachineWidth, _purpose.MachineWidth), height, Rng.For(hall.Dice, "machine").Whole(0, 3)));
    }

    /// <summary>A corridor to one of the nearest three rooms, because a long one seldom finds a way through.</summary>
    private bool JoinTo(Room room, IEnumerable<Room> others, int longest = 90) =>
        others.OrderBy(o => Vector2.Distance(o.Middle, room.Middle)).Take(3).ToList().Any(other => Trial([], () => { if (!Corridor(room, other, longest)) throw new Stuck("a corridor"); }));

    /// <summary>How far the straight inner edge of the balcony is from the middle of a round hall, on the four sides where the wall is flat too.</summary>
    public static float RingEdge(Room r) => r.Bounds.Metres.Width / 2 * (r.Radius - RingWidth) / r.Radius;

    /// <summary>
    /// A balcony around a round hall, with a door on the storey above and a ladder down to the floor. Where no corridor finds a way to it,
    /// it has two ladders instead if there is space for them. A hall with doors on all sides has no balcony.
    /// </summary>
    private void Ring(Room hall, List<Room> above)
    {
        _level = hall.Level - 1;
        bool door = JoinTo(hall, above, longest: 120);
        // Ladders hang where no door is, neither above nor below.
        var free = Enumerable.Range(0, 4).Where(d => !_plan.WaysOf(hall).Any(w => (w.Into(hall) + 2 & 3) == d)).ToList();
        if (free.Count == 0) { if (door) throw new Stuck("the ladder of a balcony"); return; }
        _plan.Fixtures.Add(new($"{hall.Id}_ring", "ring", hall, hall.Bounds.Metres, 0.2f, 0) { Above = Storey });
        _rng.Shuffle(free);
        foreach (int facing in free.Take(door ? 1 : 2))
        {
            var at = hall.Middle + Compass.Flat(facing) * (RingEdge(hall) - 0.08f);
            string id = hall.Id + (facing == free[0] ? "_ladder" : "_ladder_b");
            _plan.Climbs.Add(new(id, false, hall, hall, Geo.Flat(at, hall.Floor), Geo.Flat(at, hall.Floor + Storey), facing));
        }
    }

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
        // The atrium does not come closer, so the stairs to its floor begin near it.
        if (level == _roundOn && _locks.TryGetValue(Named(_purpose.Round.Job, level), out var goal) && goal.Storeys > 0) candidates = [.. candidates.OrderBy(c => Vector2.Distance(c.Middle, goal.Bounds.Metres.Middle))];
        // Where none of them has space beside it, a corridor leads to a place that has.
        IEnumerable<Room> Parents()
        {
            foreach (var c in candidates) yield return c;
            foreach (var c in candidates)
            {
                Room lane;
                try { lane = Attach(c, NewCorridor(3.8f), (9, 25), (MainCorridor, MainCorridor), WayKind.Open); }
                catch (Stuck) { continue; }
                yield return lane;
                yield break;
            }
        }
        foreach (var parent in Parents())
        {
            var hall = new Room(Named("stairwell", level), "stairwell", "entrance", RoomKind.Room, FloorOf(level), Storey + 4) { Level = level, Span = 2 };
            // Asked at once, because this is the storey above: whoever plans the lower one anew would find the same rooms in line again.
            if (!Trial([], () => Attach(parent, hall, (30, 30), (across, across), WayKind.Open, middle: true, also: (r, _) => Free(r.Grow(1), level)))) continue;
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
            if (JoinTo(top, above)) return;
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

    /// <summary>Rows of turbines, with space to walk around each.</summary>
    private void Turbines(Room r)
    {
        const float long_ = 9, wide = 3.2f, apart = 3.4f;
        var b = r.Bounds.Metres;
        var clear = Mouths(r);
        bool alongX = b.Width >= b.Length;
        float length = alongX ? b.Width : b.Length, width = alongX ? b.Length : b.Width;
        int rows = Math.Max(1, (int)((width - 4) / (wide + apart))), each = Math.Max(1, (int)((length - 3) / (long_ + 3))), n = 0;
        for (int i = 0; i < rows; i++) for (int k = 0; k < each; k++)
        {
            var at = new Vector2((k + 0.5f) * length / each, (i + 0.5f) * width / rows);
            var foot = Area.Around(alongX ? new(b.X0 + at.X, b.Z0 + at.Y) : new(b.X0 + at.Y, b.Z0 + at.X), alongX ? long_ : wide, alongX ? wide : long_);
            if (!clear.Any(c => c.Touches(foot.Grow(0.3f))) && r.HoldsAll(foot.Grow(1.3f))) _plan.Fixtures.Add(new($"{r.Id}_turbine_{++n}", "turbine", r, foot, 3.4f, alongX ? 0 : 1));
        }
        if (n == 0) throw new Stuck("turbines");
    }

    /// <summary>Rows of high racks. The aisles are wide enough for the widest enemy, and one runs across the middle.</summary>
    private void Racks(Room r)
    {
        const float deep = 1.3f, aisle = 3.0f, margin = 2.6f, bay = 2.7f;
        var b = r.Bounds.Metres;
        var clear = Mouths(r);
        var rng = Rng.For(r.Dice, "racks");
        bool alongX = b.Width >= b.Length;
        float length = alongX ? b.Width : b.Length, width = alongX ? b.Length : b.Width;
        int rows = (int)((width - 2 * margin + aisle) / (deep + aisle)), bays = (int)((length - 2 * margin - aisle) / 2 / bay), n = 0;
        float first = (width - rows * deep - (rows - 1) * aisle) / 2;
        for (int i = 0; i < rows; i++) for (int half = 0; half < 2; half++)
        {
            if (rng.Chance(0.12f)) continue; // somebody has cleared this one out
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
