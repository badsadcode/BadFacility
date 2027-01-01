namespace BadFacility.Core;

/// <summary>
/// Locked rooms. Their squares are taken before anything else is planned, and they are the first to be put on their storey. The planner then
/// works as always, and when it comes to a room that is locked, it does not look for a place but joins the room where it stands: with a door
/// if a suitable room lies right beside it, otherwise with a corridor.
/// </summary>
public sealed partial class Planner
{
    /// <summary>Longer than corridors usually are, because a locked room does not come closer.</summary>
    private const int LongestToLocked = 130;

    private readonly Dictionary<string, RoomLock> _locks;
    /// <summary>What joins them to each other.</summary>
    private readonly KeptWays[] _between;
    /// <summary>The sides of the shaft where the lift can have its doors on every storey it reaches.</summary>
    private readonly List<int> _fronts = [];

    private bool Locked(string job) => _locks.ContainsKey(Named(job, _level));
    private static bool Within((string Id, string Job, int Level, int Span) room, int level) => level <= room.Level && level > room.Level - room.Span;

    /// <summary>Takes the squares of all locked rooms, and settles what follows from them for the whole station.</summary>
    /// <param name="liftTo">The lowest storey the lift would reach.</param>
    /// <returns>The lowest storey it can reach.</returns>
    private int Reserve(int liftTo)
    {
        var rooms = Held();
        if (!rooms.Any(r => r.Job == _purpose.Round.Job)) { ReserveAtrium(); rooms = Held(); }
        // An atrium takes more storeys than the plain round hall, and its lock says how many.
        List<(string Id, string Job, int Level, int Span)> Held() => [.. _purpose.Lockable(_recipe.Size, _recipe.Depth).Where(r => _locks.ContainsKey(r.Id)).Select(r => _locks[r.Id].Storeys > 0 ? r with { Span = _locks[r.Id].Storeys } : r)];
        foreach (var r in rooms)
            for (int level = r.Level - r.Span + 1; level <= Math.Min(r.Level, _taken.Length - 1); level++)
                for (int x = _locks[r.Id].X; x < _locks[r.Id].Bounds.X1; x++) for (int z = _locks[r.Id].Z; z < _locks[r.Id].Bounds.Z1; z++) _taken[level].Add((x, z));
        foreach (var kept in _between)
        {
            int level = rooms.First(r => r.Id == kept.Rooms[0]).Level;
            if (level < _taken.Length) foreach (var c in kept.Corridors) foreach (var square in new Room("", "", "", c.Kind, 0, c.Height).FillOutline(c.Corners).Cells.Keys) _taken[level].Add(square);
        }

        // The round hall stays on its storey.
        if (rooms.FirstOrDefault(r => r.Job == _purpose.Round.Job) is { Id: not null } round) _roundOn = round.Level;
        else if (_roundOn > 0)
        {
            var free = Enumerable.Range(2, _recipe.Depth - 1).Where(HasSpaceForRound).ToList();
            if (!free.Contains(_roundOn)) _roundOn = free.FirstOrDefault();
        }

        // All doors of the lift are on the same side of the shaft, so one locked lobby decides for all storeys.
        const int half = LiftShaft / 2;
        var shaft = new Rect(-half, -half, half + 1, half + 1);
        bool Fits(int way, int level)
        {
            var others = rooms.Where(r => Within(r, level) && r.Id != Named("lift_lobby", level)).Select(r => _locks[r.Id].Bounds).ToList();
            if (others.Any(o => o.Touches(shaft.Grow(1)))) return false;
            if (_locks.TryGetValue(Named("lift_lobby", level), out var lobby)) return Faces(shaft, lobby.Bounds, way);
            var (deep, broad) = level == 1 ? (13, 15) : (11, 13); // the smallest lobbies
            for (int start = -half - broad + 9; start <= half - 8; start++)
            {
                var r = way switch { 0 => new Rect(half + 2, start, half + 2 + deep, start + broad), 1 => new Rect(start, half + 2, start + broad, half + 2 + deep), 2 => new Rect(-half - 1 - deep, start, -half - 1, start + broad), _ => new Rect(start, -half - 1 - deep, start + broad, -half - 1) };
                if (!others.Any(o => o.Touches(r.Grow(1)))) return true;
            }
            return false;
        }
        if (rooms.Any(r => r.Level > 1 && r.Id == Named("lift_lobby", r.Level))) liftTo = _recipe.Depth;
        for (; ; liftTo = 1)
        {
            _fronts.AddRange(Enumerable.Range(0, 4).Where(way => Enumerable.Range(1, liftTo).All(level => Fits(way, level))));
            if (_fronts.Count > 0) return liftTo;
            if (liftTo == 1) throw new Stuck("the lift between locked rooms");
        }
    }

    /// <summary>Whether a rectangle stands right beside another, with half a metre of rock between them.</summary>
    private static bool Faces(Rect p, Rect q, int way) => way switch { 0 => q.X0 == p.X1 + 1, 1 => q.Z0 == p.Z1 + 1, 2 => q.X1 == p.X0 - 1, _ => q.Z1 == p.Z0 - 1 };

