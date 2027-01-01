using System.Numerics;

namespace BadFacility.Core;

/// <summary>
/// The proof for a station on the sea bed, on the drawing. See section 14.4 of docs/design.md. It asks as if it knew nothing of how the
/// planner came to its result: who can walk where, with how much water, and with which pumps running.
/// </summary>
public static class SunkenProof
{
    /// <summary>Metres: the longest line of sight, and the longest through the great hall or the dock, from a place on the way round to a hiding place, and between the two ways out.</summary>
    public const float LongestSight = 25, LongestInHall = 35, HideWithin = 22, FarOut = 24;
    /// <summary>The great hall and the hall of the boat, which is as long as the boat.</summary>
    private static bool Large(Room r) => r.Job is "great_hall" or "moon_pool" or "docking_bay";
    public static float SightLimit(IEnumerable<Room> rooms) => rooms.Any(Large) ? LongestInHall : LongestSight;
    /// <summary>What hunts in the corridors.</summary>
    public static readonly Body Stalker = new("stalker", 1.2f, 2.4f);

    public static List<Check> Run(Plan plan)
    {
        var sea = plan.Sea!;
        var person = plan.Recipe.Person;
        var checks = new List<Check>();
        void Say(string id, string rule, bool ok, string detail) => checks.Add(new(id, rule, ok, detail));
        void All(string id, string rule, List<string> bad, string good) => Say(id, rule, bad.Count == 0, bad.Count == 0 ? good : string.Join(", ", bad));
        Room dock = sea.Dock.Room, generator = plan.Fixture("generator").Room;

        // From the boat, in the dark, without swimming.
        var dark = Reach(plan, [dock], [], person, power: false);
        Say("dry_start", $"From the dock one wades to the generator without power, through at most {Sea.Wade:0.0} m of water", dark.Contains(generator), dark.Contains(generator) ? $"{dark.Count} of {plan.Rooms.Count} rooms are open at once" : generator.Id + " cannot be reached");

        // With the generator running, pump after pump. None of them may need itself.
        var pumped = new List<Section>();
        var wet = sea.Sections.Where(s => s.Water is not null).ToList();
        var order = new List<string>();
        var free = Reach(plan, [dock], [], person, power: true);
        while (wet.FirstOrDefault(s => !pumped.Contains(s) && s.Pump is { } p && free.Any(r => r.Holds(new Vector2(p.At.X, p.At.Z) + Compass.Flat(p.Facing) * 0.3f) && p.At.Y > r.Floor && p.At.Y < r.Ceiling)) is { } next)
        {
            pumped.Add(next);
            order.Add(next.Id);
            free = Reach(plan, [dock], pumped, person, power: true);
        }
        var missed = wet.Except(pumped).Select(s => $"the pump of {s.Id}").Concat(plan.Rooms.Where(r => !free.Contains(r)).Select(r => r.Id)).ToList();
        All("pumps", "Pump after pump, every room can be reached", missed, wet.Count == 0 ? "no water" : string.Join(", then ", order));
        var idle = wet.Where(s => s.Rooms.All(r => s.DepthIn(r) <= Sea.Wade)).Select(s => s.Id).ToList();
        Say("water", "The water shuts something off, if water was asked for", plan.Recipe.Water <= 0 == (wet.Count == 0) && (wet.Count == 0 || idle.Count < wet.Count), $"{wet.Count} of {sea.Sections.Count} sections wet, {plan.Rooms.Count(r => sea.Of(r).DepthIn(r) > Sea.Wade)} rooms too deep to wade");

        // Out again, without power: at the beginning, and when everything is pumped out.
        var trapped = new List<string>();
        foreach (var (rooms, dry) in new[] { (dark, new List<Section>()), (free, pumped) })
            foreach (var r in rooms)
            {
                var way = Reach(plan, [r], dry, person, power: false);
                if (!way.Contains(dock)) trapped.Add($"{r.Id} to the dock");
                if (!way.Contains(sea.Escape)) trapped.Add($"{r.Id} to the escape");
            }
        All("trapped", "From every place one can get to, both ways out are open without power", [.. trapped.Distinct()], "dock and diver's lock");
        float far = Vector2.Distance(dock.Middle, sea.Escape.Middle);
        Say("escape", $"The second way out is at least {FarOut} m from the dock", far >= FarOut, $"{far:0} m");

        var leaks = new List<string>();
        foreach (var a in sea.Airlocks)
        {
            int doors = plan.WaysOf(a.Room).Count();
            if (doors != 2) leaks.Add($"{a.Id} has {doors} openings");
            if (a.Inner.State != "shut" || a.Outer.State != "shut") leaks.Add($"{a.Id} stands open");
            // Without the airlock nothing may join what lies on its two sides.
            if (a.Outer.Other(a.Room) is { } outside && Reach(plan, [outside], sea.Sections, person, power: true, without: a.Room).Contains(a.Inner.Other(a.Room)!)) leaks.Add($"there is a way around {a.Id}");
        }
        foreach (var w in plan.Ways.Where(w => w.B is { } b && sea.Of(w.A) != sea.Of(b) && w.Kind != WayKind.Bulkhead)) leaks.Add($"{w.Id} joins two sections");
        foreach (var w in plan.Ways.Where(w => w.Kind == WayKind.Bulkhead && w.State != "shut" && (sea.Of(w.A).Water > w.Bottom || sea.Of(w.B!).Water > w.Bottom))) leaks.Add($"{w.Id} stands open in the water");
        foreach (var c in plan.Climbs.Where(c => sea.Of(c.From) != sea.Of(c.To))) leaks.Add($"{c.Id} joins two sections");
        All("airlocks", "Airlocks have two doors and no way around, and only pressure doors join sections", leaks, $"{sea.Airlocks.Count} airlocks, {plan.Ways.Count(w => w.Kind == WayKind.Bulkhead)} pressure doors");

        var round = Round(plan);
        var narrow = round.Where(r => !FitsThrough(plan, r, Stalker)).Select(r => r.Id).Order(StringComparer.Ordinal).ToList();
        int blocks = sea.Blocks.Count(b => b.Rooms.Any(round.Contains));
        Say("stalker", $"Something {Stalker.Width} m wide and {Stalker.Height} m high can walk around through several buildings", blocks >= 3 && narrow.Count == 0, narrow.Count > 0 ? "too narrow: " + string.Join(", ", narrow) : $"{blocks} buildings on a way round");
        var (longest, where) = FarthestFromHide(plan);
        Say("hide", $"On the way round a hiding place is at most {HideWithin} m away", longest <= HideWithin, longest > HideWithin ? $"{longest:0} m in {where?.Id}" : $"{sea.Hides.Count} hiding places, {longest:0} m at most");
        int crawls = plan.Ways.Count(w => w.Kind == WayKind.Vent);
        Say("crawl", "There are at least two crawl ways", crawls >= 2, crawls.ToString());

        var cut = Furnisher.CutInTwo(plan).Select(r => r.Id).ToList();
        All("whole", "In every room one gets from each door, ladder, switch and hiding place to all others", cut, $"{plan.Rooms.Count} rooms");

        var (plain, hall) = Sight.LongestWithout(plan, Large);
        Say("sight", $"No line of sight over {LongestSight} m, or {LongestInHall} m through the great hall or the dock", plain <= LongestSight && hall <= LongestInHall, $"{plain:0} m and {hall:0} m");

        var ground = plan.Rooms.Where(r => r.Floor < 1).Select(r => r.Id + " is too low").ToList();
        // The boat comes from outside. Nothing may hang in its way below the dock, or beside it if it lies outside.
        var outwards = dock.Middle - sea.Of(dock).Rooms.Concat(sea.Airlocks.Select(a => a.Room)).First(r => r.Job == "airlock").Middle;
        int towards = MathF.Abs(outwards.X) > MathF.Abs(outwards.Y) ? outwards.X > 0 ? 0 : 2 : outwards.Y > 0 ? 1 : 3;
        var lane = sea.Dock.Clear;
        var end = lane.Middle + Compass.Flat(towards) * 25;
        lane = new(MathF.Min(lane.X0, end.X - lane.Width / 2), MathF.Min(lane.Z0, end.Y - lane.Length / 2), MathF.Max(lane.X1, end.X + lane.Width / 2), MathF.Max(lane.Z1, end.Y + lane.Length / 2));
        foreach (var r in plan.Rooms.Where(r => r.Bounds.Metres.Touches(lane) && (sea.Blocks.First(b => b.Theme == "dock").Rooms.Contains(r) ? r.Level > sea.Main : sea.Dock.Kind == "collar" || r.Level >= sea.Main))) ground.Add($"{r.Id} is in the way of the boat");
        if (sea.Dock.Kind == "pool" && dock.Floor < plan.Recipe.Boat.Height + 1) ground.Add("the boat touches the ground");
        All("ground", "Nothing touches the sea bed, and the boat gets in", ground, $"lowest floor {plan.Rooms.Min(r => r.Floor):0.0} m above it");

        int want = plan.Recipe.Size switch { "small" => 15, "medium" => 20, _ => 28 };
        int count = plan.Rooms.Count(r => r.Kind == RoomKind.Room);
        Say("size", $"At least {want} rooms on {plan.Recipe.Depth} floors", count >= want && plan.Lowest == plan.Recipe.Depth && plan.Rooms.Min(r => r.Level) == 1, $"{count} rooms, {sea.Blocks.Count} buildings, {plan.Rooms.Sum(r => r.Size):0} m²");
        return checks;
    }

