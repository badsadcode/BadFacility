using System.Numerics;

namespace BadFacility.Core;

/// <summary>Cables and pipes that follow the plan, lamps, names on the walls, and what fell off the ceiling.</summary>
public sealed partial class Builder
{
    /// <summary>Cables run at one height everywhere: above the doors and below the lowest ceiling.</summary>
    private const float TrayHeight = 3.0f, TrayInset = 0.22f, PipeInset = 0.52f;

    private sealed record Name(Room Room, string[] Lines, Vector3 At, Vector3 Front, float High, Vector3 Color);
    private readonly List<Name> _names = [];

    private void Dress()
    {
        if (_level == 0) foreach (var n in _names) for (int i = 0; i < n.Lines.Length; i++) Letters.Write(On(n.Room).Mesh, n.Lines[i], n.At - Vector3.UnitY * (i * n.High * 1.35f) + n.Front * 0.012f, n.Front, n.High, n.Color);
        if (_plan.Sea is null) Cables(); else Wiring();
        foreach (var r in _plan.Rooms.Where(r => r.Kind is not RoomKind.Shaft and not RoomKind.Vent)) { Lamps(r); if (_level == 0) Rubble(r); }
    }

    // ---------------------------------------------------------------- names

    /// <summary>
    /// Beside each door the name of what is behind it, and which way is out. Out is always the ladder: it works without power. In a sunken
    /// station it is the dock, and in the other direction the diver's lock.
    /// </summary>
    private void PlanNames()
    {
        var sea = _plan.Sea;
        var toExit = Tree(sea is null ? _plan.Room("ladder_shaft") : sea.Dock.Room);
        var toEscape = sea is null ? [] : Tree(sea.Escape);
        string word = sea is null ? "EXIT" : "DOCK";
        foreach (var r in _plan.Rooms.Where(r => r.Level >= 1 && r.Kind is RoomKind.Room or RoomKind.Corridor))
            foreach (var w in _plan.WaysOf(r).Where(w => w.Kind is WayKind.Door or WayKind.Open or WayKind.Landing or WayKind.Bulkhead))
            {
                var other = w.Other(r)!;
                // On the balcony of a round hall the floor is that of the door, not that of the room.
                float floor = w.Bottom;
                var lines = new List<string>();
                if (sea is not null && (other.Job == "passage" || r.Job == "passage")) lines.AddRange(Beyond(sea, other.Job == "passage" ? _plan.WaysOf(other).First(o => o != w).Other(other)! : other));
                else if (other.Job == "stairwell") lines.AddRange(["STAIRS", w.Level < other.Level ? "DOWN" : "UP"]);
                else if (other.Kind == RoomKind.Room) lines.AddRange(other.Job.ToUpperInvariant().Split('_'));
                if (other.Id == "lift_shaft") lines.Add("LIFT");
                if (toEscape.GetValueOrDefault(r) == w && !lines.Contains("ESCAPE")) lines.Add("ESCAPE");
                bool exit = toExit.GetValueOrDefault(r) == w && !lines.Contains(word);
                foreach (var e in r.Edges)
                {
                    var hole = HolesIn(r, e).FirstOrDefault(h => h.Way == w);
                    if (hole is null) continue;
                    const float high = 0.21f;
                    // Seen from inside the room, "along" runs to the left or to the right. Try both sides of the door.
                    var front = Geo.Flat(e.Inward, 0);
                    var right = Vector3.Cross(Vector3.UnitY, front);
                    bool sameWay = right.X * e.Along.X + right.Z * e.Along.Y > 0;
                    bool placed = false;
                    foreach (bool after in new[] { true, false })
                    {
                        var text = exit ? [.. lines, (after == sameWay ? "<" : "") + word + (after == sameWay ? "" : ">")] : lines.ToArray();
                        if (text.Length == 0) break;
                        float wide = text.Max(t => Letters.Width(t, high)), s0 = after ? hole.To + 0.3f : hole.From - 0.3f - wide, s1 = s0 + wide;
                        if (s0 < 0.15f || s1 > e.Length - 0.15f || HolesIn(r, e).Any(h => h.From < s1 + 0.1f && h.To > s0 - 0.1f)) continue;
                        Vector2 a = e.From + e.Along * s0, b = e.From + e.Along * s1 + e.Inward * 0.4f;
                        var area = new Area(MathF.Min(a.X, b.X), MathF.Min(a.Y, b.Y), MathF.Max(a.X, b.X), MathF.Max(a.Y, b.Y));
                        if (_plan.Places.Any(p => p.Room == r && p.Size.Y > 1.55f && p.Foot.Touches(area)) || _plan.Controls.Any(c => area.Grow(0.1f).Holds(new Vector2(c.At.X, c.At.Z)) && c.At.Y < r.Ceiling && c.At.Y > w.Bottom + 1.5f) || Taken(r, area)) continue;
                        var left = Geo.Flat(e.From + e.Along * (sameWay ? s0 : s1), w.Bottom + 2.4f);
                        _names.Add(new(r, text, left, front, high, _dark * 0.7f));
                        _keepWall.Add((Geo.Flat(e.From + e.Along * (s0 + s1) / 2, w.Bottom + 2), wide / 2));
                        placed = true;
                        break;
                    }
                    // The flat wall of a round hall is too short, so the name goes over the door, above the cables.
                    if (!placed && r.Circular)
                    {
                        var text = exit ? [.. lines, "EXIT"] : lines.ToArray();
                        for (int i = 0; i < text.Length; i++)
                        {
                            float wide = Letters.Width(text[i], high * 1.3f), s = (hole.From + hole.To) / 2 - wide / 2 * (sameWay ? 1 : -1);
                            _names.Add(new(r, [text[i]], Geo.Flat(e.From + e.Along * s, floor + 3.65f + (text.Length - 1 - i) * high * 1.8f), front, high * 1.3f, _dark * 0.7f));
                        }
                    }
                }
            }
        foreach (var c in _plan.Controls) _keepWall.Add((c.At, c.Kind == "pump" ? 0.5f : 0.2f));
        if (sea is null) return;
        // Above each pump panel, which building it empties.
        foreach (var s in sea.Sections.Where(s => s.Pump is not null))
        {
            Vector3 front = Compass.Vector(s.Pump!.Facing), right = Vector3.Cross(Vector3.UnitY, front);
            var room = _plan.Rooms.First(r => s.Pump.At.Y > r.Floor && s.Pump.At.Y < r.Ceiling && r.Holds(new Vector2(s.Pump.At.X, s.Pump.At.Z) + Compass.Flat(s.Pump.Facing) * 0.3f));
            string[] text = ["PUMP", "BLOCK " + s.Id.Split('_')[^1]];
            _names.Add(new(room, text, s.Pump.At + Vector3.UnitY * 1.2f - right * (Letters.Width(text[1], 0.15f) / 2), front, 0.15f, _dark * 0.7f));
        }
    }

