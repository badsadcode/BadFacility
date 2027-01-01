using System.Numerics;

namespace BadFacility.Core;

/// <summary>
/// Makes walls, floors, doors and machines from a finished plan, at one level of detail at a time. This file holds the shell of the rooms
/// and what one walks on; Builder.Things.cs the generator and moving parts, Builder.Machines.cs what stands in the big halls, Builder.Surface.cs the buildings, Builder.Dressing.cs the rest.
/// What only a station on the sea bed has is in Builder.Sunken.cs, and its outside in Builder.Hull.cs; Builder.Wiring.cs leads its cables and pipes.
/// Every drawn piece that one can bump into has its simple shape in the solid, made at level 0.
/// </summary>
public sealed partial class Builder
{
    private readonly Plan _plan;
    private readonly Style _style;
    private readonly ulong _seed;
    private readonly int _level;
    private readonly Vector3 _steel, _dark, _wallLow, _wallHigh, _warning, _rust;
    private readonly Dictionary<string, Part> _parts;
    private readonly List<string> _order;
    /// <summary>Where names and handles sit on the walls, so that no rib runs across them.</summary>
    private readonly List<(Vector3 At, float Half)> _keepWall = [];

    private Builder(Plan plan, int level, Dictionary<string, Part> parts, List<string> order)
    {
        (_plan, _level, _parts, _order) = (plan, level, parts, order);
        _style = Style.Get(plan.Recipe.Style);
        if (plan.Sea is not null) _style = Poured(_style);
        _seed = plan.Recipe.Seed;
        (_steel, _dark, _wallLow, _wallHigh, _warning, _rust) = (_style["steel"], _style["dark"], _style["wallLow"], _style["wallHigh"], _style["warning"], _style["rust"]);
    }

    /// <summary>All parts of a place, with three levels of detail and what one bumps into.</summary>
    /// <param name="hull">The concrete of a sunken station, or null for one in the ground.</param>
    public static List<Part> Build(Plan plan, Hull? hull = null)
    {
        var parts = new Dictionary<string, Part>();
        var order = new List<string>();
        for (int level = 0; level < 3; level++)
        {
            var b = new Builder(plan, level, parts, order);
            b.PlanNames();
            foreach (var r in plan.Rooms) b.Shell(r);
            foreach (var w in plan.Ways) b.Opening(w);
            if (plan.Sea is not null) b.SunkenThings(); else { b.Things(); b.Surface(); }
            b.Dress();
            if (hull is not null) { b._hull = hull; b.Outside(); }
        }
        // Small things that coarser levels leave out are simply empty there.
        foreach (var p in parts.Values) while (p.Levels.Count < 3) p.Levels.Add(new(p.Levels.Count));
        return [.. order.Select(n => parts[n])];
    }

    // ---------------------------------------------------------------- parts

    private sealed record Target(MeshBuilder Mesh, Solid Solid);

    /// <summary>The part with this name at the current level. The solid of coarser levels goes nowhere.</summary>
    private Target On(string name, Room? room, Func<Part>? make = null)
    {
        if (!_parts.TryGetValue(name, out var part)) { _parts[name] = part = make?.Invoke() ?? new Part(name, room); _order.Add(name); }
        while (part.Levels.Count <= _level) part.Levels.Add(new(part.Levels.Count) { Shade = room is null ? (_, _) => 1 : ShadeOf(room, part.At) });
        return new(part.Levels[_level], _level == 0 ? part.Solid : new());
    }
    private Target On(Room r) => On(r.Node, r);

