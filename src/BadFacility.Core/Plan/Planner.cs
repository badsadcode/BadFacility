using System.Numerics;

namespace BadFacility.Core;

/// <summary>
/// Turns a recipe into a plan of both halves.
/// The order is that of section 4.2 in docs/design.md: shafts first, then the rooms around them, then the ways round, then the buildings
/// above the same shafts, then the proof. When a step finds no room, or the proof fails, the layout is thrown away and the next one is tried.
/// </summary>
public sealed partial class Planner
{
    private const int MostLayouts = 1500, MostLower = 96;
    /// <summary>For all lower storeys together. Stations without locks need a tenth of it; locked rooms can make a station impossible, and that should not take minutes.</summary>
    private const int MostLowerInAll = 8000;
    private const int MostWings = 64;
    // Widths in squares of 0.5 m. All are odd, so that the middle of a corridor is the middle of a square, as with doors.
    private const int MainCorridor = 9, SideCorridor = 7, VentWidth = 5, LiftShaft = 11, LadderShaft = 5;

    private sealed class Stuck(string why) : Exception(why);

    private readonly Plan _plan;
    private readonly Recipe _recipe;
    private Rng _rng;
    /// <summary>Squares that are used, for each storey.</summary>
    private readonly HashSet<(int X, int Z)>[] _taken;
    /// <summary>The storey that is being planned.</summary>
    private int _level = 1;
    private int _corridors, _doors, _vents;
    /// <summary>The numbers for the wings of each storey, or null while there are none yet.</summary>
    private readonly Func<int, Rng>? _wings;
    private readonly Purpose _purpose;
    private readonly int _layout;
    private readonly int[] _lower;

    /// <param name="surface">Only for a test: other random numbers for the surface half. They must not change anything below.</param>
    public static Plan Make(Recipe recipe, ulong? surface = null)
    {
        recipe.Check();
        if (recipe.Sunken) return SunkenPlanner.Make(recipe);
        var rejected = new SortedDictionary<string, int>();
        (Plan? Plan, string Why) Try(int layout, int[] lower, int? wings = null)
        {
            string why;
            try
            {
                var plan = new Planner(recipe, layout, lower, surface ?? recipe.Seed, wings)._plan;
                plan.Checks = PlanProof.Run(plan);
                if (plan.Checks.All(c => c.Passed)) return (plan, "");
                why = "proof: " + plan.Checks.First(c => !c.Passed).Id;
            }
            catch (Stuck e) { why = "no room for " + e.Message; }
            return (null, wings is not null ? "wings, " + why : lower.Length > 0 ? $"storey {lower.Length + 1}, {why}" : why);
        }
        // Tries several at once, but always takes the first good one in order, so the number of processors changes nothing.
        (Plan? Plan, int Index) FirstOf(int from, int most, Func<int, (Plan?, string)> attempt, int together = 32)
        {
            int batch = Math.Clamp(Environment.ProcessorCount, 4, together);
            for (; from < most; from += batch)
            {
                var results = new (Plan? Plan, string Why)[Math.Min(batch, most - from)];
                Parallel.For(0, results.Length, i => results[i] = attempt(from + i));
                for (int i = 0; i < results.Length; i++)
                {
                    if (results[i].Plan is { } plan) return (plan, from + i);
                    rejected[results[i].Why] = rejected.GetValueOrDefault(results[i].Why) + 1;
                }
            }
            return (null, most);
        }
        int tried = 0;
        for (int next = 0; next < MostLayouts && tried < MostLowerInAll;)
        {
            // First a good first floor on its own, then one storey after the other that suits those above it. That is much quicker than
            // hoping for all at once.
            var (plan, layout) = FirstOf(next, MostLayouts, i => Try(i, []));
            next = layout + 1;
            int[] lower = [];
            while (plan is not null && lower.Length + 1 < recipe.Depth)
            {
                var good = lower;
                (plan, int index) = FirstOf(0, MostLower, i => Try(layout, [.. good, i]));
                tried += index;
                lower = [.. good, index];
            }
            if (plan is not null && recipe.Size != "small") (plan, _) = FirstOf(0, MostWings, i => Try(layout, lower, i), together: 4); // nearly always the first one fits
            if (plan is null) continue;
            Sight.Fill(plan);
            foreach (var (k, n) in rejected) plan.Rejected[k] = n;
            return plan;
        }
        throw new NoLayoutException(recipe.Seed, rejected, recipe.Locks.Count(l => l.State != LockState.New), recipe.PrizeWalk);
    }

    /// <param name="lower">A number for each storey below the first. Those that are not decided yet are missing, and the station ends above them.</param>
    /// <param name="wings">A number for all wings together, or null for the heart of the station alone.</param>
    private Planner(Recipe recipe, int layout, int[] lower, ulong surface, int? wings = null)
    {
        int depth = lower.Length + 1;
        (_recipe, _plan, _purpose) = (recipe, new Plan(recipe), Purpose.Get(recipe.Purpose));
        (_layout, _lower) = (layout, lower);
        // Those that somebody has only just locked do not count yet: this station was there before them.
        _locks = recipe.Locks.Where(l => l.State != LockState.New).ToDictionary(l => l.Room);
        _between = [.. recipe.Ways.Where(w => w.State != LockState.New)];
        if (wings is { } attempt) _wings = level => Rng.For(recipe.Seed, $"wings {layout} {string.Join(' ', lower)} {attempt} {level}");
        _taken = [.. Enumerable.Range(0, depth + 1).Select(_ => new HashSet<(int, int)>())];
        // Each half draws from its own numbers, so switching one on never moves a wall of the other.
        _rng = Rng.For(recipe.Seed, $"underground {layout}");
        // Things that concern several storeys are the same however many of them stand already.
        var deep = Rng.For(recipe.Seed, $"deep {layout}");
        int liftTo = deep.Chance(0.8f) ? recipe.Depth : 1;
        if (recipe.Depth > 1) _roundOn = deep.Whole(2, recipe.Depth);
        // Storeys that are not planned yet have to count here too, or the first floor would change when they come.
        _liftTo = Math.Min(Reserve(liftTo), depth);
        _prizeOn = PrizeLevel();
        Underground(depth, level => Rng.For(recipe.Seed, $"below {layout} {string.Join(' ', lower.Take(level - 1))}"));
        _level = 1;
        Surface(Rng.For(surface, $"surface {layout}"));
        Wire();
        Furnisher.Fill(_plan);
    }

    // ---------------------------------------------------------------- the underground half

