using System.Numerics;

namespace BadFacility.Core;

/// <summary>
/// A sunken station from outside. Hull.cs knows where the concrete is; here it gets its surface and everything that is fixed to it: fins,
/// frames around the windows, the stair of the divers, pipes, grilles, rungs, numbers and lamps. All of it stands in the open, so no part has a room.
/// </summary>
public sealed partial class Builder
{
    private Hull _hull = null!;
    /// <summary>What already hangs on the outer walls: the way the wall looks, and a box around the thing.</summary>
    private readonly List<(int Way, Area Foot, float Low, float High)> _hung = [];
    private int _lampsOutside;

    private Target OnHull(Hull.Mass m) { var t = On("hull_" + m.Id, null); t.Mesh.Shade = Gloom; return t; }
    private Hull.Mass MassOf(Room r) => _hull.Masses.First(m => m.Passage == r || m.Block?.Rooms.Contains(r) == true);

    private void Outside()
    {
        foreach (var w in _plan.Ways.Where(w => w.B is null)) _hung.Add((w.Facing, Area.Before(w.At, w.Facing, w.Width + 1.2f, 3), w.Bottom - 0.5f, w.Top + 0.7f));
        foreach (var (_, foot, _) in _plan.Sea!.Buttresses) for (int way = 0; way < 4; way++) _hung.Add((way, foot.Grow(0.3f), Hull.Foundation, 1e3f));
        Surfaces();
        foreach (var w in _plan.Ways.Where(w => w.Kind == WayKind.Window)) Hood(w);
        foreach (var f in _plan.Sea.Buttresses) Fin(f.Block, f.Foot, f.Level);
        foreach (var m in _hull.Masses.Where(m => m.Passage is not null)) Tunnel(m);
        DiversStair();
        DockOutside();
        foreach (var m in _hull.Masses.Where(m => m.Block is not null)) Fittings(m);
        if (_hull.Tower is { } top) Beacon(top);
    }

    // ---------------------------------------------------------------- concrete in the sea

    /// <summary>How much light from above reaches a point: less under ledges and floors that reach out, and in corners.</summary>
    private float Gloom(Vector3 p, Vector3 n)
    {
        if (_level == 2) return n.Y < -0.5f ? 0.5f : 1;
        int full = 0, all = 0;
        var from = p + n * 0.35f;
        foreach (float y in new[] { 0.3f, 0.9f, 2.2f }) for (int i = 0; i < 4; i++)
        {
            var side = Compass.Vector(i) * (0.25f + y * 0.5f);
            all++;
            if (_hull.At(from + side + Vector3.UnitY * y) >= 0) full++;
        }
        return (1 - 0.6f * full / all) * (n.Y < -0.5f ? 0.6f : 1);
    }

    /// <summary>Concrete that has stood in the sea for decades: dark streaks down the walls, growth near the sea bed, silt on everything flat.</summary>
    private Vector3 Drowned(Vector3 color, Vector3 p, Vector3 n)
    {
        int seed = (int)(_seed & 0xFFFF);
        float cloud = Noise.At(p * 0.22f, seed + 21), streak = Noise.At(new(p.X * 1.1f, p.Y * 0.07f, p.Z * 1.1f), seed + 22), patch = Noise.At(p * 0.8f, seed + 23);
        color *= 0.78f + 0.34f * streak;
        float grown = Geo.Smooth(0.42f, 0.85f, cloud * 0.55f + patch * 0.25f + Math.Clamp(1 - p.Y / 9, 0, 1) * 0.34f);
        color = Vector3.Lerp(color, new(0.085f, 0.105f, 0.050f), grown * 0.7f);
        if (n.Y > 0.5f) color = Vector3.Lerp(color, new(0.21f, 0.195f, 0.145f), 0.35f + 0.4f * patch);
        return color;
    }

