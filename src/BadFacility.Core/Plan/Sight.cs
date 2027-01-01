using System.Numerics;

namespace BadFacility.Core;

/// <summary>Finds out which rooms can be seen from which, and how far one can shoot, by drawing lines through every opening on the plan.</summary>
public static class Sight
{
    private const int Angles = 240;

    /// <summary>Fills in Room.Sees. Doors count as open and nothing stands in the way, so it never hides too much.</summary>
    public static void Fill(Plan plan)
    {
        foreach (var r in plan.Rooms) { r.Sees.Clear(); r.Sees.Add(r.Index); }
        void Pair(Room a, Room b) { a.Sees.Add(b.Index); b.Sees.Add(a.Index); }
        foreach (var w in plan.Ways) if (w.B is { } b) Pair(w.A, b);
        // One looks down the open ladder shaft from the hut. From the shaft room one sees the shaft, but no daylight.
        foreach (var c in plan.Climbs) if (!c.Lift && c.From != c.To) Pair(c.From, c.To);
        // Through a hall of several storeys one looks from the door of one storey down through that of another. Such a line is steep: it meets
        // the floor or the ceiling less than 12 m from either door. So these are all rooms it can come to, and it is never longer than 45 m.
        foreach (var hall in plan.Rooms.Where(r => r.Span > 1 && r.Kind == RoomKind.Room))
        {
            var near = new HashSet<Room>();
            foreach (var w in plan.WaysOf(hall)) if (w.Other(hall) is { } next)
            {
                var behind = new List<Room> { next };
                for (int i = 0; i < behind.Count; i++)
                    foreach (var v in plan.WaysOf(behind[i])) if (v.Other(behind[i]) is { } far && far != hall && v.Level == w.Level && Vector2.Distance(v.At, w.At) < 13 && !behind.Contains(far)) behind.Add(far);
                near.UnionWith(behind);
            }
            foreach (var a in near) foreach (var b in near) if (a != b) Pair(a, b);
        }
        for (int level = 0; level <= plan.Lowest; level++) Lines(plan, level, line => { for (int i = 0; i < line.Count; i++) for (int j = i + 1; j < line.Count; j++) Pair(line[i].Room, line[j].Room); });
    }

    /// <summary>The longest free line in metres. High racks and pillars end it. Past <paramref name="enough"/> it stops looking.</summary>
    public static float Longest(Plan plan, float enough = float.MaxValue)
    {
        float most = 0;
        for (int level = 1; level <= plan.Lowest; level++) Lines(plan, level, line => most = MathF.Max(most, line[^1].To - line[0].From), blocked: true, stop: () => most > enough);
        return most;
    }

    /// <summary>
    /// The two ends of lines on one storey that are longer than they may be, the worst first. Of all lines between the same two rooms it
    /// gives only the longest.
    /// </summary>
    internal static List<(Vector2 From, Vector2 To)> TooFar(Plan plan, int level, Func<IEnumerable<Room>, float> limit)
    {
        var worst = new Dictionary<(int, int), (float Over, Vector2 From, Vector2 To)>();
        float least = limit([]);
        Vector2 at = default, way = default;
        Lines(plan, level, line =>
        {
            float far = line[^1].To - line[0].From;
            if (far <= least) return;
            float over = far - limit(line.Select(l => l.Room));
            var ends = (Math.Min(line[0].Room.Index, line[^1].Room.Index), Math.Max(line[0].Room.Index, line[^1].Room.Index));
            if (over > 0 && (!worst.TryGetValue(ends, out var known) || known.Over < over)) worst[ends] = (over, at + way * line[0].From, at + way * line[^1].To);
        }, blocked: true, ray: (a, w) => (at, way) = (a, w));
        return [.. worst.OrderByDescending(w => w.Value.Over).ThenBy(w => w.Key).Select(w => (w.Value.From, w.Value.To))];
    }

    /// <summary>The longest free line that touches none of these rooms, and the longest of the others.</summary>
    public static (float Without, float With) LongestWithout(Plan plan, Func<Room, bool> these)
    {
        float without = 0, with = 0;
        for (int level = 1; level <= plan.Lowest; level++) Lines(plan, level, line =>
        {
            float far = line[^1].To - line[0].From;
            if (line.Any(l => these(l.Room))) with = MathF.Max(with, far); else without = MathF.Max(without, far);
        }, blocked: true);
        return (without, with);
    }

    /// <summary>Whether a line longer than this goes through a room from this number on. Asked before anything stands in the rooms, so it is on the safe side.</summary>
    internal static bool TooLong(Plan plan, int level, int first, float most)
    {
        bool found = false;
        Lines(plan, level, line => found |= line[^1].To - line[0].From > most && line.Any(l => l.Room.Index >= first), stop: () => found, from: w => w.A.Index >= first || w.B!.Index >= first);
        return found;
    }