    /// <summary>
    /// Corners are darker than the middle of a wall. The light a point loses to each floor, ceiling and wall depends only on how close it is.
    /// </summary>
    private Func<Vector3, Vector3, float> ShadeOf(Room r, Vector3 shift)
    {
        var feet = _plan.Fixtures.Where(f => f.Room == r && f.Above == 0 && f.Kind is not "stairs").Select(f => f.Foot).ToList();
        static float Lost(float distance, float reach, float most) { float t = distance / reach; return 1 - most / (1 + t * t * 3); }
        return (p, n) =>
        {
            p += shift;
            float light = 1;
            if (n.Y < 0.9f) light *= Lost(MathF.Max(p.Y - r.Floor, 0), 0.6f, 0.42f);
            if (n.Y > -0.9f) light *= Lost(MathF.Max(r.Ceiling - p.Y, 0), 0.7f, 0.34f);
            var flat = new Vector2(p.X, p.Z);
            if (r.Circular)
            {
                // Close to a circle one wall counts, not each of its many pieces.
                float off = r.Radius - Vector2.Distance(flat, r.Middle);
                bool onWall = off < 0.35f && n.X * (r.Middle.X - flat.X) + n.Z * (r.Middle.Y - flat.Y) > 0.7f * (r.Radius - off);
                if (!onWall) light *= Lost(MathF.Max(off, 0), 0.6f, 0.36f);
            }
            else foreach (var e in r.Edges)
            {
                float off = Vector2.Dot(flat - e.From, e.Inward);
                if (off < 0.02f && n.X * e.Inward.X + n.Z * e.Inward.Y > 0.7f) continue; // it lies on this wall
                if (off < 0 || off > 3) continue;
                float s = Vector2.Dot(flat - e.From, e.Along), past = MathF.Max(MathF.Max(-s, s - e.Length), 0);
                light *= Lost(MathF.Sqrt(off * off + past * past), 0.6f, 0.36f);
            }
            if (n.Y > 0.9f && p.Y < r.Floor + 0.05f) foreach (var f in feet)
            {
                float dx = MathF.Max(MathF.Max(f.X0 - p.X, p.X - f.X1), 0), dz = MathF.Max(MathF.Max(f.Z0 - p.Z, p.Z - f.Z1), 0);
                light *= Lost(MathF.Sqrt(dx * dx + dz * dz), 0.5f, 0.45f);
            }
            return MathF.Max(light, 0.2f);
        };
    }

    /// <summary>Old dirt, in large soft patches.</summary>
    private Vector3 Dirty(Vector3 color, Vector3 p, float much = 1)
    {
        float n = Noise.At(p * 0.45f, (int)(_seed & 0xFFFF)) * 0.65f + Noise.At(p * 1.7f, (int)(_seed & 0xFFFF) + 7) * 0.35f;
        float t = Geo.Smooth(0.45f, 0.8f, n) * _plan.Recipe.Wear * much;
        return Vector3.Lerp(color, new Vector3(0.10f, 0.075f, 0.05f), t * 0.75f) * (0.92f + 0.16f * n);
    }

    private Vector3 ColorOf(Room r) => Geo.Linear(_style.ColorOf(r.Department, _plan.Recipe));

    // ---------------------------------------------------------------- the shell of a room

    private sealed record Hole(float From, float To, float Bottom, float Top, Way Way);

    private List<Hole> HolesIn(Room r, Edge e)
    {
        var holes = new List<Hole>();
        foreach (var w in _plan.WaysOf(r))
        {
            var face = w.Face(r);
            if (Vector2.Distance(Compass.Flat(w.Into(r)), e.Inward) > 0.01f || MathF.Abs(Vector2.Dot(face - e.From, e.Inward)) > 0.02f) continue;
            float s = Vector2.Dot(face - e.From, e.Along), half = w.Width / 2 + w.Frame;
            if (s < half - 0.05f || s > e.Length - half + 0.05f) continue;
            holes.Add(new(s - half, s + half, w.Kind == WayKind.Window ? w.Bottom - w.Frame : w.Bottom, w.Top + w.Frame, w));
        }
        return holes;
    }