    /// <summary>A four-sided piece of concrete in the sea, which one also bumps into.</summary>
    private void Poured(MeshBuilder b, Solid solid, Vector3[] low, Vector3[] high, Material m, Vector3 color, bool hard = true)
    {
        var middle = (low.Aggregate((a, c) => a + c) + high.Aggregate((a, c) => a + c)) / 8;
        void Side(Vector3 p, Vector3 q, Vector3 r, Vector3 s)
        {
            var n = Geo.Normal(Vector3.Cross(q - p, r - p));
            if (Vector3.Dot(n, (p + q + r + s) / 4 - middle) < 0) n = -n;
            b.Quad(p, q, r, s, n, m, Drowned(color, p, n), Drowned(color, q, n), Drowned(color, r, n), Drowned(color, s, n));
        }
        int steps = _level == 0 ? Math.Max(1, (int)MathF.Round((high[0].Y - low[0].Y) / 2)) : 1;
        for (int i = 0; i < 4; i++) for (int k = 0; k < steps; k++)
        {
            float t0 = k / (float)steps, t1 = (k + 1) / (float)steps;
            int j = (i + 1) % 4;
            Side(Vector3.Lerp(low[i], high[i], t0), Vector3.Lerp(low[j], high[j], t0), Vector3.Lerp(low[j], high[j], t1), Vector3.Lerp(low[i], high[i], t1));
        }
        Side(high[0], high[1], high[2], high[3]);
        Side(low[0], low[1], low[2], low[3]);
        if (hard) solid.Block(low, high);
    }
    private static Vector3[] Corners(Area a, float y) => [new(a.X0, y, a.Z0), new(a.X1, y, a.Z0), new(a.X1, y, a.Z1), new(a.X0, y, a.Z1)];
    private void Poured(MeshBuilder b, Solid solid, Area a, float low, float high, Material m, Vector3 color, bool hard = true) => Poured(b, solid, Corners(a, low), Corners(a, high), m, color, hard);

    private void Surfaces()
    {
        var raw = _wallHigh * 0.78f;
        var pool = _plan.Sea!.Dock.Kind == "pool" ? _plan.Sea.Dock.Opening : (Area?)null;
        foreach (var f in _hull.Faces())
        {
            var m = _hull.Masses[f.Mass];
            var (b, solid) = OnHull(m);
            bool flat = f.Way >= 4, x = f.Way % 2 == 0;
            Vector3 n = f.Way switch { 4 => Vector3.UnitY, 5 => -Vector3.UnitY, var w => Compass.Vector(w) };
            Vector3 P(float s, float t) => flat ? new(s, f.At, t) : x ? new(f.At, t, s) : new(s, t, f.At);
            // Windows and hatches go through the walls, the pool through the floor of the dock.
            var holes = new List<Area>();
            if (f.Way == 5 && pool is { } hole) holes.Add(hole);
            if (!flat) foreach (var w in _plan.Ways.Where(w => w.B is null && w.Facing == f.Way && MathF.Abs((x ? w.At.X : w.At.Y) + Compass.Ways[w.Facing].X * 0.25f + Compass.Ways[w.Facing].Z * 0.25f - f.At) < 0.01f))
            {
                float s = x ? w.At.Y : w.At.X, half = w.Width / 2 + w.Frame;
                holes.Add(new(s - half, w.Kind == WayKind.Window ? w.Bottom - w.Frame : w.Bottom, s + half, w.Top + w.Frame));
            }
            holes = [.. holes.Where(h => h.Touches(f.Span))];
            foreach (var a in Without(f.Span, holes)) solid.Quad(P(a.X0, a.Z0), P(a.X1, a.Z0), P(a.X1, a.Z1), P(a.X0, a.Z1), n);
            // From afar nobody looks in: there the windows are dark panes on a closed wall.
            if (_level == 2)
            {
                foreach (var h in holes.Where(_ => !flat)) { var o = n * 0.06f; b.Quad(P(h.X0, h.Z0) + o, P(h.X1, h.Z0) + o, P(h.X1, h.Z1) + o, P(h.X0, h.Z1) + o, n, Material.Paint, new(0.012f, 0.02f, 0.024f)); }
                if (!flat) holes = [];
            }
            var (material, color) = flat ? (Material.Concrete, raw * 0.85f) : f.Span.Length < 1.3f ? (Material.Concrete, raw * 1.04f) : (Material.Boards, raw);
            float step = _level switch { 0 => 1, 1 => 4, _ => 1000 };
            foreach (var a in Without(f.Span, holes))
            {
                // All pieces are cut on the same lines, so that neighbours share their corners.
                var ss = Lines(a.X0, a.X1, 1000, Every(a.X0, a.X1, step));
                var ts = Lines(a.Z0, a.Z1, 1000, Every(a.Z0, a.Z1, step));
                for (int i = 1; i < ss.Count; i++) for (int j = 1; j < ts.Count; j++)
                {
                    Vector3 p = P(ss[i - 1], ts[j - 1]), q = P(ss[i], ts[j - 1]), r = P(ss[i], ts[j]), s = P(ss[i - 1], ts[j]);
                    b.Quad(p, q, r, s, n, material, Drowned(color, p, n), Drowned(color, q, n), Drowned(color, r, n), Drowned(color, s, n));
                }
            }
            if (!flat && _level < 2) Flutes(f, m, b, P, n, holes, raw);
        }
        static IEnumerable<float> Every(float from, float to, float step) { for (float v = (MathF.Floor(from / step) + 1) * step; v < to; v += step) yield return v; }
    }