    /// <summary>What a pressure door or a passage says about the building behind it.</summary>
    private static IEnumerable<string> Beyond(Sea sea, Room room)
    {
        var block = sea.Blocks.First(b => b.Rooms.Contains(room));
        string[] name = block.Theme switch { "landmark" => ["GREAT", "HALL"], "purpose" => ["RESEARCH"], var t => [t.ToUpperInvariant()] };
        return block.Theme is "dock" or "escape" ? name : [.. name, "BLOCK " + (block.Index + 1)];
    }

    /// <summary>For every room the opening that leads towards one of them, by the fewest openings.</summary>
    /// <param name="level">Only this storey, or all of them.</param>
    private Dictionary<Room, Way> Tree(Room root, int? level = null)
    {
        var way = new Dictionary<Room, Way>();
        var queue = new Queue<Room>([root]);
        while (queue.TryDequeue(out var r))
            foreach (var w in _plan.WaysOf(r).Where(w => w.Kind is WayKind.Door or WayKind.Open or WayKind.Bulkhead && (level is null || w.Level == level)))
                if (w.Other(r) is { } to && to != root && to.Kind != RoomKind.Shaft && way.TryAdd(to, w)) queue.Enqueue(to);
        return way;
    }

    // ---------------------------------------------------------------- cables and pipes

