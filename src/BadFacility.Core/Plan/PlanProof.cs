using System.Numerics;

namespace BadFacility.Core;

/// <summary>
/// The proof of section 6 on the drawing, before anything is built. It is quick, so bad layouts cost little.
/// WalkProof later asks the same questions again on the finished collision mesh, without knowing the plan.
/// </summary>
public static class PlanProof
{
    /// <summary>How far one may shoot, and how far the second way out has to be from the first.</summary>
    public const float LongestSight = 45, FarOut = 24;

    public static List<Check> Run(Plan plan)
    {
        var checks = new List<Check>();
        void Say(string id, string rule, bool ok, string detail) => checks.Add(new(id, rule, ok, detail));
        var below = plan.Rooms.Where(r => r.Kind != RoomKind.Shaft).ToList();
        Room hall = plan.Room("generator_hall"), house = plan.Room("lift_house"), hut = plan.Room("ladder_hut");
        var person = plan.Recipe.Person;

        // Two ways in, each on its own. Nobody brings power along, so the generator has to be found in the dark.
        var missed = new List<string>();
        foreach (var way in new[] { house, hut })
        {
            // Whoever rode down has used up the last of the power.
            var dark = Reach(plan, way == house ? [house, plan.Arrival] : [hut], person, power: false);
            if (!dark.Contains(hall)) missed.Add($"{hall.Id} without power from {way.Id}");
            var lit = Reach(plan, dark, person, power: true);
            missed.AddRange(below.Where(r => !lit.Contains(r)).Select(r => $"{r.Id} from {way.Id}"));
        }
        Say("reach", "Everything can be reached from each way in", missed.Count == 0, missed.Count == 0 ? $"{below.Count} rooms from 2 ways in" : string.Join(", ", missed));

        // Walk from every room without power. Only the hut counts as out, because the lift may be dead.
        var trapped = below.Where(r => r != house && !Reach(plan, [r], person, power: false).Contains(hut)).Select(r => r.Id).ToList();
        Say("trapped", "From everywhere there is a way out without power, keys or help", trapped.Count == 0, trapped.Count == 0 ? "by ladder" : string.Join(", ", trapped));

        // Below the first floor, holding the stairs must not mean holding everybody.
        var caught = below.Where(r => r.Level > 1 && r.Job != "stairwell" && !Reach(plan, [r], person, power: false, without: plan.Rooms.First(s => s.Job == "stairwell" && s.Level == r.Level)).Contains(hut)).Select(r => r.Id).ToList();
        Say("storeys", "Each lower storey has a second way up besides its stairs", caught.Count == 0, caught.Count > 0 ? string.Join(", ", caught) : plan.Lowest == 1 ? "one floor" : $"{plan.Lowest} floors");

        // A door may not hide what opens it.
        var first = Reach(plan, [plan.Arrival], person, power: false);
        var wrong = plan.Ways.Where(w => w.Circuit is { } c && w.Kind == WayKind.Door && !first.Contains(SourceOf(plan, c))).Select(w => w.Id).ToList();
        Say("keys", "Power comes before the doors that need it", wrong.Count == 0, wrong.Count == 0 ? $"{plan.Ways.Count(w => w.Circuit is not null && w.Kind == WayKind.Door)} door waits for the generator" : string.Join(", ", wrong));

        var narrow = new List<string>();
        foreach (var r in plan.Rooms.Where(r => r.Kind == RoomKind.Corridor && Narrowest(r) < 2.8f)) narrow.Add($"{r.Id} is {Narrowest(r):0.0} m wide");
        foreach (var r in plan.Rooms.Where(r => r.Level >= 1 && r.Kind is RoomKind.Room or RoomKind.Corridor && r.Height < 3.2f)) narrow.Add($"{r.Id} is {r.Height:0.0} m high");
        foreach (var w in plan.Ways.Where(w => w.B?.Level >= 1 && w.Kind is WayKind.Door or WayKind.Open && w.Width < 2.2f && w.B?.Kind != RoomKind.Shaft)) narrow.Add($"{w.Id} is {w.Width:0.0} m wide");
        Say("squad", "Corridors at least 2.8 m, doors 2.2 m, ceilings 3.2 m", narrow.Count == 0, narrow.Count == 0 ? "wide enough" : string.Join(", ", narrow));

        var doors = plan.WaysOf(hall).Where(w => w.Kind is WayKind.Door or WayKind.Open).ToList();
        int open = doors.Count(w => w.Circuit is null), vents = plan.WaysOf(hall).Count(w => w.Kind == WayKind.Vent), cover = plan.Places.Count(p => p.Room == hall && p.Tags.Contains("cover"));
        Say("defend", "The hall has two to four ways in, a quiet way out and cover", open is >= 2 and <= 4 && vents > 0 && cover >= 3, $"{open} ways in, {vents} vent, {cover} pieces of cover");
        Say("loop", "There is another way round", OnLoop(plan, hall), "around the generator hall");

        var stuck = new List<string>();
        foreach (var e in plan.Recipe.Enemies)
        {
            int routes = Routes(plan, hall, e);
            if (routes < 2) stuck.Add($"{e.Name} has {routes} routes into the hall");
        }
        Say("enemies", "Each enemy has two routes to the hall", stuck.Count == 0, stuck.Count == 0 ? string.Join(", ", plan.Recipe.Enemies.Select(e => $"{e.Name} {Routes(plan, hall, e)}")) : string.Join(", ", stuck));

        // The planner may only build around locked rooms, never move them. Storeys that are not planned yet cannot have theirs.
        var there = Purpose.Get(plan.Recipe.Purpose).Lockable(plan.Recipe).Where(r => r.Level <= plan.Lowest).Select(r => r.Id).ToHashSet();
        var locks = plan.Recipe.Locks.Where(l => l.State != LockState.New && there.Contains(l.Room)).ToList();
        var moved = locks.Where(l => !plan.Rooms.Any(r => r.Id == l.Room && l.Matches(r))).Select(l => l.Room).ToList();
        if (locks.Count > 0) Say("locks", "Locked rooms are where and as they were", moved.Count == 0, moved.Count == 0 ? $"{locks.Count} locked" : string.Join(", ", moved));

        float sight = Sight.Longest(plan, LongestSight);
        Say("sight", $"No line of sight over {LongestSight} m", sight <= LongestSight, sight <= LongestSight ? $"{sight:0} m" : $"at least {sight:0} m");

        // While the floors are planned one after the other, the prize may still be missing.
        if (plan.Recipe.PrizeWalk > 0 && plan.Prize is { } prize)
        {
            // Measured from opening to opening. Whoever cuts the corners saves a little, and the finished mesh must not be shorter than promised.
            float walk = WalkTo(plan, prize), asked = plan.Recipe.PrizeWalk * 1.05f + 2;
            Say("prize", $"The plan leaves at least {plan.Recipe.PrizeWalk:0} m between generator and prize, and some to spare", walk >= asked, $"about {walk:0} m");
        }

        float far = Vector2.Distance(plan.Room("lift_shaft").Middle, plan.Room("ladder_shaft").Middle);
        Say("escape", $"The ladder is at least {FarOut} m from the lift", far >= FarOut, $"{far:0} m");
        // Nothing claims to be a way for heavy cargo in this version, and a promise nobody makes cannot be broken.
        var heavy = plan.Rooms.Where(r => r.Roles.Contains("heavy")).ToList();
        Say("heavy", heavy.Count == 0 ? "Heavy cargo: no place promises it yet, so nothing to check" : "Heavy cargo gets out", heavy.Count == 0, heavy.Count == 0 ? "no place claims it" : "not provable yet");

        var ground = new List<string>();
        foreach (var (hole, slack) in plan.Ground.Holes) if (!plan.Buildings.Any(b => b.Outer.Holds(hole.Grow(slack)))) ground.Add($"the hole at {hole.Middle} is not covered");
        var feet = plan.Buildings.Select(b => (b.Id, Foot: b.Outer.Grow(1.5f))).Concat(plan.Signs.Select(s => (Id: s.Above, s.Foot))).ToList();
        for (int i = 0; i < feet.Count; i++) for (int j = i + 1; j < feet.Count; j++) if (feet[i].Foot.Grow(0.5f).Touches(feet[j].Foot)) ground.Add($"{feet[i].Id} stands in {feet[j].Id}");
        foreach (var b in plan.Buildings) { var before = Area.Before(b.Door.At, b.Door.Facing, 4, 6); if (feet.Any(f => f.Id != b.Id && f.Foot.Touches(before))) ground.Add($"the door of {b.Id} is blocked"); }
        Say("ground", "Buildings cover their holes and stand clear of each other", ground.Count == 0, ground.Count == 0 ? $"{plan.Buildings.Count} buildings" : string.Join(", ", ground));
        return checks;
    }