    /// <summary>The same for lines through one room, when what stands in it is known already. High racks and pillars of others may still end them.</summary>
    internal static bool TooLongThrough(Plan plan, int level, Room room, float most)
    {
        bool found = false;
        Lines(plan, level, line => found |= line[^1].To - line[0].From > most && line.Any(l => l.Room == room), blocked: true, stop: () => found, from: w => w.A == room || w.B == room);
        return found;
    }

    /// <param name="from">Only lines through these openings, or through all of them.</param>
    /// <param name="ray">Told before each line from where it is measured, and which way.</param>
    private static void Lines(Plan plan, int level, Action<List<(Room Room, float From, float To)>> found, bool blocked = false, Func<bool>? stop = null, Func<Way, bool>? from = null, Action<Vector2, Vector2>? ray = null)
    {
        var owner = new Dictionary<(int, int), Room>();
        foreach (var r in plan.Rooms.Where(r => r.Reaches(level))) foreach (var c in r.Cells.Keys) owner.TryAdd(c, r);
        var ways = plan.Ways.Where(w => w.B is not null && w.Level == level).ToList();
        // The squares inside the walls, where an opening lets one look through.
        var gaps = new HashSet<(int, int)>();
        foreach (var w in ways)
        {
            var area = Area.Before(w.At - Compass.Flat(w.Facing) * 0.25f, w.Facing, w.Width + 0.4f, 0.5f);
            for (float x = area.X0 + 0.05f; x < area.X1; x += 0.1f) for (float z = area.Z0 + 0.05f; z < area.Z1; z += 0.1f) gaps.Add((Compass.SquareAt(x), Compass.SquareAt(z)));
        }
        if (blocked) foreach (var a in plan.Fixtures.Where(f => f.Room.Level == level || f.Machine && f.Room.Reaches(level) && f.Height > (f.Room.Level - level) * Planner.Storey + 1.8f).Select(f => f.Blocks).OfType<Area>())
            for (int x = Compass.SquareAt(a.X0); x <= Compass.SquareAt(a.X1); x++) for (int z = Compass.SquareAt(a.Z0); z <= Compass.SquareAt(a.Z1); z++) owner.Remove((x, z));
        // As one array, because a proof asks for millions of squares: the number of the room there, or one of these two.
        const int rock = -1, gap = -2;
        var known = owner.Keys.Concat(gaps).ToList();
        if (known.Count == 0) return;
        int x0 = known.Min(s => s.Item1) - 1, z0 = known.Min(s => s.Item2) - 1, nx = known.Max(s => s.Item1) + 2 - x0, nz = known.Max(s => s.Item2) + 2 - z0;
        var squares = new int[nx * nz];
        Array.Fill(squares, rock);
        foreach (var (x, z) in gaps) squares[(z - z0) * nx + x - x0] = gap;
        foreach (var ((x, z), r) in owner) squares[(z - z0) * nx + x - x0] = r.Index;
        List<(Room, float, float)> line = [];
        List<(Room Room, float From, float To)> behind = [], before = [];
        foreach (var w in from is null ? ways : ways.Where(from))
            for (int k = -3; k <= 3; k++)
            {
                if (stop?.Invoke() == true) return;
                var at = w.At + Compass.Flat(w.Facing + 1) * (w.Width / 2 * k / 3.2f);
                for (int a = 0; a < Angles; a++)
                {
                    float angle = (a + 0.5f) * Geo.Pi / Angles;
                    var way = new Vector2(Geo.Cos(angle), Geo.Sin(angle));
                    line.Clear();
                    Walk(at, -way, behind);
                    Walk(at, way, before);
                    for (int i = behind.Count - 1; i >= 0; i--) line.Add((behind[i].Room, -behind[i].To, -behind[i].From));
                    line.AddRange(before);
                    if (line.Count > 1) { ray?.Invoke(at, way); found(line); }
                }
            }

        void Walk(Vector2 from, Vector2 way, List<(Room Room, float From, float To)> rooms)
        {
            const float step = 0.2f;
            rooms.Clear();
            int last = rock;
            for (float t = 0; ; t += step)
            {
                var p = from + way * t;
                // There is rock all around, so no line leaves the array.
                int there = squares[(Compass.SquareAt(p.Y) - z0) * nx + Compass.SquareAt(p.X) - x0];
                if (there == rock) return;
                if (there == gap) continue;
                if (there == last) rooms[^1] = rooms[^1] with { To = t }; else rooms.Add((plan.Rooms[there], t, t));
                last = there;
            }
        }
    }
}