    /// <summary>Where along the walls an opening or a point is, in metres from the first corner.</summary>
    private static float Along(Room r, Vector2 face)
    {
        float sum = 0, best = 0, near = float.MaxValue;
        foreach (var e in r.Edges)
        {
            float s = Math.Clamp(Vector2.Dot(face - e.From, e.Along), 0, e.Length), d = Vector2.Distance(face, e.From + e.Along * s);
            if (d < near - 1e-4f) (near, best) = (d, sum + s);
            sum += e.Length;
        }
        return best;
    }

    /// <summary>A line along the walls between two places on them, the shorter way round that keeps off the stairs.</summary>
    private List<Vector2> Around(Room r, float from, float to, float inset)
    {
        float all = r.Edges.Sum(e => e.Length);
        List<Vector2> Forward(float a, float b)
        {
            if (b < a) b += all;
            var line = new List<Vector2>();
            float sum = 0;
            for (int i = 0; i < r.Edges.Count * 2; i++)
            {
                var e = r.Edges[i % r.Edges.Count];
                var next = r.Edges[(i + 1) % r.Edges.Count];
                if (a >= sum && a < sum + e.Length + 1e-4f && line.Count == 0) line.Add(e.From + e.Along * (a - sum) + e.Inward * inset);
                if (line.Count > 0)
                {
                    if (b <= sum + e.Length + 1e-4f) { line.Add(e.From + e.Along * (b - sum) + e.Inward * inset); return line; }
                    line.Add(e.To + (e.Inward + next.Inward) * (inset / (1 + Vector2.Dot(e.Inward, next.Inward))));
                }
                sum += e.Length;
            }
            return line;
        }
        float Cost(List<Vector2> l)
        {
            float sum = 0;
            for (int i = 1; i < l.Count; i++)
            {
                sum += Vector2.Distance(l[i - 1], l[i]);
                var box = new Area(MathF.Min(l[i - 1].X, l[i].X), MathF.Min(l[i - 1].Y, l[i].Y), MathF.Max(l[i - 1].X, l[i].X), MathF.Max(l[i - 1].Y, l[i].Y)).Grow(0.2f);
                if (_plan.Fixtures.Any(f => f.Room == r && f.Kind == "stairs" && f.Foot.Touches(box))) sum += 100;
            }
            return sum;
        }
        var one = Forward(from, to);
        var two = Forward(to, from);
        if (Cost(one) <= Cost(two)) return one;
        two.Reverse();
        return two;
    }