    /// <summary>
    /// The shortest way on foot from the generator to the door of a room, in straight lines from opening to opening. Ladders and the lift cost
    /// nothing, and neither does walking around what stands in a room, so the real way is rather longer.
    /// </summary>
    public static float WalkTo(Plan plan, Room goal)
    {
        // Whatever joins rooms is a point: an opening, a ladder, or the lift with all its stops.
        var points = plan.Ways.Where(w => w.Walkable).Select(w => (w.At, Rooms: new[] { w.A, w.B }))
            .Concat(plan.Climbs.Select(c => (At: new Vector2(c.Bottom.X, c.Bottom.Z), Rooms: c.Lift ? [.. c.Stops.Select(s => s.Room)] : new Room?[] { c.From, c.To }))).ToList();
        var start = plan.Fixture("generator");
        var far = points.Select(p => p.Rooms.Contains(start.Room) ? Vector2.Distance(p.At, start.Foot.Middle) : float.PositiveInfinity).ToArray();
        var open = Enumerable.Range(0, points.Count).ToHashSet();
        while (open.Count > 0)
        {
            int at = open.MinBy(i => (far[i], i));
            if (float.IsInfinity(far[at]) || points[at].Rooms.Contains(goal)) return far[at];
            open.Remove(at);
            foreach (int to in open) if (points[to].Rooms.Any(r => r is not null && points[at].Rooms.Contains(r))) far[to] = MathF.Min(far[to], far[at] + Vector2.Distance(points[at].At, points[to].At));
        }
        return float.PositiveInfinity;
    }

