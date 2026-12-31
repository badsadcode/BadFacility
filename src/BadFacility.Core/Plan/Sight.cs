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
        for (int level = 0; level <= plan.Lowest; level++) Lines(plan, level, line => { for (int i = 0; i < line.Count; i++) for (int j = i + 1; j < line.Count; j++) Pair(line[i].Room, line[j].Room); });
    }

    /// <summary>The longest free line in metres. High racks and pillars end it. Past <paramref name="enough"/> it stops looking.</summary>
    public static float Longest(Plan plan, float enough = float.MaxValue)
    {
        float most = 0;
        for (int level = 1; level <= plan.Lowest; level++) Lines(plan, level, line => most = MathF.Max(most, line[^1].To - line[0].From), blocked: true, stop: () => most > enough);
        return most;
    }

    private static void Lines(Plan plan, int level, Action<List<(Room Room, float From, float To)>> found, bool blocked = false, Func<bool>? stop = null)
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
        if (blocked) foreach (var f in plan.Fixtures.Where(f => f.Kind is "rack" or "pillar" && f.Room.Level == level))
            for (int x = Compass.SquareAt(f.Foot.X0 + 0.26f); x <= Compass.SquareAt(f.Foot.X1 - 0.26f); x++) for (int z = Compass.SquareAt(f.Foot.Z0 + 0.26f); z <= Compass.SquareAt(f.Foot.Z1 - 0.26f); z++) owner.Remove((x, z));
        foreach (var w in ways)
            for (int k = -3; k <= 3; k++)
            {
                if (stop?.Invoke() == true) return;
                var at = w.At + Compass.Flat(w.Facing + 1) * (w.Width / 2 * k / 3.2f);
                for (int a = 0; a < Angles; a++)
                {
                    float angle = (a + 0.5f) * Geo.Pi / Angles;
                    var way = new Vector2(Geo.Cos(angle), Geo.Sin(angle));
                    var line = new List<(Room, float, float)>();
                    float back = Walk(at, -way, out var behind), ahead = Walk(at, way, out var before);
                    for (int i = behind.Count - 1; i >= 0; i--) line.Add((behind[i].Room, -behind[i].To, -behind[i].From));
                    line.AddRange(before);
                    if (line.Count > 1) found(line);
                }
            }

        float Walk(Vector2 from, Vector2 way, out List<(Room Room, float From, float To)> rooms)
        {
            const float step = 0.2f;
            rooms = [];
            float t = 0;
            for (; ; t += step)
            {
                var p = from + way * t;
                var square = (Compass.SquareAt(p.X), Compass.SquareAt(p.Y));
                if (owner.TryGetValue(square, out var room)) { if (rooms.Count > 0 && rooms[^1].Room == room) rooms[^1] = (room, rooms[^1].From, t); else rooms.Add((room, t, t)); }
                else if (!gaps.Contains(square)) return t;
            }
        }
    }
}