    private void Underground(int depth, Func<int, Rng> below)
    {
        float deep = _plan.FloorBelow;
        // The lift is the origin of everything. Its shaft goes through both halves, and in most stations down to the lowest storey.
        int half = LiftShaft / 2;
        float pit = FloorOf(_liftTo);
        var shaft = Take(new Room("lift_shaft", "lift_shaft", "entrance", RoomKind.Shaft, pit, Plan.Sill + 3.6f - pit) { Level = _liftTo, Span = _liftTo + 1 }.Fill(new Rect(-half, -half, half + 1, half + 1)));
        for (int level = 2; level <= _liftTo; level++) Take(shaft, level);
        SettleLocked();

        var lobby = Attach(shaft, NewRoom("lift_lobby"), (13, 17), (15, 23), WayKind.Landing, also: (_, way) => _fronts.Contains(way));
        // The guard post stands in the way of everybody, or beside the corridor with an eye on it.
        Room guard, spine;
        // A corridor towards a hall that does not come to its end would lead nowhere, so then there is none.
        bool hallStays = Locked("generator_hall"), inLine = _rng.Chance(0.5f) || hallStays;
        if (inLine)
        {
            guard = Attach(lobby, NewRoom("guard_post"), (9, 13), (11, 15), WayKind.Door);
            spine = !hallStays && _rng.Chance(0.6f) ? Attach(guard, NewCorridor(3.6f), (9, 25), (MainCorridor, MainCorridor), WayKind.Open) : guard;
        }
        else
        {
            spine = Attach(lobby, NewCorridor(3.6f), (15, 27), (MainCorridor, MainCorridor), WayKind.Open);
            guard = Attach(spine, NewRoom("guard_post"), (9, 13), (11, 15), WayKind.Door);
        }

        var hall = _rng.Chance(0.5f)
            ? Attach(spine, NewRoom("generator_hall"), (27, 35), (23, 29), WayKind.Door)
            : Attach(spine, NewRoom("generator_hall"), (23, 29), (27, 35), WayKind.Door);

        // The control room looks into the hall. With luck it also has a door there; otherwise it gets a way round.
        var control = Attach(hall, NewRoom("control_room"), (11, 14), (13, 19), WayKind.Window);
        bool HasDoor() => _plan.WaysOf(control).Any(w => w.Kind is WayKind.Door or WayKind.Open);
        if (_rng.Chance(0.35f) && !HasDoor()) TryDoor(hall, control);

        // Side rooms hang on whatever is there. The order is random, which changes who gets the good places.
        Room? ladderRoom = null, store = null, lab = null;
        var jobs = new List<string> { "ladder", "store" };
        if (_prizeOn == 1) jobs.Add("lab");
        _rng.Shuffle(jobs);
        // Whoever asks for a long walk gets the prize last, at a room that is not beside the generator hall.
        bool far = _recipe.PrizeWalk > 0 && jobs.Remove("lab");
        if (far) jobs.Add("lab");
        foreach (string job in jobs)
            switch (job)
            {
                case "ladder":
                {
                    var from = _rng.Pick(new[] { hall, hall, control, store ?? hall });
                    if (!Locked("shaft_room") && _rng.Chance(0.6f)) from = Attach(from, NewCorridor(3.3f), (9, 23), (SideCorridor, SideCorridor), WayKind.Door);
                    ladderRoom = Attach(from, NewRoom("shaft_room"), (10, 13), (10, 14), from.Kind == RoomKind.Corridor ? WayKind.Open : WayKind.Door);
                    break;
                }
                case "store":
                    store = Attach(_rng.Pick(new[] { spine, guard, lobby, control, ladderRoom ?? hall }), NewRoom("store"), (11, 16), (12, 19), WayKind.Door);
                    break;
                default:
                    lab = Attach(_rng.Pick(far ? [lobby, guard, store!, ladderRoom!] : new[] { hall, spine, ladderRoom ?? hall, hall }), _purpose.Prize, "main");
                    break;
            }

        var well = Attach(ladderRoom!, new Room("ladder_shaft", "ladder_shaft", "technical", RoomKind.Shaft, deep, _recipe.FloorDepth + Plan.Sill) { Span = 2 }, (LadderShaft, LadderShaft), (LadderShaft, LadderShaft), WayKind.Open, narrow: true);

        // One or two rooms that show what this place was for. Where they find no wall, it does without.
        var extras = _purpose.Extras.ToList();
        _rng.Shuffle(extras);
        var more = new List<Room>();
        // Where the prize lies deeper, one more of them takes its place.
        foreach (var wish in LockedFirst(extras, _rng.Whole(1, 2) + (_prizeOn == 1 ? 0 : 1))) try { more.Add(Attach(_rng.Pick(new[] { spine, lobby, ladderRoom!, guard }), wish)); } catch (Stuck) when (!Locked(wish.Job)) { }

        // A control room without any door is a museum piece.
        if (!HasDoor() && !Corridor(control, _rng.Pick(new[] { guard, lobby, spine, store! }))) throw new Stuck("a corridor to the control room");

        // One way round is a must: the hall needs two doors that lead to each other without crossing it.
        for (int i = 0; i < 4 && !PlanProof.OnLoop(_plan, hall); i++)
        {
            var before = _rng.Pick(new[] { guard, lobby, spine, store! });
            var after = _rng.Pick(new[] { ladderRoom!, control, hall });
            if (before != after) Corridor(before, after);
        }
        if (!PlanProof.OnLoop(_plan, hall)) throw new Stuck("a way round");
        if (_rng.Chance(_recipe.Loops)) { var (a, b) = (_rng.Pick(new[] { guard, lobby, store! }), _rng.Pick(new[] { ladderRoom!, control, store! })); if (a != b) Corridor(a, b); }

        // The vent: a short cut into the hall for whatever is low and wide. Never into the laboratory, whose door would be a joke then.
        var ends = new List<Room> { store!, ladderRoom!, guard, control, lobby };
        _rng.Shuffle(ends);
        if (!_plan.Rooms.Any(r => r.Kind == RoomKind.Vent) && !ends.Any(e => Vent(hall, e))) throw new Stuck("the vent");

        var above = new List<Room> { lobby, guard, store!, ladderRoom! };
        if (spine.Kind == RoomKind.Corridor) above.Add(spine);
        var all = above.Concat(more).ToList();
        JoinLocked(all);

        // The storeys below draw from numbers of their own.
        var own = _rng;
        for (int level = 2; level <= depth; level++) { _rng = below(level); Lower(level, above); above = _lowest; }
        if (_wings is not null) for (int level = 1; level <= depth; level++) { (_rng, _level) = (_wings(level), level); Grow(_pools[level]); }
        Room[] heart = [lobby, guard, control, store!, .. lab is null ? Array.Empty<Room>() : [lab], ladderRoom!];
        var wings = _pools[1].Where(r => r.Kind == RoomKind.Room && r != hall).Except(heart).Except(more).ToList();
        if (depth > 1) FinishLower();
        (_rng, _level) = (own, 1);

        foreach (var room in heart.Concat(more).Concat(wings)) Shape(room);
        // The hall keeps the corners where its catwalk ends.
        Bevel(hall, 0.25f, [.. Needs(hall), .. _plan.Fixtures.Where(f => f.Room == hall).Select(f => f.Foot.Grow(f.Kind == "generator" ? 1.6f : 0.9f))]);

        // The ladder hangs on a wall of its shaft that has no opening. Up there one climbs on in the same direction.
        int open = _plan.WaysOf(well).First().Into(well) + 2 & 3;
        var sides = Enumerable.Range(0, 4).Where(d => d != open).ToList();
        int facing = _rng.Pick(sides);
        var wall = well.Middle + Compass.Flat(facing) * (LadderShaft * Compass.Square / 2 - 0.12f);
        // The surface half adds the uppermost stop.
        Stop[] stops = [.. _plan.Ways.Where(w => w.Kind == WayKind.Landing).Select(w => new Stop(w.B!, w.Bottom)).OrderByDescending(s => s.Height)];
        _plan.Climbs.Add(new("lift_a", true, stops[^1].Room, lobby, new(0, pit, 0), new(0, Plan.Sill, 0), _plan.Ways.First(w => w.Kind == WayKind.Landing).Facing) { Circuit = "main", Shaft = shaft, Speed = 2, Stops = stops });
        _plan.Climbs.Add(new("ladder_a", false, well, well, Geo.Flat(wall, deep), Geo.Flat(wall, Plan.Sill), facing) { Shaft = well });
        _plan.Fixtures.Add(new("landing_a", "landing", well, Area.Before(well.Middle - Compass.Flat(facing) * (LadderShaft * Compass.Square / 2), facing, LadderShaft * Compass.Square, 1.2f), 0.1f, facing) { Above = _recipe.FloorDepth / 2 });

        hall.Roles.AddRange(["power_source", "hold"]);
        lab?.Roles.Add("prize");
        ladderRoom!.Roles.Add("escape");
        control.Roles.Add("overlook");
    }