    /// <summary>All rooms one comes to on foot, by ladder and through crawl ways, when these sections are pumped out.</summary>
    public static HashSet<Room> Reach(Plan plan, IEnumerable<Room> from, IReadOnlyCollection<Section> pumped, Body who, bool power, Room? without = null)
    {
        var deep = plan.Sea!.Sections.Where(s => s.Water is not null && !pumped.Contains(s)).SelectMany(s => s.Rooms.Where(r => s.DepthIn(r) > Sea.Wade)).ToHashSet();
        var found = new HashSet<Room>(from);
        var queue = new Queue<Room>(found);
        void Go(Room? r) { if (r is not null && r != without && !deep.Contains(r) && found.Add(r)) queue.Enqueue(r); }
        while (queue.TryDequeue(out var at))
        {
            foreach (var w in plan.WaysOf(at)) if (w.Walkable && w.Width >= who.Width && w.Height >= who.Lowest && (w.Circuit is null || power || w.Release == at)) Go(w.Other(at));
            foreach (var c in plan.Climbs) if (c.From == at) Go(c.To); else if (c.To == at) Go(c.From);
        }
        return found;
    }

    private static bool Wide(Plan plan, Way w) => w.B is not null && w.Walkable && w.Level == plan.Sea!.Main && w.Circuit is null && w.Width > Stalker.Width && w.Height > Stalker.Height;