    /// <summary>Lines at the given places, and more in between where the gap is wider than <paramref name="step"/>.</summary>
    private static List<float> Lines(float from, float to, float step, IEnumerable<float> at)
    {
        var fixedLines = at.Append(from).Append(to).Where(v => v >= from - 1e-4f && v <= to + 1e-4f).Order().ToList();
        var lines = new List<float> { fixedLines[0] };
        foreach (float v in fixedLines.Skip(1))
        {
            float last = lines[^1];
            if (v - last < 0.004f) continue;
            int parts = Math.Max(1, (int)MathF.Ceiling((v - last) / step - 0.01f));
            for (int i = 1; i <= parts; i++) lines.Add(last + (v - last) * i / parts);
        }
        return lines;
    }

    private void Shell(Room r)
    {
        var (b, solid) = On(r);
        bool lift = r.Id == "lift_shaft", ladder = r.Job == "ladder_shaft", bare = r.Kind is RoomKind.Shaft, vent = r.Kind == RoomKind.Vent;
        // The lift stands in a pit, so that its floor ends level with that of the lobby.
        float bottom = lift ? r.Floor - 0.7f : r.Floor;
        var stripe = ColorOf(r);
        var wall = _style.Wall;
        bool sea = _plan.Sea is not null;
        float? water = _plan.Sea?.Of(r).Water;
        var trim = sea ? (Material.Boards, _wallHigh * 0.7f) : (Material.Metal, _dark);
        var rib = sea ? (Material.Boards, _wallHigh * 0.9f) : (Material.Metal, _steel);

        // How far along the wall each piece begins, so that the panels of a round hall go on from one piece to the next.
        float round = 0;
        foreach (var (e, piece) in r.Edges.Select((e, i) => (e, i)))
        {
            // Every piece of a circle but the flat ones at the doors.
            bool arc = r.Circular && piece % (Room.Arcs + 1) != 0;
            float begins = round;
            round += e.Length;
            var holes = HolesIn(r, e);
            Vector3 Point(float s, float y, float off = 0) => Geo.Flat(e.From + e.Along * s + e.Inward * off, y);
            var front = Geo.Flat(e.Inward, 0);
            bool Open(float s, float y) => holes.Any(h => s > h.From && s < h.To && y > h.Bottom && y < h.Top);

            // What one bumps into: as few pieces as the openings allow.
            var ss = Lines(0, e.Length, 1000, holes.SelectMany(h => new[] { h.From, h.To }));
            var ys = Lines(bottom, r.Ceiling, 1000, holes.SelectMany(h => new[] { h.Bottom, h.Top }));
            for (int i = 1; i < ss.Count; i++) for (int j = 1; j < ys.Count; j++)
                if (!Open((ss[i - 1] + ss[i]) / 2, (ys[j - 1] + ys[j]) / 2)) solid.Quad(Point(ss[i - 1], ys[j - 1]), Point(ss[i], ys[j - 1]), Point(ss[i], ys[j]), Point(ss[i - 1], ys[j]), front);

            // What one sees: lines near the corners for the shade, and at each change of paint.
            float fine = _level switch { 0 => 1, 1 => 2.5f, _ => 1000 };
            var corners = _level == 0 && !arc ? new[] { 0.35f, e.Length - 0.35f } : [];
            ss = Lines(0, e.Length, fine, holes.SelectMany(h => new[] { h.From, h.To }).Concat(corners));
            float dado = r.Floor + wall.Dado, line = dado + wall.Stripe;
            var bands = bare || vent ? new List<float>() : [dado, line];
            // Along each balcony of an atrium the wall looks as it does along a floor.
            if (r.Atrium) for (int i = 1; i < r.Span; i++) bands.AddRange([r.Floor + i * Planner.Storey - 0.2f, dado + i * Planner.Storey, line + i * Planner.Storey]);
            if (_level == 0) bands.AddRange([bottom + 0.4f, r.Ceiling - 0.45f]);
            if (water is { } edge) bands.Add(edge);
            ys = Lines(bottom, r.Ceiling, _level == 0 ? 1.5f : 1000, holes.SelectMany(h => new[] { h.Bottom, h.Top }).Concat(bands));
            for (int i = 1; i < ss.Count; i++) for (int j = 1; j < ys.Count; j++)
            {
                float s = (ss[i - 1] + ss[i]) / 2, y = (ys[j - 1] + ys[j]) / 2;
                if (Open(s, y)) continue;
                if (r.Atrium && y > r.Floor + Planner.Storey - 0.2f) y -= (int)((y + 0.2f - r.Floor) / Planner.Storey) * Planner.Storey;
                var (material, color) = sea ? Soaked(Concrete(r, y, dado, line, stripe), water, y) : vent ? (Material.Metal, _steel) : bare ? (Material.Concrete, _wallHigh * 0.8f)
                    : r.Kind == RoomKind.Building && y > line ? (Material.Shell, _style["shell"]) : y < dado ? (Material.Panel, _wallLow) : y < line ? (Material.Paint, stripe) : (Material.Concrete, _wallHigh);
                Vector3 p0 = Point(ss[i - 1], ys[j - 1]), p1 = Point(ss[i], ys[j - 1]), p2 = Point(ss[i], ys[j]), p3 = Point(ss[i - 1], ys[j]);
                b.Quad(p0, p1, p2, p3, front, material, Dirty(color, p0), Dirty(color, p1), Dirty(color, p2), Dirty(color, p3));
                if (r.Circular) b.Bend(material, 4, v => v with
                {
                    Uv = new((begins + Vector2.Dot(new Vector2(v.Position.X, v.Position.Z) - e.From, e.Along)) / MeshBuilder.Tile(material), v.Uv.Y),
                    Normal = arc ? Geo.Normal(Geo.Flat(r.Middle - new Vector2(v.Position.X, v.Position.Z), 0)) : v.Normal,
                });
            }
            if (bare || vent) continue;

            // Skirting and the rail under the ceiling, interrupted by openings.
            if (_level < 2) foreach (var (low, high, deep) in new[] { (r.Floor, r.Floor + wall.SkirtingHeight, wall.SkirtingDepth), (r.Ceiling - wall.TopRail, r.Ceiling, 0.08f) })
            {
                var gaps = holes.Where(h => h.Bottom < high && h.Top > low).OrderBy(h => h.From).ToList();
                float s = 0;
                foreach (var g in gaps.Select(g => (g.From, g.To)).Append((e.Length, 0f)))
                {
                    if (g.Item1 - s > 0.05f) Strip(b, Point(s, low), Point(g.Item1, low), front, deep, high - low, trim.Item1, trim.Item2);
                    s = g.Item2;
                }
            }
            // Ribs of steel carry the ceiling.
            float gap = e.Length / MathF.Max(1, MathF.Round(e.Length / wall.RibSpacing));
            for (float s = arc ? e.Length / 2 : 0; s <= e.Length + 0.01f; s += gap)
            {
                if (arc && piece % (Room.Arcs + 1) is not (3 or 6)) break;
                if (e.Length < wall.RibWidth) break; // short pieces have no space for a wide rib
                float at = Math.Clamp(s, wall.RibWidth / 2, e.Length - wall.RibWidth / 2);
                if (e.Length < 1.5f && !arc || !RibFits(r, e, at, holes)) continue;
                Vector3 side = Geo.Flat(e.Along * (wall.RibWidth / 2), 0), foot = Point(at, r.Floor);
                Strip(b, foot - side, foot + side, front, wall.RibDepth, r.Height, rib.Item1, rib.Item2);
                Vector3 up = Vector3.UnitY * r.Height, deep = front * wall.RibDepth, a = foot - side + deep, c = foot + side + deep;
                solid.Quad(a, c, c + up, a + up, front);
                solid.Quad(a - deep, a, a + up, a - deep + up, -side);
                solid.Quad(c - deep, c, c + up, c - deep + up, side);
            }
        }

        // Where a ladder comes up, there is a hole in the floor. The ladder shaft has no ceiling.
        var hole = r.Hole;
        var (floorHoles, ceilingHoles) = HolesOf(r);
        Cover(r, b, solid, bottom, true, vent ? Material.Metal : lift || ladder ? Material.Concrete : Material.Floor, vent ? _steel : _style["floor"] * (water > bottom ? 0.6f : 1), hole, floorHoles);
        if (!ladder) Cover(r, b, solid, r.Ceiling, false, sea ? Material.Boards : vent ? Material.Metal : r.Kind == RoomKind.Building ? Material.Shell : Material.Concrete, vent ? _steel : _style["ceiling"], null, ceilingHoles);
        if (sea) CeilingBeams(r, b, ceilingHoles);
        if (hole is not null)
        {
            // The thickness of the hut's floor, which the wall of the shaft already covers, gets a yellow edge.
            var h = hole.Bounds.Metres;
            foreach (var (from, to, way) in new[] { (new Vector2(h.X0, h.Z0), new Vector2(h.X1, h.Z0), 3), (new(h.X1, h.Z0), new(h.X1, h.Z1), 0), (new(h.X1, h.Z1), new(h.X0, h.Z1), 1), (new(h.X0, h.Z1), new(h.X0, h.Z0), 2) })
            {
                Vector3 n = Compass.Vector(way) * 0.12f, y = Vector3.UnitY * (r.Floor + 0.012f);
                b.Quad(Geo.Flat(from, 0) + y, Geo.Flat(to, 0) + y, Geo.Flat(to, 0) + y + n, Geo.Flat(from, 0) + y + n, Vector3.UnitY, Material.Paint, _warning);
            }
        }
    }