    private float FloorOf(int level) => _plan.FloorBelow - (level - 1) * Storey;
    private static string Named(string id, int level) => level == 1 ? id : $"{id}_{level}";

    /// <summary>What every station has, whatever it is for: department and height.</summary>
    private static readonly Dictionary<string, (string Department, float Height)> Bones = new()
    {
        ["lift_lobby"] = ("entrance", 4.0f), ["guard_post"] = ("entrance", 3.4f), ["generator_hall"] = ("energy", 9.0f), ["control_room"] = ("command", 3.4f), ["shaft_room"] = ("technical", 3.6f), ["store"] = ("technical", 3.6f),
    };

    /// <summary>A room for the storey that is being planned, still without a place.</summary>
    /// <param name="id">Only for one that is not the first of its kind.</param>
    private Room NewRoom(string job, string? id = null)
    {
        id ??= Named(job, _level);
        if (job == _purpose.Round.Job)
        {
            int storeys = _locks.TryGetValue(id, out var held) ? held.Storeys : 0, span = Math.Max(2, storeys);
            var hall = new Room(id, job, _purpose.Round.Department, RoomKind.Room, FloorOf(_level), (span - 1) * Storey + TopHeight) { Level = _level, Span = span, Circular = true, Atrium = storeys > 0, Roles = { "landmark" } };
            if (hall.Atrium) hall.Roles.Add("atrium");
            return hall;
        }
        if (!Bones.TryGetValue(job, out var bone))
        {
            var wish = _purpose.Extras.Concat(_purpose.Sides).Concat([_purpose.Prize, _purpose.Hall, _purpose.Racks]).First(w => w.Job == job);
            bone = (wish.Department, wish == _purpose.Hall || wish == _purpose.Racks ? LowerHeight : wish.Height);
        }
        var room = new Room(id, job, bone.Department, RoomKind.Room, FloorOf(_level), bone.Height) { Level = _level };
        if (job == _purpose.Hall.Job) room.Roles.Add("arena");
        if (job == _purpose.Racks.Job) room.Roles.Add("storage");
        return room;
    }
    /// <summary>A room as the purpose wants it, behind a door.</summary>
    private Room Attach(Room parent, RoomWish wish, string? circuit = null) => Attach(parent, NewRoom(wish.Job), wish.Along, wish.Across, WayKind.Door, circuit);
    private Room NewCorridor(float height) => new($"corridor_{++_corridors}", "corridor", "technical", RoomKind.Corridor, FloorOf(_level), height) { Level = _level };

    /// <summary>As many wishes as asked for, but all that are locked.</summary>
    private List<RoomWish> LockedFirst(List<RoomWish> wishes, int count) => [.. wishes.OrderBy(w => Locked(w.Job) ? 0 : 1).Take(Math.Max(count, wishes.Count(w => Locked(w.Job))))];

    private Room Take(Room r) { Take(r, _level); return Add(r); }
    /// <summary>Every room gets dice of its own. A locked one brings them along.</summary>
    private Room Add(Room r)
    {
        // A storey is planned anew without those above it, so its rooms count from its own attempt.
        if (r.Dice == 0) r.Dice = _locks.TryGetValue(r.Id, out var held) ? held.Dice : (uint)Rng.Key(_recipe.Seed, $"room {_layout} {string.Join(' ', _lower.Take(Math.Max(0, r.Level - 1)))} {r.Id}");
        return _plan.Add(r);
    }
    private void Take(Room r, int level) { foreach (var c in r.Cells.Keys) _taken[level].Add(c); }

    private bool Free(Rect r) => Free(r, _level);
    private bool Free(Rect r, int level)
    {
        for (int x = r.X0; x < r.X1; x++) for (int z = r.Z0; z < r.Z1; z++) if (_taken[level].Contains((x, z))) return false;
        return true;
    }

    /// <summary>How wide an opening of each kind stays clear, how high it is, and how much wall its leaves need beside it.</summary>
    private static (float Width, float Height, float Pocket) Dimensions(WayKind kind, bool narrow, bool wide = false) => kind switch
    {
        WayKind.Door => (2.4f, 2.6f, 1.2f),
        WayKind.Landing => (3.0f, 2.7f, 1.5f),
        WayKind.Vent => (2.3f, 1.5f, 0),
        WayKind.Window => (3.4f, 1.4f, 0),
        _ => narrow ? (1.6f, 2.3f, 0) : wide ? (4.8f, 2.7f, 0) : (2.8f, 2.6f, 0),
    };

    /// <summary>
    /// Puts a new room against a wall of another, half a metre of rock between them, and an opening through it.
    /// All places where it fits are found first, then one is drawn.
    /// </summary>
    private Room Attach(Room parent, Room room, (int Min, int Max) along, (int Min, int Max) across, WayKind kind, string? circuit = null, bool narrow = false, bool wide = false, bool middle = false, Func<Rect, int, bool>? also = null)
    {
        if (_locks.ContainsKey(room.Id)) return Join(parent, _plan.Room(room.Id), kind, circuit, narrow, wide);
        int deep = _rng.Whole(along.Min, along.Max), broad = _rng.Whole(across.Min, across.Max);
        // Round halls are as wide as long, and odd, so that the middle of a side is the middle of a square.
        if (room.Circular) deep = broad = deep | 1;
        var (width, _, _) = Dimensions(kind, narrow, wide);
        int reach = Reach(width + 0.4f);
        var p = parent.Bounds;
        var places = new List<(Rect Rect, int Way, int Opening)>();
        for (int way = 0; way < 4; way++)
        {
            bool alongX = way % 2 == 0;
            int low = alongX ? p.Z0 : p.X0, high = alongX ? p.Z1 : p.X1;
            for (int start = low - broad + 2 * reach + 1; start <= high - 2 * reach - 1; start++)
            {
                var r = way switch
                {
                    0 => new Rect(p.X1 + 1, start, p.X1 + 1 + deep, start + broad),
                    1 => new Rect(start, p.Z1 + 1, start + broad, p.Z1 + 1 + deep),
                    2 => new Rect(p.X0 - 1 - deep, start, p.X0 - 1, start + broad),
                    _ => new Rect(start, p.Z0 - 1 - deep, start + broad, p.Z0 - 1),
                };
                int from = Math.Max(low, start) + reach, to = Math.Min(high, start + broad) - 1 - reach;
                // A shaft, a corridor and a round hall have their opening in the middle.
                if (parent.Kind == RoomKind.Shaft || parent.Circular) from = to = from <= (low + high - 1) / 2 && (low + high - 1) / 2 <= to ? (low + high - 1) / 2 : int.MaxValue;
                if (middle || room.Circular || room.Kind is RoomKind.Shaft or RoomKind.Corridor) { int m = start + broad / 2; if (m < from || m > to) continue; from = to = m; }
                if (from == int.MaxValue || !Free(r.Grow(1)) || also?.Invoke(r, way) == false) continue;
                for (int c = from; c <= to; c++) if (Roomy(parent, way, c, kind, narrow, wide)) places.Add((r, way, c));
            }
        }
        if (places.Count == 0) throw new Stuck(room.Job);
        var (rect, facing, opening) = _rng.Pick(places);
        Settle(room, rect);
        if (!ClearOfThings(room, facing + 2 & 3, opening * Compass.Square, Dimensions(kind, narrow, wide).Width))
        {
            var others = places.Where(p => p.Rect == rect && p.Way == facing && ClearOfThings(room, facing + 2 & 3, p.Opening * Compass.Square, Dimensions(kind, narrow, wide).Width)).ToList();
            if (others.Count == 0) throw new Stuck("a door beside the catwalk");
            opening = _rng.Pick(others).Opening;
        }
        Open(parent, room, facing, opening, kind, circuit, narrow, wide: wide);
        return room;
    }