    /// <summary>Where an opening could go straight through the wall between two rooms that already stand.</summary>
    private List<(int Way, int Square)> Beside(Room a, Room b, WayKind kind, bool narrow = false, bool wide = false)
    {
        var spots = new List<(int, int)>();
        int reach = Reach(Dimensions(kind, narrow, wide).Width + 0.4f);
        for (int way = 0; way < 4; way++)
        {
            Rect p = a.Bounds, q = b.Bounds;
            if (!Faces(p, q, way)) continue;
            var (low, high) = way % 2 == 0 ? (Math.Max(p.Z0, q.Z0), Math.Min(p.Z1, q.Z1)) : (Math.Max(p.X0, q.X0), Math.Min(p.X1, q.X1));
            bool Middle(Room r, int c) => !r.Circular && r.Kind != RoomKind.Shaft || c == (way % 2 == 0 ? r.Bounds.Z0 + r.Bounds.Z1 - 1 : r.Bounds.X0 + r.Bounds.X1 - 1) / 2;
            for (int c = low + reach; c < high - reach; c++)
                if (Middle(a, c) && Middle(b, c) && Roomy(a, way, c, kind, narrow, wide) && Roomy(b, way + 2 & 3, c, kind, narrow, wide)) spots.Add((way, c));
        }
        return spots;
    }

    /// <summary>
    /// Puts all locked rooms of this storey in their places, with the ways between them. They may still hang in the rock, in one or more
    /// groups. Each is joined to the rest when its turn comes.
    /// </summary>
    private void SettleLocked()
    {
        var here = _purpose.Lockable(_recipe.Size, _recipe.Depth).Where(r => r.Level == _level).ToDictionary(r => r.Id, r => r.Job);
        foreach (var held in _locks.Values.Where(l => here.ContainsKey(l.Room))) Settle(NewRoom(here[held.Room], held.Room), held.Bounds, held.Corners);
        foreach (var kept in _between.Where(w => here.ContainsKey(w.Rooms[0])))
        {
            var lanes = kept.Corridors.Select(c => Take(Lane(c))).ToList();
            foreach (var d in kept.Doors)
            {
                Room a = End(d.A), b = End(d.B);
                _plan.Add(new Way(NextId(d.Kind), d.Kind, a, b, new(d.X, d.Z), d.Facing, d.Width, d.Height)
                {
                    Sill = d.Kind == WayKind.Window ? WindowSill : 0, State = d.State, Circuit = d.Circuit, Release = d.Circuit is null ? null : a.Job == _purpose.Prize.Job ? a : b,
                });
            }
            Room End(string name) => name[0] == '#' ? lanes[int.Parse(name[1..])] : _plan.Room(name);
        }
    }

    private Room Lane(KeptCorridor c) => new Room(c.Kind == RoomKind.Vent ? "vent_1" : $"corridor_{++_corridors}", c.Kind == RoomKind.Vent ? "vent" : "corridor", "technical", c.Kind, FloorOf(_level), c.Height) { Level = _level, Dice = c.Dice }.FillOutline(c.Corners);

    /// <summary>
    /// All rooms of this storey that hang together with this one. The way does not lead through the prize, whose door waits for the generator,
    /// and vents do not count.
    /// </summary>
    private List<Room> Group(Room start)
    {
        var group = new List<Room> { start };
        for (int i = 0; i < group.Count; i++)
        {
            if (i > 0 && group[i].Job == _purpose.Prize.Job) continue;
            foreach (var w in _plan.WaysOf(group[i]))
                if (w.Kind is WayKind.Door or WayKind.Open && w.Level == _level && w.Other(group[i]) is { } other && other.Kind != RoomKind.Shaft && !group.Contains(other)) group.Add(other);
        }
        return group;
    }

    /// <summary>Joins a locked room, and with it its group, to the station.</summary>
    /// <param name="parent">The room from which one should come in. Where that is impossible, another one of its group takes its place.</param>
    private Room Join(Room parent, Room room, WayKind kind, string? circuit, bool narrow, bool wide)
    {
        // A window needs exactly this neighbour, and a lift does not go round corners.
        if (kind is WayKind.Window or WayKind.Landing)
        {
            if (_plan.WaysOf(room).Any(w => w.Kind == kind)) return room;
            var spots = Beside(parent, room, kind);
            if (spots.Count == 0) throw new Stuck("the locked " + room.Job);
            var (way, square) = _rng.Pick(spots);
            Open(parent, room, way, square, kind);
            return room;
        }
        var from = Group(parent);
        if (from.Contains(room)) return room;
        bool Use(Room r) => r.Kind == RoomKind.Room && r.Hole is null && r.Job != _purpose.Prize.Job;
        var pairs = (from a in @from where a == parent || Use(a) from b in Group(room) where b == room || Use(b) orderby a == parent && b == room ? 0 : 1, System.Numerics.Vector2.Distance(a.Middle, b.Middle) select (a, b)).ToList();
        foreach (var (a, b) in pairs)
        {
            bool asWished = a == parent && b == room;
            var spots = asWished ? Beside(a, b, kind, narrow, wide) : Beside(a, b, WayKind.Door);
            if (spots.Count == 0) continue;
            var (way, square) = _rng.Pick(spots);
            if (asWished) Open(a, b, way, square, kind, circuit, narrow, wide: wide); else Open(a, b, way, square, WayKind.Door, b == room ? circuit : null);
            return room;
        }
        foreach (var (a, b) in pairs.Take(room.Circular ? 8 : 5)) if (Lane(a, b)) return room;
        throw new Stuck("a way to the locked " + room.Job);

        bool Lane(Room a, Room b)
        {
            bool Dig() => Corridor(a, b, LongestToLocked, b == room ? circuit : null, sure: true);
            // Such a corridor is often long, and with the width of a round hall behind it one could shoot too far.
            return room.Circular ? Trial([], () => { if (!Dig()) throw new Stuck("a corridor"); }, room) : Dig();
        }
    }
}