    private void Cables()
    {
        if (_level == 2) return;
        var machine = _plan.Fixture("generator");
        var hall = machine.Room;
        var parent = Tree(hall, 1);
        var fuel = new HashSet<Room>();
        for (var r = _plan.Room("store"); r != hall && parent.TryGetValue(r, out var w); r = w.Other(r)!) fuel.Add(r);

        // From the machine straight to a wall, over people's heads, and not across the stairs.
        Vector2 middle = machine.Foot.Middle, wall = default;
        float near = float.MaxValue;
        foreach (var e in hall.Edges)
        {
            float d = Vector2.Dot(middle - e.From, e.Inward);
            var foot = middle - e.Inward * d;
            var lane = new Area(MathF.Min(middle.X, foot.X), MathF.Min(middle.Y, foot.Y), MathF.Max(middle.X, foot.X), MathF.Max(middle.Y, foot.Y)).Grow(0.6f);
            if (_plan.Fixtures.Any(f => f.Kind == "stairs" && f.Foot.Touches(lane))) d += 50;
            if (d < near) (near, wall) = (d, foot);
        }
        var inwards = Geo.Normal(Geo.Flat(middle - wall, 0));
        var across = Vector3.Cross(inwards, Vector3.UnitY);
        float height = hall.Floor + TrayHeight;
        Tray(hall, [wall + new Vector2(inwards.X, inwards.Z) * TrayInset, middle], height);
        if (fuel.Count > 0)
        {
            Vector3 a = Geo.Flat(wall, height) + inwards * PipeInset + across * 0.7f, b = Geo.Flat(middle, height) + across * 0.7f;
            On(hall).Mesh.Pipe([a, b, b - Vector3.UnitY * 0.75f], 0.07f, Material.Metal, _style["pipe"], 8);
        }
        Follow(hall, wall, parent, fuel, height);
        // Each lower storey gets its cable down the wall of its staircase.
        for (int level = 2; level <= _plan.Lowest; level++)
        {
            var stairs = _plan.Rooms.First(r => r.Job == "stairwell" && r.Level == level);
            var door = _plan.WaysOf(stairs).First(w => w.Level < level);
            Vector2 at = door.Face(stairs) + Compass.Flat(door.Facing + 1) * 2.4f, off = at + Compass.Flat(door.Into(stairs)) * TrayInset;
            float low = stairs.Floor + TrayHeight, up = door.Bottom + TrayHeight;
            On(stairs).Mesh.Beam(Geo.Flat(off, low), Geo.Flat(off, up), 0.26f, 0.05f, Material.Metal, _dark, Compass.Vector(door.Into(stairs)));
            Tray(stairs, [door.Face(stairs) + Compass.Flat(door.Into(stairs)) * TrayInset, off], up);
            Follow(stairs, at, Tree(stairs, level), [], low);
        }
    }

    /// <summary>Lays the cable from a point on the wall of one room to all rooms of the tree.</summary>
    private void Follow(Room hall, Vector2 wall, Dictionary<Room, Way> parent, HashSet<Room> fuel, float height)
    {
        foreach (var (room, back) in parent.OrderBy(p => p.Key.Index))
        {
            // From the opening towards the generator to all openings that lead farther away.
            var before = back.Other(room)!;
            float here = Along(room, back.Face(room));
            float there = before == hall ? Along(hall, wall) : Along(before, parent[before].Face(before));
            float opening = Along(before, back.Face(before));
            Tray(before, Around(before, there, opening, TrayInset), height);
            Vector2 p = back.Face(before) + Compass.Flat(back.Into(before)) * TrayInset, q = back.Face(room) + Compass.Flat(back.Into(room)) * TrayInset;
            Tray(before, [p, q], height);
            // At a dead end the cable finishes in a box beside the door.
            if (!parent.Values.Any(w => w != back && (w.A == room || w.B == room)))
            {
                var end = Around(room, here, here + 2.0f <= room.Edges.Sum(e => e.Length) ? here + 2.0f : here - 2.0f, TrayInset);
                Tray(room, end, height);
                On(room).Mesh.Box(Area.Around(end[^1], 0.3f, 0.3f), height - 0.25f, height + 0.12f, Material.Metal, _steel);
            }
            if (!fuel.Contains(room)) continue;
            // The fuel line runs beside it, from the store to the machine.
            const float beside = 0.7f;
            var line = Around(before, there + (before == hall ? beside : -beside), opening + beside, PipeInset);
            On(before).Mesh.Pipe([.. line.Select(v => Geo.Flat(v, height))], 0.07f, Material.Metal, _style["pipe"], 8);
            Vector2 shift = AlongAt(before, back.Face(before)) * beside;
            On(before).Mesh.Pipe([Geo.Flat(back.Face(before) + Compass.Flat(back.Into(before)) * PipeInset + shift, height), Geo.Flat(back.Face(room) + Compass.Flat(back.Into(room)) * PipeInset + shift, height)], 0.07f, Material.Metal, _style["pipe"], 8);
            if (room.Id == "store") { var o = Geo.Flat(back.Face(room) + Compass.Flat(back.Into(room)) * PipeInset + shift, height); On(room).Mesh.Pipe([o, o + Vector3.UnitY * (room.Ceiling - height)], 0.07f, Material.Metal, _style["pipe"], 8); }
        }
    }