    /// <summary>Puts a room on its squares. What it needs before any door comes along with it.</summary>
    private void Settle(Room room, Rect rect, params Corner[] corners)
    {
        Take(room.Fill(rect));
        foreach (var c in corners) room.Cut(c);
        // The catwalk, its stairs and the generator depend on nothing but the hall itself. All its doors have to keep clear of them.
        if (room.Job == "generator_hall") HallFixtures(room);
        if (!room.Circular) return;
        // Its corners stay taken: a door in rock that thin would lead nowhere good.
        for (int up = 1; up < room.Span; up++) Take(room, _level - up);
        room.MakeRound();
        Machine(room);
    }

    /// <summary>How many squares to each side of its middle an opening of this width covers.</summary>
    private static int Reach(float width) => (int)MathF.Ceiling((width / 2 - Compass.Square / 2) / Compass.Square - 0.001f);

    /// <summary>Whether a wall has space for one more opening, its frame and the pockets for its leaves.</summary>
    private bool Roomy(Room room, int way, int square, WayKind kind, bool narrow, bool wide = false)
    {
        var (width, _, pocket) = Dimensions(kind, narrow, wide);
        float at = square * Compass.Square, half = width / 2 + 0.4f + pocket;
        if (kind != WayKind.Window && !ClearOfThings(room, way, at, width)) return false;
        if (_shut.Any(s => s.Room == room && s.Way == way && at + half > s.From && at - half < s.To)) return false;
        var b = room.Bounds.Metres;
        float plane = way switch { 0 => b.X1, 1 => b.Z1, 2 => b.X0, _ => b.Z0 };
        // Locked rooms have lost their corners already, the others lose them at the end, where no opening is in the way.
        if (room.Corners.Count > 0)
        {
            var need = Area.Before(way % 2 == 0 ? new(plane, at) : new(at, plane), way + 2 & 3, width + 3.2f, 2.2f);
            if (!room.HoldsAll(new(MathF.Max(need.X0, b.X0), MathF.Max(need.Z0, b.Z0), MathF.Min(need.X1, b.X1), MathF.Min(need.Z1, b.Z1)))) return false;
        }
        foreach (var w in _plan.WaysOf(room))
        {
            // The doors of a lift or of a round hall on other storeys lie above or below each other.
            if ((w.Into(room) + 2 & 3) != way || (room.Kind == RoomKind.Shaft || room.Circular) && w.Level != _level) continue;
            var face = w.Face(room);
            if (MathF.Abs((way % 2 == 0 ? face.X : face.Y) - plane) > 0.1f && room.Kind != RoomKind.Corridor) continue;
            float far = MathF.Abs((way % 2 == 0 ? face.Y : face.X) - square * Compass.Square), other = Dimensions(w.Kind, w.Width < 2).Pocket;
            if (far < width / 2 + w.Width / 2 + 0.4f + MathF.Max(pocket, other) + 0.3f) return false;
        }
        return true;
    }

    /// <summary>Whether one can walk in through an opening here: not into the stairs or the machine of the hall, nor into the hole of a ladder.</summary>
    private bool ClearOfThings(Room room, int way, float at, float width)
    {
        var b = room.Bounds.Metres;
        if (room.Hole is { } hole)
        {
            // Beside the hole there is only a narrow strip. A good part of the opening has to lead to where one can stand.
            var h = hole.Bounds.Metres;
            var (deep, low, high) = way switch { 0 => (b.X1 - h.X1, h.Z0, h.Z1), 1 => (b.Z1 - h.Z1, h.X0, h.X1), 2 => (h.X0 - b.X0, h.Z0, h.Z1), _ => (h.Z0 - b.Z0, h.X0, h.X1) };
            var (first, last) = way % 2 == 0 ? (b.Z0, b.Z1) : (b.X0, b.X1);
            return deep > 1.5f || low - first > 1.5f && low - (at - width / 2) > 0.9f || last - high > 1.5f && at + width / 2 - high > 0.9f;
        }
        if (_hallThings.Count == 0 || room.Job != "generator_hall") return true;
        Vector2 face = way switch { 0 => new(b.X1, at), 1 => new(at, b.Z1), 2 => new(b.X0, at), _ => new(at, b.Z0) };
        var front = Area.Before(face, way + 2 & 3, width + 0.4f, 2.6f);
        return !_hallThings.Any(t => t.Touches(front));
    }

    private Way Open(Room a, Room b, int facing, int square, WayKind kind, string? circuit = null, bool narrow = false, float? plane = null, bool wide = false, Room? release = null)
    {
        // The first room of an opening is the one whose floor it lies on. A hall of two storeys has its upper doors far above its own.
        if (a.Kind != RoomKind.Shaft && a.Level != _level && b.Level == _level) return Open(b, a, facing + 2 & 3, square, kind, circuit, narrow, plane, wide, release);
        var (width, height, _) = Dimensions(kind, narrow, wide);
        var m = a.Bounds.Metres;
        float wall = plane ?? facing switch { 0 => m.X1 + 0.25f, 1 => m.Z1 + 0.25f, 2 => m.X0 - 0.25f, _ => m.Z0 - 0.25f }, along = square * Compass.Square;
        string id = NextId(kind);
        float roll = _rng.Next();
        string worn = _recipe.Works ? "shut" : "broken";
        string state = circuit is not null ? "locked" : kind switch { WayKind.Door => roll < 0.4f ? "open" : roll < 0.8f ? "shut" : worn, WayKind.Landing => "shut", _ => "open" };
        return _plan.Add(new Way(id, kind, a, b, facing % 2 == 0 ? new(wall, along) : new(along, wall), facing, width, height)
        {
            Sill = kind == WayKind.Window ? WindowSill : a.Kind == RoomKind.Shaft ? b.Floor - a.Floor : 0, State = state, Circuit = kind == WayKind.Landing ? "main" : circuit, Release = circuit is null ? null : release ?? b,
        });
    }