    /// <summary>A bar that lies on a wall: seen from the front, from above, from below and from its ends.</summary>
    private static void Strip(MeshBuilder b, Vector3 from, Vector3 to, Vector3 front, float deep, float high, Material m, Vector3 color)
    {
        Vector3 d = front * deep, u = Vector3.UnitY * high, way = to - from;
        // Tall ones get a few steps, so that the shade reaches their feet.
        int steps = high > 2 && b.Level == 0 ? 3 : 1;
        for (int i = 0; i < steps; i++) { Vector3 l = u * i / steps, h = u * (i + 1) / steps; b.Quad(from + d + l, to + d + l, to + d + h, from + d + h, front, m, color); }
        b.Quad(from + u, to + u, to + u + d, from + u + d, Vector3.UnitY, m, color);
        b.Quad(from, to, to + d, from + d, -Vector3.UnitY, m, color);
        b.Quad(from, from + d, from + d + u, from + u, -way, m, color);
        b.Quad(to, to + d, to + d + u, to + u, way, m, color);
    }

    private bool RibFits(Room r, Edge e, float at, List<Hole> holes)
    {
        float half = _style.Wall.RibWidth / 2;
        if (holes.Any(h => at + half > h.From - 0.12f && at - half < h.To + 0.12f)) return false;
        Vector2 p = e.From + e.Along * at;
        var box = new Area(MathF.Min(p.X, p.X + e.Inward.X * 0.2f) - half, MathF.Min(p.Y, p.Y + e.Inward.Y * 0.2f) - half, MathF.Max(p.X, p.X + e.Inward.X * 0.2f) + half, MathF.Max(p.Y, p.Y + e.Inward.Y * 0.2f) + half);
        if (_plan.Places.Any(q => q.Room == r && q.Foot.Touches(box)) || _plan.Fixtures.Any(f => f.Room == r && f.Kind is not ("deck" or "slab" or "ring" or "bridge" or "perch") && f.Foot.Touches(box))) return false;
        if (Taken(r, box)) return false;
        return !_keepWall.Any(k => Vector2.Distance(new(k.At.X, k.At.Z), p) < k.Half + half + 0.08f && k.At.Y > r.Floor && k.At.Y < r.Ceiling);
    }