    private static Room SourceOf(Plan plan, string circuit) => plan.Fixtures.First(f => f.Id == plan.Circuits.First(c => c.Id == circuit).Source).Room;

    /// <summary>Whether a body gets through an opening from one side.</summary>
    public static bool Passes(Way w, Room from, Body who, bool power) =>
        w.Walkable && w.Kind != WayKind.Landing && w.Width >= who.Width && w.Height >= who.Lowest && (w.Circuit is null || power || w.Release == from);

    private static HashSet<Room> Reach(Plan plan, IEnumerable<Room> from, Body who, bool power, Room? without = null)
    {
        var seen = new HashSet<Room>(from);
        var queue = new Queue<Room>(seen);
        while (queue.TryDequeue(out var r))
        {
            foreach (var w in plan.WaysOf(r)) if (w.Other(r) is { } to && to != without && Passes(w, r, who, power) && seen.Add(to)) queue.Enqueue(to);
            foreach (var c in plan.Climbs)
            {
                if (c.Lift) { if (power && c.Stops.Any(s => s.Room == r)) foreach (var s in c.Stops) if (seen.Add(s.Room)) queue.Enqueue(s.Room); continue; }
                if (c.From == r && seen.Add(c.To)) queue.Enqueue(c.To);
                if (c.To == r && seen.Add(c.From)) queue.Enqueue(c.From);
            }
        }
        return seen;
    }

    /// <summary>Whether two doors of a room lead to each other without crossing it. Vents and locked doors do not count.</summary>
    public static bool OnLoop(Plan plan, Room hall) => Groups(plan, hall, w => w.Kind is WayKind.Door or WayKind.Open && w.Circuit is null).Any(n => n >= 2);

    /// <summary>In how many ways a body can come into a room from the rest of the station.</summary>
    public static int Routes(Plan plan, Room hall, Body who) => Groups(plan, hall, w => w.Circuit is null && w.Kind != WayKind.Landing && w.Walkable && w.Width >= who.Width && w.Height >= who.Lowest).DefaultIfEmpty(0).Max();

    /// <summary>For each part the station falls into without this room: how many openings of the room lead there.</summary>
    private static IEnumerable<int> Groups(Plan plan, Room hall, Func<Way, bool> fits)
    {
        var seen = new HashSet<Room> { hall };
        foreach (var start in plan.WaysOf(hall).Where(fits).Select(w => w.Other(hall)).OfType<Room>())
        {
            if (!seen.Add(start)) continue;
            var group = new HashSet<Room> { start };
            var queue = new Queue<Room>(group);
            while (queue.TryDequeue(out var r)) foreach (var w in plan.WaysOf(r).Where(fits)) if (w.Other(r) is { } to && to != hall && group.Add(to)) { seen.Add(to); queue.Enqueue(to); }
            yield return plan.WaysOf(hall).Count(w => fits(w) && w.Other(hall) is { } o && group.Contains(o));
        }
    }

    /// <summary>The shorter side of the largest square that fits everywhere along a corridor, in metres.</summary>
    private static float Narrowest(Room r) => r.Cells.Keys.Min(c =>
    {
        int Run(int dx, int dz) { int n = 0; while (r.At(c.X + dx * (n + 1), c.Z + dz * (n + 1)) != Cell.None) n++; return n; }
        return Math.Min(Run(1, 0) + Run(-1, 0), Run(0, 1) + Run(0, -1)) + 1;
    }) * Compass.Square;
}