    /// <summary>Upright ribs on the high walls of some buildings, and always on the tower. They leave out windows and whatever else needs the wall.</summary>
    private void Flutes(Hull.Face f, Hull.Mass m, MeshBuilder b, Func<float, float, Vector3> at, Vector3 n, List<Area> holes, Vector3 raw)
    {
        if (m.Block is not { } block || f.Span.Length < 2.4f || f.Span.Width < 2) return;
        bool tower = f.Span.Z0 >= _hull.Roofs[block] - 0.01f;
        if (!tower && (!Rng.For(_seed, "flutes " + block.Id).Chance(0.45f) || f.Span.Z0 < block.Rooms.Min(r => r.Floor) - 1)) return;
        float low = f.Span.Z0 + 0.3f, high = f.Span.Z1 - 0.3f;
        for (float s = MathF.Ceiling((f.Span.X0 + 0.3f) / 0.75f) * 0.75f; s < f.Span.X1 - 0.3f; s += 0.75f)
        {
            if (holes.Any(h => s > h.X0 - 0.7f && s < h.X1 + 0.7f)) continue;
            var side = at(1, 0) - at(0, 0);
            Vector3 p = at(s, low) - side * 0.14f, q = at(s, low) + side * 0.14f, up = Vector3.UnitY * (high - low), o = n * 0.14f;
            if (_plan.Sea!.Buttresses.Any(x => x.Foot.Grow(0.15f).Holds(new Vector2(p.X + n.X * 0.2f, p.Z + n.Z * 0.2f)) || x.Foot.Grow(0.15f).Holds(new Vector2(q.X + n.X * 0.2f, q.Z + n.Z * 0.2f)))) continue;
            void Piece(Vector3 a, Vector3 c, Vector3 d, Vector3 e, Vector3 front) => b.Quad(a, c, d, e, front, Material.Concrete, Drowned(raw, a, n), Drowned(raw, c, n), Drowned(raw, d, n), Drowned(raw, e, n));
            Piece(p + o, q + o, q + o + up, p + o + up, n);
            Piece(p, p + o, p + o + up, p + up, -side);
            Piece(q, q + o, q + o + up, q + up, side);
            Piece(p + up, q + up, q + o + up, p + o + up, Vector3.UnitY);
            Piece(p, q, q + o, p + o, -Vector3.UnitY);
        }
    }

    /// <summary>A deep frame of concrete around a window. The high windows of the great hall get slabs across as well.</summary>
    private void Hood(Way w)
    {
        var (b, solid) = OnHull(MassOf(w.A));
        if (_level == 2) return;
        // Beside the boat the wall stays flat.
        if (_plan.Sea!.Dock.Kind == "collar" && Area.Before(w.At, w.Facing, w.Width + 1, 1).Touches(_plan.Sea.Lane()) && w.Bottom < _plan.Sea.Dock.At.Y + _plan.Recipe.Boat.Height / 2 + 1) return;
        Vector3 n = Compass.Vector(w.Facing), t = Compass.Vector(w.Facing + 1), o = Geo.Flat(w.At, 0) + n * 0.25f;
        float half = w.Width / 2 + 0.16f, low = w.Bottom - 0.16f, high = w.Top + 0.16f, thick = 0.24f, deep = w.Height > 3 ? 0.9f : 0.55f;
        var stone = _wallHigh * 0.86f;
        void Box(float s0, float s1, float y0, float y1, float d)
        {
            Vector3 p = o + t * s0, q = o + t * s1 + n * d;
            Poured(b, solid, new Area(MathF.Min(p.X, q.X), MathF.Min(p.Z, q.Z), MathF.Max(p.X, q.X), MathF.Max(p.Z, q.Z)), y0, y1, Material.Concrete, stone);
        }
        foreach (int s in new[] { -1, 1 }) Box(s < 0 ? -half - thick : half, s < 0 ? -half : half + thick, low - thick, high + thick, deep);
        Box(-half, half, high, high + thick, deep);
        Box(-half, half, low - thick, low, deep * 0.6f);
        if (w.Height > 3) for (int i = 1; i < 3; i++) { float y = Geo.Lerp(low, high, i / 3f); Box(-half, half, y - 0.1f, y + 0.1f, deep * 0.75f); }
    }