    /// <summary>A floor or a ceiling. Up close it has a corner on every square, for shade and dirt; from afar, long strips.</summary>
    /// <param name="cuts">Holes that do not keep to the squares: hatches and the pool.</param>
    private void Cover(Room r, MeshBuilder b, Solid solid, float y, bool floor, Material m, Vector3 color, Room? hole, List<Area>? cuts = null)
    {
        var front = floor ? Vector3.UnitY : -Vector3.UnitY;
        int most = _level switch { 0 => floor ? 1 : 2, 1 => 4, _ => 1000 };
        foreach (var (a, solidToo) in Around(most).Select(p => (p, false)).Concat(_level == 0 ? Around(1000).Select(p => (p, true)) : []))
        {
            Vector3 p0 = new(a.X0, y, a.Z0), p1 = new(a.X1, y, a.Z0), p2 = new(a.X1, y, a.Z1), p3 = new(a.X0, y, a.Z1);
            if (solidToo) solid.Quad(p0, p1, p2, p3, front);
            else b.Quad(p0, p1, p2, p3, front, m, Dirty(color, p0, 1.3f), Dirty(color, p1, 1.3f), Dirty(color, p2, 1.3f), Dirty(color, p3, 1.3f));
        }
        IEnumerable<Area> Around(int size)
        {
            if (cuts is null or { Count: 0 }) return Pieces(r, size, hole).Select(p => p.Metres);
            var cut = r.Cells.Keys.Where(c => cuts.Any(a => a.Touches(new Rect(c.X, c.Z, c.X + 1, c.Z + 1).Metres))).ToHashSet();
            return Pieces(r, size, hole, cut).Select(p => p.Metres).Concat(cut.OrderBy(c => c).SelectMany(c => Without(new Rect(c.X, c.Z, c.X + 1, c.Z + 1).Metres, cuts)));
        }
        foreach (var ((x, z), cell) in r.Cells.OrderBy(c => c.Key.X).ThenBy(c => c.Key.Z))
        {
            if (cell == Cell.Full) continue;
            if (cell == Cell.Part)
            {
                var at = r.Piece(x, z).Select(v => Geo.Flat(v, y)).ToList();
                for (int i = 2; i < at.Count; i++)
                {
                    if (Vector3.Cross(at[i - 1] - at[0], at[i] - at[0]).LengthSquared() < 1e-9f) continue;
                    b.Triangle(at[0], at[i - 1], at[i], front, m, Dirty(color, at[0], 1.3f));
                    solid.Triangle(at[0], at[i - 1], at[i], front);
                }
                continue;
            }
            var a = new Rect(x, z, x + 1, z + 1).Metres;
            Vector3 wn = new(a.X0, y, a.Z0), en = new(a.X1, y, a.Z0), es = new(a.X1, y, a.Z1), ws = new(a.X0, y, a.Z1);
            var (p, q, s) = cell switch { Cell.NoWestNorth => (en, es, ws), Cell.NoEastNorth => (wn, es, ws), Cell.NoEastSouth => (wn, en, ws), _ => (wn, en, es) };
            b.Triangle(p, q, s, front, m, Dirty(color, p, 1.3f));
            solid.Triangle(p, q, s, front);
        }
    }