    private static Vector2 AlongAt(Room r, Vector2 face) => r.Edges.MinBy(e => { float s = Math.Clamp(Vector2.Dot(face - e.From, e.Along), 0, e.Length); return Vector2.Distance(face, e.From + e.Along * s); }).Along;

    private void Tray(Room r, List<Vector2> line, float y)
    {
        var b = On(r).Mesh;
        for (int i = 1; i < line.Count; i++)
        {
            Vector3 p = Geo.Flat(line[i - 1], y), q = Geo.Flat(line[i], y);
            if (Vector3.Distance(p, q) < 0.02f) continue;
            b.Beam(p, q, 0.26f, 0.05f, Material.Metal, _dark, Vector3.UnitY);
            if (_level > 0) continue;
            var side = Vector3.Cross(Geo.Normal(q - p), Vector3.UnitY);
            for (int k = -1; k <= 1; k++) b.Beam(p + side * (k * 0.07f) + Vector3.UnitY * 0.045f, q + side * (k * 0.07f) + Vector3.UnitY * 0.045f, 0.045f, 0.045f, Material.Paint, k == 0 ? Geo.Linear(_plan.Recipe.OwnerColor) * 0.5f : _style["cable"], Vector3.UnitY, false);
        }
    }

    // ---------------------------------------------------------------- lamps