    private const float WindowSill = 1.0f;
    private string NextId(WayKind kind) => kind switch { WayKind.Door => $"door_{++_doors}", WayKind.Window => "window_1", WayKind.Vent => $"vent_1_{(char)('a' + _vents++)}", WayKind.Landing => Named("landing_below", _level), _ => $"opening_{_plan.Ways.Count(w => w.Kind == WayKind.Open) + 1}" };

    /// <summary>A door straight through the wall between two rooms that already stand side by side.</summary>
    private bool TryDoor(Room a, Room b)
    {
        var spots = Beside(a, b, WayKind.Door);
        if (spots.Count == 0) return false;
        var (way, square) = _rng.Pick(spots);
        Open(a, b, way, square, WayKind.Door);
        return true;
    }

    // ---------------------------------------------------------------- corridors and vents through what is left of the rock

    /// <summary>Joins two rooms, if there is a way.</summary>
    /// <param name="circuit">Locks the door at the end of <paramref name="b"/> until this circuit has power.</param>
    /// <param name="sure">Whether a way at once counts more than a different one each time.</param>
    private bool Corridor(Room a, Room b, int longest = 76, string? circuit = null, bool sure = false)
    {
        // With luck it differs from the shortest one. If that finds nothing, any will do.
        if (((sure ? null : Route(a, b, SideCorridor, 0, longest)) ?? Route(a, b, SideCorridor, 0, longest, all: true)) is not { } path) return false;
        var room = Take(NewCorridor(3.3f).Fill(path.Squares));
        Straighten(room, path, SideCorridor);
        // One end has a door, the other is open. Two doors in a row only cost time.
        bool first = circuit is null && _rng.Chance(0.5f);
        Open(a, room, path.Out, path.From, first ? WayKind.Door : WayKind.Open, plane: path.PlaneA);
        Open(b, room, path.In + 2 & 3, path.To, first ? WayKind.Open : WayKind.Door, circuit, plane: path.PlaneB, release: b);
        return true;
    }

    private bool Vent(Room hall, Room other)
    {
        if (Route(hall, other, VentWidth, 5, 60) is not { } path) return false;
        var room = Take(new Room("vent_1", "vent", "technical", RoomKind.Vent, _plan.FloorBelow, 1.7f).Fill(path.Squares));
        Straighten(room, path, VentWidth);
        Open(hall, room, path.Out, path.From, WayKind.Vent, plane: path.PlaneA);
        Open(other, room, path.In + 2 & 3, path.To, WayKind.Vent, plane: path.PlaneB);
        return true;
    }

    private sealed record Path(List<(int, int)> Squares, int Out, int In, int From, int To, float PlaneA, float PlaneB, List<(int X, int Z, int Way)> Trail);

    /// <summary>
    /// The cheapest way for a square of the given width from a wall of one room to a wall of another. Turns cost extra, so corridors stay
    /// straight where they can. The square keeps half a metre away from everything.
    /// </summary>
    /// <param name="all">Whether to try every place where it could begin.</param>
    private Path? Route(Room a, Room b, int wide, int shortest, int longest, bool all = false)
    {
        const int turn = 14;
        Rect startBox = a.Bounds, goalBox = b.Bounds;
        if (Math.Max(0, Math.Max(goalBox.X0 - startBox.X1, startBox.X0 - goalBox.X1)) + Math.Max(0, Math.Max(goalBox.Z0 - startBox.Z1, startBox.Z0 - goalBox.Z1)) > longest + 2 * wide) return null;
        var kind = wide == VentWidth ? WayKind.Vent : WayKind.Door;
        var taken = _taken[_level];
        var bounds = _plan.Rooms.Where(r => r.Reaches(_level)).Select(r => r.Bounds).ToList();
        int x0 = bounds.Min(r => r.X0) - 20, z0 = bounds.Min(r => r.Z0) - 20, nx = bounds.Max(r => r.X1) + 20 - x0, nz = bounds.Max(r => r.Z1) + 20 - z0;
        // Sums of taken squares, so that asking about a whole rectangle takes four numbers.
        var sum = new int[(nx + 1) * (nz + 1)];
        foreach (var (x, z) in taken) if (x >= x0 && z >= z0 && x < x0 + nx && z < z0 + nz) sum[(z - z0 + 1) * (nx + 1) + x - x0 + 1] = 1;
        for (int z = 1; z <= nz; z++) for (int x = 1; x <= nx; x++) sum[z * (nx + 1) + x] += sum[(z - 1) * (nx + 1) + x] + sum[z * (nx + 1) + x - 1] - sum[(z - 1) * (nx + 1) + x - 1];
        bool Fits(int x, int z)
        {
            int l = x - 1 - x0, t = z - 1 - z0, r = l + wide + 2, d = t + wide + 2;
            return l >= 0 && t >= 0 && r <= nx && d <= nz && sum[d * (nx + 1) + r] - sum[t * (nx + 1) + r] - sum[d * (nx + 1) + l] + sum[t * (nx + 1) + l] == 0;
        }
        // Places right in front of a wall, as (corner of the square, way out of the room, middle of the opening).
        IEnumerable<(int X, int Z, int Way, int Middle)> Mouths(Room room)
        {
            var p = room.Bounds;
            for (int way = 0; way < 4; way++)
            {
                var (low, high) = way % 2 == 0 ? (p.Z0, p.Z1) : (p.X0, p.X1);
                for (int s = low; s + wide <= high; s++)
                {
                    var (x, z) = way switch { 0 => (p.X1 + 1, s), 1 => (s, p.Z1 + 1), 2 => (p.X0 - 1 - wide, s), _ => (s, p.Z0 - 1 - wide) };
                    // Rooms are still plain rectangles here, but corridors may bend, so make sure that there is a wall.
                    var behind = way switch { 0 => (p.X1 - 1, s), 1 => (s, p.Z1 - 1), 2 => (p.X0, s), _ => (s, p.Z0) };
                    if (room.At(behind.Item1, behind.Item2) == Cell.None) continue;
                    if (room.Circular && s + wide / 2 != (low + high - 1) / 2) continue;
                    if (Fits(x, z) && Roomy(room, way, s + wide / 2, kind, false)) yield return (x, z, way, s + wide / 2);
                }
            }
        }
        // Only some of them, so that corridors differ. A round hall has four at most and needs them all.
        var starts = Mouths(a).Where(_ => all || a.Circular || _rng.Chance(0.3f)).ToList();
        var goals = new Dictionary<(int, int), (int Way, int Middle)>();
        foreach (var g in Mouths(b)) goals.TryAdd((g.X, g.Z), (g.Way, g.Middle));
        if (starts.Count == 0 || goals.Count == 0) return null;

        // One number for each place and direction. Dictionaries would do the same, but this search is most of the work of planning.
        int Number((int X, int Z, int Way) s) => ((s.Z - z0) * nx + s.X - x0) * 4 + s.Way;
        var best = new int[nx * nz * 4];
        Array.Fill(best, int.MaxValue);
        var from = new (int X, int Z, int Way)?[best.Length];
        var mouth = starts.GroupBy(s => (s.X, s.Z, s.Way)).ToDictionary(g => g.Key, g => g.First());
        // How far it still is at least. The search goes on where the sum is smallest, so it heads for the goal.
        int Left(int x, int z) => Math.Max(0, Math.Max(goalBox.X0 - 1 - wide - x, x - goalBox.X1 - 1)) + Math.Max(0, Math.Max(goalBox.Z0 - 1 - wide - z, z - goalBox.Z1 - 1));
        var queue = new PriorityQueue<((int X, int Z, int Way) At, int Cost), (int, int)>();
        int order = 0;
        foreach (var s in mouth.Keys) { best[Number(s)] = 0; queue.Enqueue((s, 0), (Left(s.X, s.Z), order++)); }
        while (queue.TryDequeue(out var next, out var reckoned))
        {
            var (at, cost) = next;
            if (cost > best[Number(at)]) continue;
            if (reckoned.Item1 > longest + turn * 4) return null;
            if (goals.TryGetValue((at.X, at.Z), out var goal))
            {
                var trail = new List<(int X, int Z, int Way)>();
                for ((int, int, int)? p = at; p is { } q; p = from[Number(q)]) trail.Add(q);
                if (trail.Count - 1 < shortest || trail.Count > longest) continue;
                var start = mouth[trail[^1]];
                var squares = new SortedSet<(int, int)>();
                foreach (var (x, z, _) in trail) for (int i = 0; i < wide; i++) for (int j = 0; j < wide; j++) squares.Add((x + i, z + j));
                float Plane(Room r, int way) { var m = r.Bounds.Metres; return way switch { 0 => m.X1 + 0.25f, 1 => m.Z1 + 0.25f, 2 => m.X0 - 0.25f, _ => m.Z0 - 0.25f }; }
                trail.Reverse();
                return new([.. squares], start.Way, goal.Way + 2 & 3, start.Middle, goal.Middle, Plane(a, start.Way), Plane(b, goal.Way), trail);
            }
            for (int way = 0; way < 4; way++)
            {
                if (way == (at.Way + 2 & 3)) continue;
                var (dx, dz) = Compass.Ways[way];
                var to = (X: at.X + dx, Z: at.Z + dz, Way: way);
                int price = cost + 1 + (way == at.Way ? 0 : turn);
                if (!Fits(to.X, to.Z) || best[Number(to)] <= price) continue;
                best[Number(to)] = price; from[Number(to)] = at;
                queue.Enqueue((to, price), (price + Left(to.X, to.Z), order++));
            }
        }
        return null;
    }