    /// <summary>Full squares of a room joined into rectangles of at most <paramref name="most"/> squares each way.</summary>
    private static IEnumerable<Rect> Pieces(Room r, int most, Room? hole, HashSet<(int X, int Z)>? cut = null)
    {
        var b = r.Bounds;
        var done = new HashSet<(int, int)>();
        bool Free(int x, int z) => r.At(x, z) == Cell.Full && !done.Contains((x, z)) && (hole is null || hole.At(x, z) == Cell.None) && cut?.Contains((x, z)) != true;
        for (int z = b.Z0; z < b.Z1; z++) for (int x = b.X0; x < b.X1; x++)
        {
            if (!Free(x, z)) continue;
            int x1 = x + 1, z1 = z + 1;
            // Pieces end on common lines, so that neighbours share their corners.
            bool Line(int v) => most < 1000 && ((v % most) + most) % most == 0;
            while (Free(x1, z) && !Line(x1)) x1++;
            while (!Line(z1) && Enumerable.Range(x, x1 - x).All(i => Free(i, z1))) z1++;
            for (int i = x; i < x1; i++) for (int j = z; j < z1; j++) done.Add((i, j));
            yield return new(x, z, x1, z1);
        }
    }

    // ---------------------------------------------------------------- openings

    /// <summary>The steel frame through the wall, the threshold, and the leaves or the glass.</summary>
    private void Opening(Way w)
    {
        var (b, solid) = On(w.A);
        Vector3 through = Compass.Vector(w.Facing), along = Compass.Vector(w.Facing + 1), at = Geo.Flat(w.At, 0);
        float half = w.Width / 2, lip = 0.05f, deep = w.Thick / 2 + lip, wide = w.Frame + lip;
        var color = w.Circuit is not null && w.Kind == WayKind.Door ? _warning : w.Kind is WayKind.Vent or WayKind.Window ? _steel : w.Heavy ? _steel * 0.7f : _dark;
        void Bar(float s0, float s1, float y0, float y1)
        {
            Vector3 p = at + along * s0 - through * deep, q = at + along * s1 + through * deep;
            Vector3 min = Vector3.Min(p, q) with { Y = y0 }, max = Vector3.Max(p, q) with { Y = y1 };
            b.Box(min, max, Material.Metal, color);
            solid.Box(min, max);
        }
        float low = w.Kind == WayKind.Window ? w.Bottom - wide : w.Bottom;
        Bar(-half - wide, -half, low, w.Top + wide);
        Bar(half, half + wide, low, w.Top + wide);
        Bar(-half, half, w.Top, w.Top + wide);
        if (w.Kind == WayKind.Window) Bar(-half, half, low, w.Bottom);
        else
        {
            // The threshold reaches from floor to floor.
            Vector3 s = along * (half + w.Frame), d = through * (w.Thick / 2), y = Vector3.UnitY * w.Bottom, o = at + y;
            b.Quad(o - s - d, o + s - d, o + s + d, o - s + d, Vector3.UnitY, Material.Metal, _dark);
            solid.Quad(o - s - d, o + s - d, o + s + d, o - s + d, Vector3.UnitY);
        }
        if (w.Kind == WayKind.Window)
        {
            // Two bars and a thin pane that is a part of its own, because glass can break.
            foreach (float s in new[] { -half / 3, half / 3 }) b.Beam(at + along * s + Vector3.UnitY * w.Bottom, at + along * s + Vector3.UnitY * w.Top, 0.06f, 0.06f, Material.Metal, color, ends: false);
            var pane = On(w.Id + "_glass", w.A, () => new Part(w.Id + "_glass", w.A) { Other = w.B });
            Vector3 p = at + along * half + through * 0.01f, q = at - along * half - through * 0.01f;
            foreach (int side in new[] { -1, 1 }) pane.Mesh.Quad((p with { Y = w.Bottom }) - through * 0.01f + through * 0.01f * side, (q with { Y = w.Bottom }) + through * 0.01f + through * 0.01f * side, (q with { Y = w.Top }) + through * 0.01f + through * 0.01f * side, (p with { Y = w.Top }) - through * 0.01f + through * 0.01f * side, through * side, Material.Glass, new(0.55f, 0.75f, 0.8f));
            pane.Solid.Box(Vector3.Min(p, q) with { Y = w.Bottom }, Vector3.Max(p, q) with { Y = w.Top });
        }
        if (w.Kind == WayKind.Vent && _level == 0)
        {
            // The grille has been kicked out and leans beside the opening of the hall.
            Vector3 foot = Geo.Flat(w.Face(w.A) + Compass.Flat(w.Into(w.A)) * 0.28f, w.Bottom) + along * (half + 0.95f), top = foot + Vector3.UnitY * 1.35f - Compass.Vector(w.Into(w.A)) * 0.2f;
            if (w.A.Holds(new Vector2(foot.X, foot.Z) + Compass.Flat(w.Facing + 1) * 0.6f) && !_plan.Places.Any(p => p.Foot.Grow(0.7f).Holds(new Vector2(foot.X, foot.Z))) && !Taken(w.A, Area.Around(new(foot.X, foot.Z), 1.3f, 1.3f))) b.Beam(foot, top, 1.3f, 0.03f, Material.Grate, _steel, Compass.Vector(w.Into(w.A)));
        }
        if (w.Heavy) HeavyLeaf(w); else if (w.HasLeaves) Leaves(w);
    }