    /// <summary>A fin from the sea bed to the roof, which slants back at its top. Where a floor above reaches out, the fin carries it instead.</summary>
    private void Fin(Block block, Area foot, int level)
    {
        var (b, solid) = OnHull(_hull.Masses.First(m => m.Block == block));
        float top = block.Rooms.Where(r => r.Level == level).Max(r => r.Floor) + Sea.RoomHeight + Hull.Above;
        // The wall is at one of its narrow ends, the one where the concrete is.
        int wall = Enumerable.Range(0, 4).First(w => w % 2 == 0 == foot.Width > foot.Length && _hull.At(Geo.Flat(foot.Middle + Compass.Flat(w) * (MathF.Max(foot.Width, foot.Length) / 2 + 0.2f), _plan.Sea!.Dock.Room.Floor + 1)) >= 0);
        var back = Compass.Flat(wall);
        Vector3[] Ring(float y, float outer) => [.. Corners(foot, y).Select(p => Vector2.Dot(new Vector2(p.X, p.Z) - foot.Middle, back) < 0 ? p + Geo.Flat(back * outer, 0) : p)];
        var stone = _wallHigh * 0.84f;
        if (_plan.Rooms.Any(r => r.Floor > top && r.Floor < top + 2 && r.Cells.Keys.Any(c => new Rect(c.X - 1, c.Z - 1, c.X + 2, c.Z + 2).Metres.Touches(foot))))
        {
            Poured(b, solid, foot, Hull.Foundation, top + 0.05f, Material.Boards, stone);
            return;
        }
        Poured(b, solid, Ring(Hull.Foundation, 0), Ring(top - 2.2f, 0), Material.Boards, stone);
        Poured(b, solid, Ring(top - 2.2f, 0), Ring(top + 0.9f, 1.0f), Material.Boards, stone);
    }

    /// <summary>Hoops of concrete around a passage, like the rings of a tunnel, and two pipes along its walls.</summary>
    private void Tunnel(Hull.Mass m)
    {
        var (b, solid) = OnHull(m);
        var r = m.Passage!;
        if (_level == 2) return;
        float low = r.Floor - Hull.Below, high = r.Ceiling + Hull.Below;
        var stone = _wallHigh * 0.84f;
        foreach (var e in r.Edges)
        {
            if (e.Length < 2) continue;
            var outer = e.From - e.Inward * 0.5f;
            bool x = MathF.Abs(e.Inward.X) > 0.5f;
            // Half of a hoop: up this wall, and over the roof and under the floor to the middle.
            float over = Across(r, e) / 2 + 0.5f;
            int hoops = (int)(e.Length / 3);
            for (int i = 0; i < hoops; i++)
            {
                var at = outer + e.Along * (e.Length * (i + 0.5f) / hoops);
                var wall = Box(at, 0.5f, -0.2f, 0);
                if (_hull.Free(Box(at, 0.5f, -0.2f, -0.05f), low - 0.1f, high + 0.1f)) Poured(b, solid, wall, low - 0.2f, high + 0.2f, Material.Concrete, stone);
                var roof = Box(at, 0.5f, 0, over);
                Poured(b, solid, roof, high, high + 0.2f, Material.Concrete, stone);
                Poured(b, solid, roof, low - 0.2f, low, Material.Concrete, stone, false);
            }
            if (e.Length < 4) continue;
            foreach (float y in new[] { r.Floor + 0.5f, r.Floor + 0.85f })
            {
                Vector3 P(float s, float d) => Geo.Flat(outer + e.Along * s - e.Inward * d, y);
                if (_hull.Free(Box(outer + e.Along * (e.Length / 2), e.Length - 1, -0.45f, -0.05f), y - 0.2f, y + 0.2f)) b.Pipe([P(0.4f, 0), P(0.4f, 0.32f), P(e.Length - 0.4f, 0.32f), P(e.Length - 0.4f, 0)], y > r.Floor + 0.6f ? 0.07f : 0.13f, Material.Metal, _style["pipe"] * 0.7f, 9);
            }

            Area Box(Vector2 mid, float wide, float d0, float d1)
            {
                Vector2 p = mid - e.Along * (wide / 2) + e.Inward * d0, q = mid + e.Along * (wide / 2) + e.Inward * d1;
                return new(MathF.Min(p.X, q.X), MathF.Min(p.Y, q.Y), MathF.Max(p.X, q.X), MathF.Max(p.Y, q.Y));
            }
        }
        static float Across(Room r, Edge e)
        {
            float far = 0.25f;
            while (r.Holds((e.From + e.To) / 2 + e.Inward * (far + 0.5f))) far += 0.5f;
            return far + 0.25f;
        }
    }