    /// <summary>The rooms of the main floor that lie on a way round for the stalker: each has a door that one can take away without cutting anything off.</summary>
    public static HashSet<Room> Round(Plan plan)
    {
        var ways = plan.Ways.Where(w => Wide(plan, w)).ToList();
        var round = new HashSet<Room>();
        foreach (var gone in ways)
        {
            var found = new HashSet<Room> { gone.A };
            var queue = new Queue<Room>(found);
            while (queue.TryDequeue(out var at)) foreach (var w in ways) if (w != gone && w.Other(at) is { } o && (w.A == at || w.B == at) && found.Add(o)) queue.Enqueue(o);
            if (found.Contains(gone.B!)) { round.Add(gone.A); round.Add(gone.B!); }
        }
        return round;
    }

    /// <summary>The same rooms, in groups that hang together. Rounds that only meet in a room that is part of neither count as two, as nobody promises that something large fits through there.</summary>
    public static List<List<Room>> Rounds(Plan plan)
    {
        var left = Round(plan);
        var groups = new List<List<Room>>();
        while (left.OrderBy(r => r.Index).FirstOrDefault() is { } first)
        {
            var found = new HashSet<Room> { first };
            var queue = new Queue<Room>(found);
            while (queue.TryDequeue(out var at)) foreach (var w in plan.WaysOf(at)) if (Wide(plan, w) && left.Contains(w.Other(at)!) && found.Add(w.Other(at)!)) queue.Enqueue(w.Other(at)!);
            groups.Add([.. left.Where(found.Contains).OrderBy(r => r.Index)]);
            left.ExceptWith(found);
        }
        return groups;
    }

    /// <summary>How far pilasters stand out of a wall.</summary>
    private const float Pilaster = 0.12f;