    /// <summary>How far each leaf of a door has slid open, as somebody finds it.</summary>
    public static float RestOf(Way w, int leaf) => w.State switch { "open" => MaxOf(w), "broken" => leaf == 0 ? MaxOf(w) : w.Width / 2 - 0.2f, _ => 0 };
    public static float MaxOf(Way w) => w.Width / 2 - 0.05f;

    private void Leaves(Way w)
    {
        for (int leaf = 0; leaf < 2; leaf++)
        {
            int side = leaf == 0 ? -1 : 1;
            Vector3 way = Compass.Vector(w.Facing + 1) * side, through = Compass.Vector(w.Facing);
            float rest = RestOf(w, leaf), wide = w.Width / 2 + 0.03f, high = w.Height + 0.02f;
            string name = $"{w.Id}_leaf_{(char)('a' + leaf)}";
            var (b, solid) = On(name, w.B ?? w.A, () => new Part(name, w.A) { Other = w.B, At = Geo.Flat(w.At, w.Bottom) + way * rest, Move = new(way, MaxOf(w), rest, w.Id) });
            b.Shade = (p, _) => 1 - 0.35f / (1 + p.Y * p.Y * 6);
            var paint = w.Circuit is not null ? _warning * 0.8f : w.Kind == WayKind.Entrance ? _style["shell"] : ColorOf(w.B ?? w.A) * 0.75f;
            Vector3 Corner(float s, float y, float d) => way * s + Vector3.UnitY * y + through * d;
            void Slab(float s0, float s1, float y0, float y1, float d, Material m, Vector3 c) => b.Box(Vector3.Min(Corner(s0, y0, -d), Corner(s1, y1, d)), Vector3.Max(Corner(s0, y0, -d), Corner(s1, y1, d)), m, c);
            Slab(0, wide, 0.01f, high, 0.05f, Material.Paint, paint);
            if (_level < 2)
            {
                // Two frames of steel and a thick lower half make it look heavy.
                Slab(0.02f, wide, 0.02f, 0.3f, 0.07f, Material.Metal, _dark);
                Slab(0, 0.09f, 0.02f, high, 0.07f, Material.Metal, _dark);
                Slab(0.09f, wide, high * 0.5f, high * 0.5f + 0.1f, 0.065f, Material.Metal, _steel);
                Slab(0.09f, wide, high - 0.14f, high, 0.065f, Material.Metal, _steel);
            }
            if (_level == 0)
            {
                Slab(0.3f, wide - 0.35f, high * 0.62f, high * 0.62f + 0.32f, 0.056f, Material.Metal, _dark * 0.4f); // a blind window
                for (int i = 0; i < 3; i++) Slab(0.12f + i * 0.28f, 0.26f + i * 0.28f, 0.42f, 0.52f, 0.053f, Material.Paint, i % 2 == 0 ? _warning : _dark);
            }
            solid.Box(Vector3.Min(Corner(0, 0.01f, -0.07f), Corner(wide, high, 0.07f)), Vector3.Max(Corner(0, 0.01f, -0.07f), Corner(wide, high, 0.07f)));
        }
    }
}