    // ---------------------------------------------------------------- the two ways in

    /// <summary>From the platform in front of the diver's hatch down to the sea bed, with a landing halfway if it is high.</summary>
    private void DiversStair()
    {
        var hatch = _plan.WaysOf(_plan.Sea!.Escape).First(w => w.B is null && w.Kind == WayKind.Entrance);
        var (b, solid) = On("outside_stairs", null);
        b.Shade = Gloom;
        var a = _hull.Platform;
        float high = hatch.Bottom;
        const float half = Hull.Stair.Half;
        Around(OnHull(MassOf(_plan.Sea.Escape)).Mesh, hatch);
        if (_hull.Stairs is { } down)
        {
            var (way, from, _, run, landing) = down;
            Vector2 to = Compass.Flat(way), side = Compass.Flat(way + 1);
            var all = Area.Before(from, way, 2 * half + 0.6f, run + landing + 1);
            for (int i = 0; i < 4; i++) _hung.Add((i, all, 0, high + 2.5f));
            float mid = landing > 0 ? high / 2 : 0;
            Vector3 upper = Geo.Flat(from + to * (run * (high - mid) / high), mid);
            Steps(b, solid, upper, -to, run * (high - mid) / high, half, high - mid, landing == 0);
            if (landing > 0)
            {
                var rest = Area.Before(from + to * (run / 2), way, 2 * half, landing);
                Poured(b, solid, rest, Hull.Foundation, mid, Material.Concrete, _wallHigh * 0.75f);
                foreach (int s in new[] { -1, 1 }) Rail(b, solid, upper + Geo.Flat(side * (s * (half - 0.05f)), 0), upper + Geo.Flat(side * (s * (half - 0.05f)) + to * landing, 0));
                Steps(b, solid, Geo.Flat(from + to * (run + landing), 0), -to, run / 2, half, mid, true);
            }
        }
        Rails(_hull.Stairs?.Way ?? -1);

        void Rails(int gap)
        {
            for (int way = 0; way < 4; way++)
            {
                if (way == (hatch.Facing + 2 & 3)) continue;
                Vector2 to = Compass.Flat(way), side = Compass.Flat(way + 1), edge = a.Middle + to * ((way % 2 == 0 ? a.Width : a.Length) / 2 - 0.06f);
                float wide = (way % 2 == 0 ? a.Length : a.Width) / 2 - 0.06f, shift = way == hatch.Facing ? 0 : Vector2.Dot(Compass.Flat(hatch.Facing) * 0.5f, side);
                Vector3 P(float s) => Geo.Flat(edge + side * s, high);
                if (way != gap) { Rail(b, solid, P(-wide), P(wide)); continue; }
                Rail(b, solid, P(-wide), P(shift - half));
                Rail(b, solid, P(shift + half), P(wide));
            }
        }
    }