    // ---------------------------------------------------------------- shapes and big things

    /// <summary>Makes an L of some rooms and cuts corners off others, where no opening is in the way.</summary>
    private void Shape(Room room)
    {
        if (_locks.ContainsKey(room.Id)) return;
        var rng = Rng.For(room.Dice, "shape");
        var b = room.Bounds;
        var needs = Needs(room);
        bool Clear(Rect r) => !needs.Any(n => n.Touches(r.Metres.Grow(0.05f)));
        if (rng.Chance(0.45f * (1.2f - _recipe.Angles)) && Math.Min(b.Width, b.Length) >= 12)
        {
            int w = rng.Whole(4, b.Width - 8), l = rng.Whole(4, b.Length - 8);
            var corners = new List<(Rect Rect, string At)> { (new(b.X0, b.Z0, b.X0 + w, b.Z0 + l), "north_west"), (new(b.X1 - w, b.Z0, b.X1, b.Z0 + l), "north_east"), (new(b.X0, b.Z1 - l, b.X0 + w, b.Z1), "south_west"), (new(b.X1 - w, b.Z1 - l, b.X1, b.Z1), "south_east") };
            rng.Shuffle(corners);
            if (corners.FirstOrDefault(c => Clear(c.Rect)) is { At: { } at }) { room.Cut(new(at, w, l, true)); return; }
        }
        Bevel(room, 1 / 3f, needs);
    }

    /// <summary>
    /// Cuts corners off at 45 degrees. Where the odd angles of the recipe want it, the room becomes an octagon, or as much of one as its
    /// doors allow, and loses up to this share of its shorter side. Otherwise only some corners go, and only a little.
    /// </summary>
    private void Bevel(Room room, float share, List<Area> needs)
    {
        if (_locks.ContainsKey(room.Id)) return;
        var rng = Rng.For(room.Dice, "corners");
        if (!rng.Chance(_recipe.Angles)) share = 0;
        var b = room.Bounds;
        int most = share > 0 ? Math.Max(2, (int)(Math.Min(b.Width, b.Length) * rng.Between(share * 0.7f, share))) : 2;
        for (int i = 0; i < 4; i++)
        {
            bool east = (i & 1) == 1, south = (i & 2) == 2;
            if (share == 0 && !rng.Chance(0.5f)) continue;
            (int X, int Z) at = (east ? b.X1 - 1 : b.X0, south ? b.Z1 - 1 : b.Z0);
            for (int size = most; size >= 2; size--)
            {
                bool clear = Room.Triangle(at, !east, !south, size).All(c => room.At(c.Square.X, c.Square.Z) == Cell.Full && !needs.Any(n => n.Touches(new Rect(c.Square.X, c.Square.Z, c.Square.X + 1, c.Square.Z + 1).Metres.Grow(0.05f))));
                if (!clear) continue;
                room.Cut(new(Corner.Name(east, south), size, size, false));
                break;
            }
        }
    }

    /// <summary>What has to stay free along the walls: openings with their frames and pockets.</summary>
    private List<Area> Needs(Room room) => [.. _plan.WaysOf(room).Select(w => Area.Before(w.Face(room), w.Into(room), w.Width + 3.2f, 2.2f))];