    private void Lamps(Room r)
    {
        var rng = Rng.For(_seed, "lamps " + r.Id);
        var shape = _style.Lamps;
        var b = On(r).Mesh;
        bool hall = r.Height > 6;
        // In high rooms they hang on chains; over a staircase, higher than anybody on its balcony.
        float usual = !hall ? r.Ceiling - 0.1f : r.Job == "stairwell" ? r.Ceiling - 1 : MathF.Min(r.Floor + 7.4f, r.Ceiling - 0.8f);
        // Where each hangs, and what it hangs from.
        List<(Vector2 At, float Y, float From)> spots = r.Atrium ? AtriumLamps(r) : [.. LampSpots(r, hall ? shape.Spacing * 1.5f : shape.Spacing).Select(s => (s, usual, r.Ceiling))];
        bool alongX = r.Bounds.Width >= r.Bounds.Length;
        if (_plan.Sea is not null) { spots = [.. ClearSpots(r, spots)]; if (Beamed(r)) alongX = !alongX; }
        for (int i = 0; i < spots.Count; i++)
        {
            string id = $"lamp_{r.Id}_{i + 1}";
            // At least one lamp in each room still works.
            bool broken = rng.Chance(_plan.Recipe.Wear * 0.65f) && i > 0;
            float drop = broken && rng.Chance(0.6f) ? rng.Between(0.3f, 0.7f) : 0;
            var (spot, y, top) = spots[i];
            Vector3 at = Geo.Flat(spot, y), way = (alongX ? Vector3.UnitX : Vector3.UnitZ) * (shape.Length / 2), low = at + way - Vector3.UnitY * drop;
            b.Beam(at - way, low, 0.24f, 0.08f, Material.Metal, _dark, Vector3.UnitY);
            if (hall) foreach (int s in new[] { -1, 1 }) b.Beam((s < 0 ? at - way * 0.8f : Vector3.Lerp(at, low, 0.8f)) + Vector3.UnitY * 0.03f, (at + way * (0.8f * s)) with { Y = top }, 0.025f, 0.025f, Material.Metal, _dark, ends: false);
            else if (drop > 0 && _level == 0) b.Beam(low, at + way * 1.05f + Vector3.UnitY * 0.1f, 0.02f, 0.02f, Material.Paint, _style["cable"], ends: false);
            Vector3 tube = Vector3.Lerp(at, low, 0) - Vector3.UnitY * 0.055f;
            if (broken)
            {
                // The tube is dark, but still there.
                b.Beam(at - way * 0.92f - Vector3.UnitY * 0.05f, low - way * 0.08f - Vector3.UnitY * 0.05f, 0.1f, 0.04f, Material.Paint, new(0.16f, 0.17f, 0.17f), Vector3.UnitY);
                if (_level == 0) Glow(id, r, tube, (_, _) => { }, new(id, r, tube, -Vector3.UnitY, "broken", "main", shape.Color, 0, 0));
                continue;
            }
            b.Beam(at - way * 0.92f - Vector3.UnitY * 0.045f, at + way * 0.92f - Vector3.UnitY * 0.045f, 0.1f, 0.03f, Material.Paint, new(0.3f, 0.31f, 0.31f), Vector3.UnitY);
            Glow(id, r, tube, (g, o) => g.Beam(-way * 0.92f, way * 0.92f, 0.11f, 0.05f, Material.Glow, Geo.Linear(shape.Color), Vector3.UnitY), new(id, r, tube, -Vector3.UnitY, MainState, "main", shape.Color, shape.Candela * (hall ? 2.2f : 1), shape.Range * (hall ? 1.5f : 1)));
        }

        // Emergency lamps beside the doors. They have a battery of their own.
        int count = 0;
        foreach (var w in _plan.WaysOf(r).Where(w => w.Kind is WayKind.Door or WayKind.Open or WayKind.Landing or WayKind.Entrance or WayKind.Bulkhead))
        {
            if (count == Math.Max(2, r.Atrium ? r.Span + 1 : 0)) break;
            if (r.Edges.Select(e => (Edge: e, Hole: HolesIn(r, e).FirstOrDefault(h => h.Way == w))).FirstOrDefault(x => x.Hole is not null) is not { Hole: not null } found) continue;
            var (e, hole) = found;
            foreach (float s in new[] { hole.To + 0.32f, hole.From - 0.32f })
            {
                var at = Geo.Flat(e.From + e.Along * s, w.Bottom + 2.42f);
                if (s < 0.2f || s > e.Length - 0.2f || HolesIn(r, e).Any(h => s > h.From - 0.2f && s < h.To + 0.2f)) continue;
                if (_names.Any(n => n.Room == r && Vector3.Distance(n.At, at) < 2 && Vector3.Dot(n.Front, Geo.Flat(e.Inward, 0)) > 0.9f && _keepWall.Any(k => Vector2.Distance(new(k.At.X, k.At.Z), new(at.X, at.Z)) < k.Half + 0.2f))) continue;
                if (Taken(r, Area.Around(new(at.X, at.Z), 0.4f, 0.4f))) continue;
                string id = $"emergency_{r.Id}_{++count}";
                Vector3 front = Geo.Flat(e.Inward, 0), t = Geo.Flat(e.Along, 0);
                Vector3 Corner(float a, float h, float d) => at + t * a + Vector3.UnitY * h + front * d;
                b.Box(Vector3.Min(Corner(-0.15f, -0.09f, 0), Corner(0.15f, 0.09f, 0.13f)), Vector3.Max(Corner(-0.15f, -0.09f, 0), Corner(0.15f, 0.09f, 0.13f)), Material.Metal, _dark);
                var glow = at + front * 0.16f;
                Glow(id, r, glow, (g, o) => { Vector3 p = Corner(-0.12f, -0.06f, 0.13f) - o, q = Corner(0.12f, 0.06f, 0.18f) - o; g.Box(Vector3.Min(p, q), Vector3.Max(p, q), Material.Glow, Geo.Linear(shape.EmergencyColor)); }, new(id, r, glow, front, _plan.Recipe.Works ? "off" : "emergency", "emergency", shape.EmergencyColor, shape.EmergencyCandela * (hall ? 2 : 1), shape.EmergencyRange * (hall ? 1.6f : 1)));
                break;
            }
        }
    }

    /// <summary>In an atrium a ring of lamps hangs under every balcony, and one under the ceiling.</summary>
    private static List<(Vector2 At, float Y, float From)> AtriumLamps(Room r)
    {
        const int many = 8;
        var spots = new List<(Vector2, float, float)>();
        for (int up = 1; up <= r.Span; up++)
            for (int i = 0; i < many; i++)
            {
                float turn = (i + 0.5f) * 2 * Geo.Pi / many, far = up == r.Span ? r.Radius * 0.62f : r.Radius - Planner.RingWidth / 2, from = up == r.Span ? r.Ceiling : r.Floor + up * Planner.Storey - 0.2f;
                spots.Add((r.Middle + new Vector2(Geo.Cos(turn), Geo.Sin(turn)) * far, from - (up == r.Span ? 0.8f : 0.45f), from));
            }
        return spots;
    }