    /// <summary>Yellow marks for whoever steers the boat: around the pool from below, or around the hatch. And lamps that burn on batteries.</summary>
    private void DockOutside()
    {
        var sea = _plan.Sea!;
        var (b, _) = OnHull(MassOf(sea.Dock.Room));
        var a = sea.Dock.Opening;
        if (sea.Dock.Kind == "pool")
        {
            float y = sea.Dock.Room.Floor - Hull.BelowPool;
            foreach (var s in Without(a.Grow(0.45f), [a])) b.Quad(new(s.X0, y - 0.02f, s.Z0), new(s.X1, y - 0.02f, s.Z0), new(s.X1, y - 0.02f, s.Z1), new(s.X0, y - 0.02f, s.Z1), -Vector3.UnitY, Material.Paint, _warning);
            foreach (var (x, z) in new[] { (a.X0 - 0.8f, a.Z0 - 0.8f), (a.X1 + 0.8f, a.Z1 + 0.8f) }) Bulb(new(x, y - 0.12f, z), -Vector3.UnitY, true);
            return;
        }
        var hatch = _plan.WaysOf(sea.Dock.Room).First(w => w.B is null && w.Kind == WayKind.Entrance);
        Around(b, hatch);
    }

    /// <summary>A painted frame around a hatch, and a lamp on each side.</summary>
    private void Around(MeshBuilder b, Way w)
    {
        Vector3 n = Compass.Vector(w.Facing), t = Compass.Vector(w.Facing + 1), o = Geo.Flat(w.At, 0) + n * 0.262f;
        float half = w.Width / 2 + w.Frame + 0.05f, top = w.Top + w.Frame + 0.05f;
        void Strip(float s0, float s1, float y0, float y1) => b.Quad(o + t * s0 + Vector3.UnitY * y0, o + t * s1 + Vector3.UnitY * y0, o + t * s1 + Vector3.UnitY * y1, o + t * s0 + Vector3.UnitY * y1, n, Material.Paint, _warning * 0.9f);
        Strip(-half - 0.25f, -half, w.Bottom, top + 0.25f); Strip(half, half + 0.25f, w.Bottom, top + 0.25f); Strip(-half, half, top, top + 0.25f);
        foreach (int s in new[] { -1, 1 }) Bulb(o + t * (s * (half + 0.55f)) + Vector3.UnitY * (w.Top - 0.1f) + n * 0.1f, n, true);
    }

    /// <summary>A lamp in a cage of steel. Those on batteries are red and weak; the others wait for the generator.</summary>
    private void Bulb(Vector3 at, Vector3 way, bool battery)
    {
        string id = battery ? $"outside_emergency_{++_lampsOutside}" : $"outside_lamp_{++_lampsOutside}";
        var (b, _) = On("outside_lamps", null);
        b.Round(at - way * 0.12f, at, 0.17f, 0.17f, 12, Material.Metal, _dark);
        if (_level == 0) for (int i = 0; i < 4; i++) { var t = Compass.Vector(i); if (MathF.Abs(Vector3.Dot(t, way)) > 0.5f) t = i < 2 ? Vector3.UnitY : -Vector3.UnitY; b.Beam(at + t * 0.15f, at + t * 0.15f + way * 0.2f, 0.02f, 0.02f, Material.Metal, _steel, ends: false); b.Beam(at + t * 0.15f + way * 0.2f, at + way * 0.2f, 0.02f, 0.02f, Material.Metal, _steel, ends: false); }
        var glow = at + way * 0.02f;
        var shape = _style.Lamps;
        string color = battery ? shape.EmergencyColor : shape.Color;
        Glow(id, null, glow, (g, _) => g.Round(Vector3.Zero, way * 0.14f, 0.11f, 0.08f, 12, Material.Glow, Geo.Linear(color)),
            battery ? new(id, null, glow, way, _plan.Recipe.Works ? "off" : "emergency", "emergency", color, shape.EmergencyCandela * 4, 12) : new(id, null, glow, way, MainState, "main", color, shape.Candela * 1.5f, 18));
    }

    /// <summary>On the tower, for the boat that looks for the station in the dark.</summary>
    private void Beacon(Vector3 top)
    {
        var (b, _) = On("outside_lamps", null);
        b.Round(top, top + Vector3.UnitY * 1.6f, 0.09f, 0.06f, 10, Material.Metal, _dark);
        if (_level < 2) for (int i = 0; i < 3; i++) { float a = i * 2 * Geo.Pi / 3; b.Beam(top + Vector3.UnitY * 1.1f, top + new Vector3(Geo.Cos(a), 0, Geo.Sin(a)) * 0.8f, 0.03f, 0.03f, Material.Metal, _dark, ends: false); }
        Bulb(top + Vector3.UnitY * 1.72f, Vector3.UnitY, true);
    }