    /// <summary>
    /// Turns the bends of a corridor into diagonal stretches. The outer corner is cut off and the inner one filled, so it stays as wide as
    /// before. How far this goes depends on how long the two legs are and on the rock beside them.
    /// </summary>
    private void Straighten(Room room, Path path, int wide)
    {
        var trail = path.Trail;
        var bends = Enumerable.Range(1, Math.Max(0, trail.Count - 2)).Where(i => trail[i].Way != trail[i + 1].Way).ToList();
        for (int k = 0; k < bends.Count; k++)
        {
            if (!_rng.Chance(0.35f + 0.65f * _recipe.Angles)) continue;
            int before = bends[k] - (k == 0 ? 0 : bends[k - 1]), after = (k == bends.Count - 1 ? trail.Count - 1 : bends[k + 1]) - bends[k];
            // A small step to the side is no bend. Cutting its corners would leave hardly any passage.
            if (k > 0 && before < wide || k < bends.Count - 1 && after < wide) continue;
            // A leg that ends at a door keeps two metres in front of it. One between two bends is shared by both.
            // If that door is in the side of the leg, it needs more wall.
            int start = trail[Math.Min(1, trail.Count - 1)].Way == path.Out ? 4 : wide + 4, end = trail[^1].Way == path.In ? 4 : wide + 4;
            int leg = Math.Min(k == 0 ? before - start : before / 2, k == bends.Count - 1 ? after - end : after / 2);
            var (x, z, _) = trail[bends[k]];
            int came = trail[bends[k]].Way, goes = trail[bends[k] + 1].Way;
            // The outer corner lies ahead of the way one came, and away from the way one goes.
            bool Points(int positive, int negative) => came == positive || goes == negative;
            bool east = Points(0, 2), south = Points(1, 3);
            (int X, int Z) outer = (east ? x + wide - 1 : x, south ? z + wide - 1 : z), inner = (east ? x - 1 : x + wide, south ? z - 1 : z + wide);
            int narrower = (int)(wide * 0.586f);
            for (int size = Math.Min(24, wide + leg - 1); size >= 2; size--)
            {
                var fill = size > narrower ? Room.Triangle(inner, !east, !south, size - narrower).ToList() : [];
                bool Rock((int X, int Z) c)
                {
                    for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) if (_taken[_level].Contains((c.X + i, c.Z + j)) && room.At(c.X + i, c.Z + j) == Cell.None) return false;
                    return room.At(c.X, c.Z) == Cell.None;
                }
                if (!fill.All(c => Rock(c.Square)) || !Room.Triangle(outer, !east, !south, size).All(c => room.At(c.Square.X, c.Square.Z) == Cell.Full)) continue;
                room.Add(fill);
                room.CutCorner(outer, east, south, size);
                break;
            }
        }
        Take(room, _level);
    }

    public const float DeckHeight = 4.4f, DeckWidth = 2.0f, StairRun = 5.6f, StairWidth = 1.4f;
    /// <summary>Free floor before the lowest step. Whoever comes along the wall has to turn there.</summary>
    public const float StairFoot = 1.8f;

    /// <summary>What stands in the way in the generator hall, with some space around it.</summary>
    private readonly List<Area> _hallThings = [];

    /// <summary>The catwalk with its stairs and ladder, and the generator. They come from the dice of the hall alone.</summary>
    private void HallFixtures(Room hall)
    {
        var h = hall.Bounds.Metres;
        var walls = new List<int> { 0, 1, 2, 3 };
        Rng.For(hall.Dice, "catwalk").Shuffle(walls);
        foreach (int wall in walls)
        {
            // Seen from the wall: "in" goes into the hall, "side" along the wall.
            int inward = wall + 2 & 3, side = wall + 1 & 3;
            Vector2 In = Compass.Flat(inward), Side = Compass.Flat(side), middle = h.Middle;
            float across = wall % 2 == 0 ? h.Width : h.Length, length = wall % 2 == 0 ? h.Length : h.Width;
            Vector2 At(float s, float d) => middle - In * (across / 2) + Side * (s - length / 2) + In * d;
            Area Strip(float s0, float s1, float d0, float d1) { Vector2 a = At(s0, d0), b = At(s1, d1); return new(MathF.Min(a.X, b.X), MathF.Min(a.Y, b.Y), MathF.Max(a.X, b.X), MathF.Max(a.Y, b.Y)); }

            var ends = new List<bool> { true, false };
            Rng.For(hall.Dice, $"stairs {wall}").Shuffle(ends);
            foreach (bool up in ends)
                for (float start = StairFoot; start + StairRun + StairWidth < length - 2.6f; start += 0.5f)
                {
                    // The stairs rise along the catwalk and end on a small platform beside it.
                    float s0 = up ? start : length - start, s1 = up ? start + StairRun : length - start - StairRun, s2 = up ? s1 + StairWidth : s1 - StairWidth;
                    Area stairs = Strip(s0, s1, DeckWidth, DeckWidth + StairWidth), platform = Strip(s1, s2, DeckWidth, DeckWidth + StairWidth);
                    Area foot = Strip(up ? s0 - StairFoot : s0, up ? s0 : s0 + StairFoot, DeckWidth, DeckWidth + StairWidth);
                    // Its ladder is on the far side, so that the catwalk is no dead end.
                    float ladder = up ? length - 1.2f : 1.2f;
                    Area rungs = Strip(ladder - 0.6f, ladder + 0.6f, DeckWidth, DeckWidth + 1.2f);
                    if (rungs.Touches(platform.Grow(0.3f)) || rungs.Touches(stairs.Grow(0.3f))) continue;

                    var deck = Strip(0, length, 0, DeckWidth);
                    // A locked hall has lost its corners already.
                    if (!hall.HoldsAll(deck) || !hall.HoldsAll(stairs) || !hall.HoldsAll(platform) || !hall.HoldsAll(foot) || !hall.HoldsAll(rungs)) continue;
                    // The machine stands free, with a way around it.
                    var spots = new List<Area>();
                    foreach (bool turned in new[] { false, true })
                        for (float s = 1; s < length; s += 0.5f)
                            for (float d = DeckWidth; d < across; d += 0.5f)
                            {
                                var body = turned ? Area.Around(At(s, d), 6.2f, 2.6f) : Area.Around(At(s, d), 2.6f, 6.2f);
                                if (h.Holds(body.Grow(1.5f)) && hall.HoldsAll(body.Grow(1.5f)) && !body.Grow(1.3f).Touches(stairs) && !body.Grow(0.7f).Touches(platform) && !body.Grow(0.7f).Touches(foot) && !body.Grow(0.7f).Touches(deck) && !body.Grow(0.8f).Touches(rungs)) spots.Add(body);
                            }
                    if (spots.Count == 0) continue;
                    var machine = Rng.Steady(hall.Dice, "generator", spots, a => ((int)MathF.Round(a.X0 * 100), (int)MathF.Round(a.Z0 * 100), a.Width > a.Length ? 1 : 0));
                    int front = (machine.Width > machine.Length ? 1 : 0) + (Rng.For(hall.Dice, "front").Chance(0.5f) ? 0 : 2);
                    _hallThings.AddRange([stairs, foot, rungs, machine.Grow(0.2f)]);
                    _plan.Fixtures.Add(new("generator_1", "generator", hall, machine, 3.2f, front));
                    _plan.Fixtures.Add(new("catwalk_1", "deck", hall, deck, 0.1f, inward) { Above = DeckHeight });
                    _plan.Fixtures.Add(new("catwalk_1_platform", "deck", hall, platform, 0.1f, inward) { Above = DeckHeight });
                    _plan.Fixtures.Add(new("stairs_1", "stairs", hall, stairs, DeckHeight, up ? side : side + 2 & 3));
                    var rail = At(ladder, DeckWidth + 0.08f);
                    _plan.Climbs.Add(new("ladder_b", false, hall, hall, Geo.Flat(rail, hall.Floor), Geo.Flat(rail, hall.Floor + DeckHeight), inward + 2 & 3));
                    var panel = machine.Middle + Compass.Flat(front) * (2.6f / 2 + 0.05f);
                    _plan.Controls.Add(new("start_generator_1", "switch", "generator_1", Geo.Flat(panel, hall.Floor + 1.3f), front));
                    return;
                }
        }
        throw new Stuck("the catwalk");
    }

    // ---------------------------------------------------------------- the surface half

    /// <summary>In this version only what stands over the shafts: lift house, ladder hut and exhaust stack. The base around them comes in step 3.</summary>
    private void Surface(Rng rng)
    {
        const float wall = 0.4f;
        var shaft = _plan.Room("lift_shaft");
        int front = rng.Whole(0, 3);
        int wide = rng.Whole(19, 25), deep = rng.Whole(9, 11), half = LiftShaft / 2;
        int start = rng.Whole(-wide + half + 3, -half - 2);
        var inside = front switch
        {
            0 => new Rect(half + 2, start, half + 2 + deep, start + wide),
            1 => new Rect(start, half + 2, start + wide, half + 2 + deep),
            2 => new Rect(-half - 1 - deep, start, -half - 1, start + wide),
            _ => new Rect(start, -half - 1 - deep, start + wide, -half - 1),
        };
        var house = Add(new Room("lift_house", "lift_house", "surface", RoomKind.Building, Plan.Sill, 3.6f) { Level = 0 }.Fill(inside));
        float edge = half * Compass.Square + 0.5f; // the middle of the wall between them
        _plan.Add(new Way("landing_above", WayKind.Landing, shaft, house, Compass.Flat(front) * edge, front, 3.0f, 2.7f) { Sill = Plan.Sill - shaft.Floor, State = "shut", Circuit = "main" });
        Area i = inside.Metres, s = shaft.Bounds.Metres.Grow(1);
        var outer = new Area(MathF.Min(i.X0 - wall, s.X0), MathF.Min(i.Z0 - wall, s.Z0), MathF.Max(i.X1 + wall, s.X1), MathF.Max(i.Z1 + wall, s.Z1));
        int middle = (int)MathF.Round((front % 2 == 0 ? i.Middle.Y : i.Middle.X) / Compass.Square) + rng.Whole(-3, 3);
        _plan.Buildings.Add(new("lift_house", house, outer, 4.3f, Entrance("entrance_main", house, front, middle * Compass.Square, 3.2f, 2.8f, wall, rng.Chance(0.5f) || _recipe.Works ? "open" : "broken")));

        // One climbs out of the ladder shaft in the direction one looked while climbing.
        var well = _plan.Room("ladder_shaft");
        var climb = _plan.Ladder;
        var w = well.Bounds;
        const int before = 4, beside = 2;
        var hutRect = climb.Facing switch
        {
            0 => new Rect(w.X0 - beside, w.Z0 - beside, w.X1 + before, w.Z1 + beside),
            1 => new Rect(w.X0 - beside, w.Z0 - beside, w.X1 + beside, w.Z1 + before),
            2 => new Rect(w.X0 - before, w.Z0 - beside, w.X1 + beside, w.Z1 + beside),
            _ => new Rect(w.X0 - beside, w.Z0 - before, w.X1 + beside, w.Z1 + beside),
        };
        var hut = Add(new Room("ladder_hut", "ladder_hut", "surface", RoomKind.Building, Plan.Sill, 2.9f) { Level = 0, Hole = well }.Fill(hutRect));
        float line = climb.Facing % 2 == 0 ? well.Middle.Y : well.Middle.X;
        _plan.Buildings.Add(new("ladder_hut", hut, hutRect.Metres.Grow(wall), 3.4f, Entrance("entrance_ladder", hut, climb.Facing, line, 1.6f, 2.3f, wall, rng.Chance(0.5f) || _recipe.Works ? "open" : "broken")));

        _plan.Climbs[_plan.Climbs.FindIndex(c => c.Id == "ladder_a")] = climb with { To = hut };
        _plan.Climbs[_plan.Climbs.FindIndex(c => c.Id == "lift_a")] = _plan.Lift with { To = house, Stops = [new(house, Plan.Sill), .. _plan.Lift.Stops] };

        // The stack stands where the exhaust leaves the hall.
        var machine = _plan.Fixture("generator");
        _plan.Signs.Add(new("generator_hall", "stack_1", "exhaust_stack", Area.Around(machine.Foot.Middle, 3, 3), rng.Between(11, 16)));

        foreach (var b in _plan.Buildings) { _plan.Ground.Level.Add((b.Outer.Grow(2.5f), 0, 6)); _plan.Ground.Clear.Add(b.Outer.Grow(5)); }
        _plan.Ground.Level.Add((_plan.Signs[0].Foot.Grow(1), 0, 4));
        _plan.Ground.Clear.Add(_plan.Signs[0].Foot.Grow(3));
        _plan.Ground.Holes.Add((shaft.Bounds.Metres, 1));
        _plan.Ground.Holes.Add((well.Bounds.Metres, 1));
    }

    private Way Entrance(string id, Room room, int facing, float along, float width, float height, float wall, string state)
    {
        var m = room.Bounds.Metres;
        float plane = facing switch { 0 => m.X1 + wall / 2, 1 => m.Z1 + wall / 2, 2 => m.X0 - wall / 2, _ => m.Z0 - wall / 2 };
        return _plan.Add(new Way(id, WayKind.Entrance, room, null, facing % 2 == 0 ? new(plane, along) : new(along, plane), facing, width, height) { Thick = wall, State = state });
    }

    // ---------------------------------------------------------------- circuits

    private void Wire()
    {
        var lit = _plan.Rooms.Where(r => r.Kind is RoomKind.Room or RoomKind.Corridor or RoomKind.Building).ToList();
        _plan.Circuits.Add(new("emergency", "batteries", [.. lit.Select(r => "emergency_lamps_" + r.Id)], !_recipe.Works));
        _plan.Circuits.Add(new("main", "generator_1", ["lift_a", .. _plan.Ways.Where(w => w.Circuit == "main").Select(w => w.Id), .. lit.Select(r => "lamps_" + r.Id)], _recipe.Works));
        // A button on each floor beside the lift and one inside the car.
        foreach (var w in _plan.Ways.Where(w => w.Kind == WayKind.Landing))
        {
            var room = w.B!;
            var (at, facing) = BesideOf(w, room);
            _plan.Controls.Add(new("call_" + w.Id, "button", "lift_a", Geo.Flat(at, room.Floor + 1.25f), facing));
        }
        foreach (var w in _plan.Ways.Where(w => w.Release is not null))
        {
            var (at, facing) = BesideOf(w, w.Release!);
            _plan.Controls.Add(new("release_" + w.Id, "handle", w.Id, Geo.Flat(at, w.Release!.Floor + 1.25f), facing));
        }
    }

    /// <summary>A free piece of wall within reach of a door: beside it, or on the next wall around the corner.</summary>
    private (Vector2 At, int Facing) BesideOf(Way door, Room room)
    {
        int into = door.Into(room);
        const float half = 0.2f;
        // The wall has to go on behind the box, and no other opening may be there.
        bool Free(Vector2 at, int facing)
        {
            Vector2 along = Compass.Flat(facing + 1) * half, inward = Compass.Flat(facing) * 0.1f;
            foreach (var p in new[] { at - along, at, at + along }) if (!room.Holds(p + inward) || room.Holds(p - inward)) return false;
            return !_plan.WaysOf(room).Any(w => Vector2.Distance(w.Face(room), at) < w.Width / 2 + w.Frame + half);
        }
        foreach (int side in new[] { 1, -1 })
        {
            var at = door.Face(room) + Compass.Flat(door.Facing + 1) * (side * (door.Width / 2 + 0.5f));
            if (Free(at, into)) return (at, into);
        }
        foreach (float ahead in new[] { 0.5f, 0.75f, 1 }) foreach (int side in new[] { 1, 3 })
            for (float far = door.Width / 2; far < door.Width / 2 + 1.6f; far += 0.25f)
            {
                var at = door.Face(room) + Compass.Flat(into) * ahead + Compass.Flat(into + side) * far;
                // Walls lie on lines between squares.
                at = (into + side) % 2 == 0 ? new(Compass.Line((int)MathF.Round((at.X + 0.25f) / Compass.Square)), at.Y) : new(at.X, Compass.Line((int)MathF.Round((at.Y + 0.25f) / Compass.Square)));
                if (Free(at, into + side + 2 & 3)) return (at, into + side + 2 & 3);
            }
        throw new Stuck("a place for a handle");
    }
}