    /// <summary>Lamps hang in rows in plain rooms, and along the middle of corridors.</summary>
    private static List<Vector2> LampSpots(Room r, float spacing)
    {
        var spots = new List<Vector2>();
        if (r.Circular)
        {
            // A ring of them between the machine and the wall.
            float far = r.Radius * 0.62f;
            int many = Math.Max(6, (int)MathF.Round(2 * Geo.Pi * far / spacing));
            for (int i = 0; i < many; i++) { float turn = (i + 0.5f) * 2 * Geo.Pi / many; spots.Add(r.Middle + new Vector2(Geo.Cos(turn), Geo.Sin(turn)) * far); }
            return spots;
        }
        if (r.Kind != RoomKind.Corridor)
        {
            var m = r.Bounds.Metres;
            int nx = Math.Max(1, (int)MathF.Round(m.Width / spacing)), nz = Math.Max(1, (int)MathF.Round(m.Length / spacing));
            for (int i = 0; i < nx; i++) for (int j = 0; j < nz; j++)
            {
                var p = new Vector2(m.X0 + (i + 0.5f) * m.Width / nx, m.Z0 + (j + 0.5f) * m.Length / nz);
                if (new[] { new Vector2(-0.8f, 0), new(0.8f, 0), new(0, -0.8f), new(0, 0.8f) }.All(d => r.Holds(p + d))) spots.Add(p);
            }
        }
        if (spots.Count > 0) return spots;
        int Free((int X, int Z) c) { int n = 0; while (n < 6 && new[] { (n + 1, 0), (-n - 1, 0), (0, n + 1), (0, -n - 1) }.All(d => r.At(c.X + d.Item1, c.Z + d.Item2) != Cell.None)) n++; return n; }
        var squares = r.Cells.Keys.OrderBy(c => c.X).ThenBy(c => c.Z).Select(c => (Square: c, Free: Free(c))).ToList();
        int most = squares.Max(s => s.Free);
        foreach (var (c, free) in squares.Where(s => s.Free >= Math.Min(most, 3)))
        {
            var p = new Vector2(c.X, c.Z) * Compass.Square;
            if (spots.All(s => Vector2.Distance(s, p) >= spacing)) spots.Add(p);
        }
        return spots;
    }

    /// <summary>Crumbs of concrete, most of them along the walls. Too small to stumble over.</summary>
    private void Rubble(Room r)
    {
        var rng = Rng.For(_seed, "rubble " + r.Id);
        var b = On(r).Mesh;
        int heaps = (int)(r.Size * _plan.Recipe.Wear * 0.07f + rng.Next());
        for (int h = 0; h < heaps; h++)
        {
            var e = rng.Pick(r.Edges);
            var middle = e.From + e.Along * rng.Between(0, e.Length) + e.Inward * rng.Between(0.15f, 1.1f);
            for (int i = rng.Whole(4, 11); i > 0; i--)
            {
                Vector2 p = middle + new Vector2(rng.Between(-0.6f, 0.6f), rng.Between(-0.6f, 0.6f));
                float size = rng.Between(0.03f, 0.13f), turn = rng.Between(0, 6.28f);
                float dark = rng.Between(0.6f, 1);
                if (!r.Holds(p) || _plan.WaysOf(r).Any(w => Vector2.Distance(w.At, p) < w.Width / 2 + 0.6f) || r.Hole is not null) continue;
                Vector3 o = Geo.Flat(p, r.Floor + size * 0.25f), d = new Vector3(Geo.Cos(turn), rng.Between(-0.25f, 0.25f), Geo.Sin(turn)) * size;
                b.Beam(o - d, o + d, size * 1.3f, size * 0.8f, Material.Concrete, _wallHigh * dark);
            }
        }
    }
}