    // ---------------------------------------------------------------- what hangs on the walls

    /// <summary>A free piece of an outer wall: its middle, and the way it looks.</summary>
    private (Vector3 At, int Way)? FreeWall(Rng rng, List<Room> rooms, float wide, float low, float high, float deep)
    {
        for (int go = 0; go < 60; go++)
        {
            var r = rng.Pick(rooms);
            var e = rng.Pick(r.Edges);
            if (e.Length < wide + 0.2f) { rng.Next(); continue; }
            int way = Enumerable.Range(0, 4).First(w => Vector2.Dot(Compass.Flat(w), e.Inward) < -0.9f);
            var face = e.From + e.Along * rng.Between(wide / 2 + 0.1f, e.Length - wide / 2 - 0.1f) - e.Inward * 0.5f;
            Area before = Area.Before(face, way, wide, deep), behind = Area.Before(face, way + 2 & 3, wide, 0.2f);
            float y0 = r.Floor + low, y1 = r.Floor + high;
            if (!_hull.Free(before, y0, y1) || _hull.At(Geo.Flat(behind.Middle, y0)) < 0) continue;
            if (_hung.Any(h => h.Way == way && y0 < h.High && y1 > h.Low && h.Foot.Touches(before.Grow(0.1f)))) continue;
            _hung.Add((way, before, y0, y1));
            return (Geo.Flat(face, r.Floor), way);
        }
        return null;
    }

    private void Fittings(Hull.Mass m)
    {
        var block = m.Block!;
        var (b, solid) = OnHull(m);
        var rng = Rng.For(_seed, "fittings " + block.Id);
        var main = block.Rooms.Where(r => r.Level == _plan.Sea!.Main).ToList();
        var up = Vector3.UnitY;
        void Box(Vector3 p, Vector3 q, Material k, Vector3 c) => b.Box(Vector3.Min(p, q), Vector3.Max(p, q), k, c);

        // The name by which the walls inside call it.
        string text = block.Theme switch { "dock" => "DOCK", "escape" => "ESCAPE", _ => (block.Index + 1).ToString("00") };
        int names = 0;
        // As large as there is space between the fins, and on two walls if there is.
        foreach (float size in new[] { 2.3f, 1.8f, 1.3f, 0.9f }) while (names < 2 && FreeWall(rng, main, Letters.Width(text, size) + 0.6f, 1.6f - size / 2, 2.1f + size / 2, 0.5f) is { } spot)
        {
            names++;
            float width = Letters.Width(text, size);
            Vector3 n = Compass.Vector(spot.Way), right = Vector3.Cross(up, n);
            // A smooth panel behind it, so that it reads on ribbed walls too.
            Vector3 c = spot.At + up * 1.85f;
            Box(c - right * (width / 2 + 0.25f) - up * (size / 2 + 0.2f), c + right * (width / 2 + 0.25f) + up * (size / 2 + 0.2f) + n * 0.17f, Material.Concrete, _wallHigh * 0.38f);
            if (_level < 2) Letters.Write(b, text, c - right * (width / 2) + up * (size / 2) + n * 0.185f, n, size, new(0.80f, 0.77f, 0.64f));
        }

        // Lamps under a small hood of steel, high on the walls.
        for (int i = 0; i < 3; i++) if (FreeWall(rng, main, 0.8f, 2.9f, 3.4f, 1) is { } spot)
        {
            Vector3 n = Compass.Vector(spot.Way), t = Compass.Vector(spot.Way + 1), c = spot.At + up * 3.2f;
            Box(c - t * 0.25f, c + t * 0.25f + n * 0.7f + up * 0.06f, Material.Metal, _dark);
            b.Beam(c - up * 0.35f, c + n * 0.6f, 0.05f, 0.05f, Material.Metal, _dark, ends: false);
            Bulb(c + n * 0.45f - up * 0.13f, -up, false);
        }

        // Rungs up to the roof. On the highest floor, because the lower ones may stand back.
        var highest = block.Rooms.Where(r => r.Level == block.Rooms.Min(o => o.Level)).ToList();
        if (FreeWall(rng, highest, 0.9f, 0.1f, 3.9f, 0.5f) is { } climb && _level < 2)
        {
            Vector3 n = Compass.Vector(climb.Way), t = Compass.Vector(climb.Way + 1);
            for (float y = 0.3f; y < 3.4f; y += _level == 0 ? 0.3f : 0.6f) b.Pipe([climb.At - t * 0.25f + up * y, climb.At - t * 0.25f + up * y + n * 0.2f, climb.At + t * 0.25f + up * y + n * 0.2f, climb.At + t * 0.25f + up * y], 0.02f, Material.Metal, _rust, 5);
        }

        // Grilles through which the machines take and give back water.
        for (int i = 0, k = block.Theme == "energy" ? 4 : rng.Whole(0, 2); i < k; i++) if (FreeWall(rng, block.Rooms, 1.8f, 0.5f, 2.3f, 0.5f) is { } spot)
        {
            Vector3 n = Compass.Vector(spot.Way), t = Compass.Vector(spot.Way + 1), c = spot.At + up * 1.4f;
            Box(c - t * 0.8f - up * 0.7f, c + t * 0.8f + up * 0.7f + n * 0.16f, Material.Metal, _dark);
            if (_level < 2) for (int l = 0; l < 7; l++) { float y = -0.56f + l * 0.17f; b.Quad(c - t * 0.7f + up * y + n * 0.17f, c + t * 0.7f + up * y + n * 0.17f, c + t * 0.7f + up * (y + 0.12f) + n * 0.25f, c - t * 0.7f + up * (y + 0.12f) + n * 0.25f, n - up * 0.1f, Material.Metal, _rust); }
        }

        // Pipes from the sea bed up over the edge of the roof.
        for (int i = 0, k = block.Theme == "energy" ? 3 : rng.Whole(1, 2); i < k; i++) Risers(rng, block, b);
    }