    /// <summary>
    /// Whether a body gets from each of its doors in a room to every other one, past everything that stands there. Measured on the squares of
    /// the walking map, because that is what a game will send it along.
    /// </summary>
    public static bool FitsThrough(Plan plan, Room room, Body who)
    {
        float half = who.Width / 2;
        var solid = plan.Fixtures.Where(f => f.Room == room && f.Kind is not ("stairs" or "slab")).Select(f => f.Foot).Concat(plan.Places.Where(p => p.Room == room).Select(p => p.Foot)).Concat(plan.Sea!.Hides.Where(h => h.Room == room).Select(h => h.Foot))
            .Concat(plan.WaysOf(room).Where(w => w.Heavy && w.Swing == w.Into(room)).Select(Sea.OpenLeaf)).ToList();
        static float Far(Area a, Vector2 p) => Vector2.Distance(p, new(Math.Clamp(p.X, a.X0, a.X1), Math.Clamp(p.Y, a.Z0, a.Z1)));
        var free = new HashSet<(int X, int Z)>();
        foreach (var c in room.Cells.Keys)
        {
            var p = new Vector2(c.X, c.Z) * Compass.Square;
            if (room.HoldsAll(Area.Around(p, who.Width + 2 * Pilaster, who.Width + 2 * Pilaster)) && !solid.Any(s => Far(s, p) < half + 0.01f)) free.Add((c.X, c.Z));
        }
        List<(int X, int Z)> Before(Way w)
        {
            // Right behind the door, where the body has just come through.
            var at = Area.Before(w.Face(room), w.Into(room), w.Width - who.Width + 0.02f, half + Pilaster + Compass.Square);
            return [.. free.Where(c => at.Holds(new Vector2(c.X, c.Z) * Compass.Square))];
        }
        var doors = plan.WaysOf(room).Where(w => Wide(plan, w)).Select(Before).ToList();
        if (doors.Count == 0 || doors.Any(d => d.Count == 0)) return false;
        var found = new HashSet<(int X, int Z)>(doors[0]);
        var queue = new Queue<(int X, int Z)>(found);
        while (queue.TryDequeue(out var at)) foreach (var (dx, dz) in Compass.Ways) { var n = (at.X + dx, at.Z + dz); if (free.Contains(n) && found.Add(n)) queue.Enqueue(n); }
        return doors.All(d => d.Any(found.Contains));
    }

    /// <summary>How far it is on foot, at most, from the way round to the next hiding place, and in which room. Measured in squares, so it is rather too long than too short.</summary>
    public static (float Metres, Room? Room) FarthestFromHide(Plan plan)
    {
        var sea = plan.Sea!;
        var owner = new Dictionary<(int X, int Z), Room?>();
        foreach (var r in plan.Rooms.Where(r => r.Reaches(sea.Main))) foreach (var c in r.Cells.Keys) owner[c] = r;
        foreach (var f in plan.Fixtures.Where(f => f.Room.Reaches(sea.Main) && f.Kind is "generator" or "tank" or "pillar" or "pool" or "screen"))
            foreach (var c in f.Room.Cells.Keys) if (f.Foot.Grow(-0.05f).Holds(new Vector2(c.X, c.Z) * Compass.Square)) owner.Remove(c);
        foreach (var w in plan.Ways.Where(w => w.B is not null && w.Walkable && w.Circuit is null && w.Level == sea.Main))
        {
            int x = Compass.SquareAt(w.At.X), z = Compass.SquareAt(w.At.Y), half = w.Kind == WayKind.Vent ? 0 : 1;
            for (int i = -half; i <= half; i++) owner[w.Facing % 2 == 0 ? (x, z + i) : (x + i, z)] = null;
        }
        var far = new Dictionary<(int X, int Z), int>();
        var queue = new Queue<(int X, int Z)>();
        foreach (var h in sea.Hides.Where(h => h.Room.Level == sea.Main))
        {
            var at = h.At + Compass.Flat(h.Facing) * 0.9f;
            var c = (Compass.SquareAt(at.X), Compass.SquareAt(at.Y));
            if (owner.ContainsKey(c) && far.TryAdd(c, 0)) queue.Enqueue(c);
        }
        while (queue.TryDequeue(out var c)) foreach (var (dx, dz) in Compass.Ways) { var n = (c.X + dx, c.Z + dz); if (owner.ContainsKey(n) && far.TryAdd(n, far[c] + 1)) queue.Enqueue(n); }
        var round = Round(plan);
        (float, Room?) most = (0, null);
        foreach (var (c, r) in owner.Where(o => o.Value is { } r && round.Contains(r)).OrderBy(o => o.Key))
        {
            // What nobody can walk to, such as a square between a pillar and a wall, does not count.
            if (!far.TryGetValue(c, out int squares)) continue;
            if (squares * Compass.Square > most.Item1) most = (squares * Compass.Square, r);
        }
        return most;
    }
}