    /// <summary>Two or three pipes side by side, which come out of the sea bed, run up a wall clear of its ledges and bend over the roof.</summary>
    private void Risers(Rng rng, Block block, MeshBuilder b)
    {
        var top = block.Rooms.Where(r => r.Level == block.Rooms.Min(o => o.Level)).ToList();
        for (int go = 0; go < 40; go++)
        {
            var r = rng.Pick(top);
            var e = rng.Pick(r.Edges);
            if (e.Length < 2.4f) { rng.Next(); continue; }
            int way = Enumerable.Range(0, 4).First(w => Vector2.Dot(Compass.Flat(w), e.Inward) < -0.9f), count = 2 + go % 2;
            var face = e.From + e.Along * rng.Between(1.1f, e.Length - 1.1f) - e.Inward * 0.5f;
            float roof = r.Ceiling + Hull.Above, over = roof + 1.25f;
            // Beyond the ledges, and not in front of a window of any floor.
            var strip = Area.Before(face + Compass.Flat(way) * 0.5f, way, 1.6f, 0.5f);
            if (!_hull.Free(strip, 0, over + 0.4f) || !_hull.Clear(strip, 0, over) || !_hull.Free(Area.Before(face, way + 2 & 3, 1.6f, 2.4f), roof + 0.75f, over + 0.4f) || _hull.At(Geo.Flat(face - Compass.Flat(way) * 1.7f, roof - 0.1f)) < 0) continue;
            if (_hung.Any(h => h.Foot.Touches(strip.Grow(0.4f)))) continue;
            _hung.Add((way, strip, 0, over));
            Vector3 n = Compass.Vector(way), t = Compass.Vector(way + 1), o = Geo.Flat(face, 0);
            for (int i = 0; i < count; i++)
            {
                float s = (i - (count - 1) / 2f) * 0.5f, thick = i == 0 ? 0.17f : 0.11f, off = 0.55f + thick + 0.04f, bend = over - i * 0.12f;
                Vector3 P(float d, float y) => o + t * s + n * d + Vector3.UnitY * y;
                b.Pipe([P(off, -1), P(off, bend), P(-1.6f, bend), P(-1.6f, roof - 0.1f)], thick, Material.Metal, i == 0 ? _style["pipe"] * 0.7f : _rust * 0.8f, 10);
                if (_level == 0) for (float y = 1.5f; y < over - 1; y += 3) b.Round(P(off, y), P(off, y + 0.12f), thick * 1.3f, thick * 1.3f, 10, Material.Metal, _dark);
            }
            return;
        }
    }
}
