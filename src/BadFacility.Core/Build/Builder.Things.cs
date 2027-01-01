using System.Numerics;

namespace BadFacility.Core;

/// <summary>What stands in the rooms: catwalk, stairs, ladders, the generator, desks and benches, and the car of the lift.</summary>
public sealed partial class Builder
{
    private const float RailHeight = 1.1f;

    private void Things()
    {
        foreach (var f in _plan.Fixtures)
            switch (f.Kind)
            {
                case "deck": case "landing": Deck(f); break;
                case "stairs": if (f.Room.Job == "stairwell") Flight(f); else Stairs(f); break;
                case "generator": Generator(f); break;
                case "desk": Desk(f); break;
                case "bench": Bench(f); break;
                case "slab": Slab(f); break;
                case "pillar": Pillar(f); break;
                case "rack": Rack(f); break;
                case "ring": Balcony(f); break;
                case "bridge": Bridge(f); break;
                case "perch": Perch(f); break;
                case "tank": Tank(f); break;
                case "missile": Missile(f); break;
                case "cistern": Cistern(f); break;
                case "reactor": Reactor(f); break;
                case "turbine": Turbine(f); break;
                case "server": Server(f); break;
                case "cell": CellOf(f); break;
            }
        Railings();
        foreach (var c in _plan.Climbs) if (c.Lift) LiftCar(c); else Ladder(c);
        foreach (var c in _plan.Controls.Where(c => c.Kind != "switch")) ControlBox(c);
    }

    /// <summary>A floor of grating on steel beams.</summary>
    private void Deck(Fixture f)
    {
        var (b, solid) = On(f.Room);
        float top = f.Room.Floor + f.Above;
        solid.Box(f.Foot, top - 0.1f, top);
        var a = f.Foot;
        if (_level == 2) { b.Box(a, top - 0.1f, top, Material.Metal, _dark); return; }
        foreach (int side in new[] { -1, 1 }) b.Quad(new(a.X0, top + 0.004f * side, a.Z0), new(a.X1, top + 0.004f * side, a.Z0), new(a.X1, top + 0.004f * side, a.Z1), new(a.X0, top + 0.004f * side, a.Z1), Vector3.UnitY * side, Material.Grate, _steel);
        // Beams around the edge and across.
        bool alongX = a.Width > a.Length;
        float low = top - 0.16f;
        foreach (float x in new[] { a.X0 + 0.04f, a.X1 - 0.04f }) b.Box(new(x - 0.04f, low, a.Z0), new(x + 0.04f, top + 0.01f, a.Z1), Material.Metal, _dark);
        foreach (float z in new[] { a.Z0 + 0.04f, a.Z1 - 0.04f }) b.Box(new(a.X0, low, z - 0.04f), new(a.X1, top + 0.01f, z + 0.04f), Material.Metal, _dark);
        float run = alongX ? a.Width : a.Length;
        int parts = Math.Max(1, (int)(run / 1.5f));
        for (int i = 1; i < parts; i++)
        {
            float s = run * i / parts;
            if (alongX) b.Box(new(a.X0 + s - 0.03f, low, a.Z0), new(a.X0 + s + 0.03f, top - 0.01f, a.Z1), Material.Metal, _dark); else b.Box(new(a.X0, low, a.Z0 + s - 0.03f), new(a.X1, top - 0.01f, a.Z0 + s + 0.03f), Material.Metal, _dark);
        }
        // The catwalk is held by struts from the wall behind it.
        if (f.Id != "catwalk_1") return;
        Vector3 inward = Compass.Vector(f.Facing), side_ = Compass.Vector(f.Facing + 1), back = Geo.Flat(a.Middle, 0) - inward * (Planner.DeckWidth / 2);
        for (int i = 0; i <= parts / 2; i++)
        {
            float s = (i / (float)(parts / 2) - 0.5f) * (run - 0.5f);
            b.Beam(back + side_ * s + Vector3.UnitY * (top - 1.5f) + inward * 0.05f, back + side_ * s + Vector3.UnitY * (top - 0.14f) + inward * (Planner.DeckWidth - 0.15f), 0.09f, 0.09f, Material.Metal, _steel, ends: false);
        }
    }

    /// <summary>Drawn with treads, but walked on as a slope, because game characters stumble on steps.</summary>
    private void Stairs(Fixture f)
    {
        var (b, solid) = On(f.Room);
        Vector3 way = Compass.Vector(f.Facing), side = Compass.Vector(f.Facing + 1);
        float run = Planner.StairRun, half = Planner.StairWidth / 2, floor = f.Room.Floor, rise = f.Height;
        Vector3 low = Geo.Flat(f.Foot.Middle, floor) - way * (run / 2), high = low + way * run + Vector3.UnitY * rise;
        Vector3 thick = -Vector3.UnitY * 0.22f;
        solid.Block([low - side * half + thick, low + side * half + thick, low + side * half, low - side * half], [high - side * half + thick, high + side * half + thick, high + side * half, high - side * half]);
        foreach (int s in new[] { -1, 1 })
        {
            Vector3 o = side * (s * (half - 0.03f));
            b.Beam(low + o - Vector3.UnitY * 0.1f, high + o - Vector3.UnitY * 0.1f, 0.06f, 0.26f, Material.Metal, _dark);
            Rail(b, solid, low + o + way * 0.1f, high + o);
        }
        int steps = _level switch { 0 => 22, 1 => 11, _ => 0 };
        for (int i = 1; i <= steps; i++)
        {
            Vector3 at = Vector3.Lerp(low, high, (i - 0.5f) / steps) + Vector3.UnitY * 0.01f;
            b.Beam(at - side * (half - 0.06f), at + side * (half - 0.06f), 0.27f, 0.035f, Material.Metal, i % 11 == 1 ? _warning : _steel, Vector3.UnitY, false);
        }
        if (steps == 0) b.Beam(low, high, half * 2 - 0.1f, 0.05f, Material.Metal, _steel, null, false);
    }

    /// <summary>A wide flight of concrete. The one that starts on the floor is solid underneath, so nothing hides or gets stuck there.</summary>
    private void Flight(Fixture f)
    {
        var (b, solid) = On(f.Room);
        Vector3 way = Compass.Vector(f.Facing);
        float run = f.Facing % 2 == 0 ? f.Foot.Width : f.Foot.Length, half = (f.Facing % 2 == 0 ? f.Foot.Length : f.Foot.Width) / 2, floor = f.Room.Floor + f.Above;
        Steps(b, solid, Geo.Flat(f.Foot.Middle, floor) - way * (run / 2), Compass.Flat(f.Facing), run, half, f.Height, f.Above == 0);
    }

    /// <summary>Steps of concrete from a point upwards, with a rail on both sides. On the floor they are solid down to it, otherwise a slab.</summary>
    private void Steps(MeshBuilder b, Solid solid, Vector3 low, Vector2 towards, float run, float half, float rise, bool onFloor)
    {
        Vector3 way = Geo.Flat(towards, 0), side = new(-way.Z, 0, way.X), up = Vector3.UnitY;
        Vector3 high = low + way * run + up * rise;
        Vector3 under = onFloor ? -up * rise : -up * 0.4f, start = onFloor ? low : low - up * 0.4f;
        // What one walks on is a slope, as with all stairs.
        solid.Block([start - side * half, start + side * half, low + side * half, low - side * half], [high - side * half + under, high + side * half + under, high + side * half, high - side * half]);
        int steps = _level switch { 0 => 25, 1 => 13, _ => 7 };
        var stone = _wallHigh * 0.75f;
        for (int i = 0; i < steps; i++)
        {
            // Half a step above and half below the slope.
            float s0 = run * i / steps, s1 = run * (i + 1) / steps, y0 = rise * i / steps, y1 = rise * (i + 1) / steps, drop = rise / steps / 2;
            Vector3 P(float s, float y, float c) => low + way * s + up * (y - drop) + side * c;
            var worn = Dirty(stone, P(s0, y1, 0), 1.2f);
            b.Quad(P(s0, y1, -half), P(s0, y1, half), P(s1, y1, half), P(s1, y1, -half), up, Material.Concrete, worn);
            b.Quad(P(s0, y0, -half), P(s0, y0, half), P(s0, y1, half), P(s0, y1, -half), -way, Material.Concrete, worn * 0.8f);
            if (_level == 0) b.Quad(P(s0, y1, -half) + up * 0.004f, P(s0, y1, half) + up * 0.004f, P(s0 + 0.05f, y1, half) + up * 0.004f, P(s0 + 0.05f, y1, -half) + up * 0.004f, up, Material.Paint, _warning * 0.7f);
            foreach (int c in new[] { -1, 1 })
            {
                float foot0 = onFloor ? drop : y0 - 0.4f, foot1 = onFloor ? drop : y1 - 0.4f;
                b.Quad(P(s0, foot0, half * c), P(s1, foot1, half * c), P(s1, y1, half * c), P(s0, y1, half * c), side * c, Material.Concrete, stone * 0.8f);
            }
        }
        if (!onFloor) b.Quad(low - side * half - up * 0.4f, low + side * half - up * 0.4f, high + side * half - up * 0.4f, high - side * half - up * 0.4f, -up, Material.Concrete, stone * 0.7f);
        foreach (int s in new[] { -1, 1 }) Rail(b, solid, low + side * (s * (half - 0.05f)), high + side * (s * (half - 0.05f)));
    }

    /// <summary>A platform of a big staircase, with railings where it is open.</summary>
    private void Slab(Fixture f)
    {
        var (b, solid) = On(f.Room);
        float top = f.Room.Floor + f.Above;
        solid.Box(f.Foot, top - f.Height, top);
        b.Box(f.Foot, top - f.Height, top, Material.Concrete, _wallHigh * 0.7f, (1, 1));
        var a = f.Foot;
        int nx = _level == 0 ? (int)MathF.Ceiling(a.Width) : 1, nz = _level == 0 ? (int)MathF.Ceiling(a.Length) : 1;
        for (int i = 0; i < nx; i++) for (int j = 0; j < nz; j++)
        {
            Vector3 P(int x, int z) => new(Geo.Lerp(a.X0, a.X1, x / (float)nx), top, Geo.Lerp(a.Z0, a.Z1, z / (float)nz));
            b.Quad(P(i, j), P(i + 1, j), P(i + 1, j + 1), P(i, j + 1), Vector3.UnitY, Material.Floor, Dirty(_style["floor"], P(i, j), 1.3f), Dirty(_style["floor"], P(i + 1, j), 1.3f), Dirty(_style["floor"], P(i + 1, j + 1), 1.3f), Dirty(_style["floor"], P(i, j + 1), 1.3f));
        }
        // The open side is the one with the flights: the front of the balcony, the back of the platform.
        bool balcony = f.Above > _plan.StoreyHeight - 1;
        Vector3 ahead = Compass.Vector(f.Facing), across = Compass.Vector(f.Facing + 1), edge = Geo.Flat(a.Middle, top) + ahead * ((balcony ? 1 : -1) * ((f.Facing % 2 == 0 ? a.Width : a.Length) / 2 - 0.05f));
        float half = (f.Facing % 2 == 0 ? a.Length : a.Width) / 2;
        // Rail between the flights that end here.
        var gaps = _plan.Fixtures.Where(s => s.Room == f.Room && s.Kind == "stairs" && (balcony ? s.Above + s.Height > f.Above - 0.1f : true)).Select(s =>
        {
            float m = Vector3.Dot(Geo.Flat(s.Foot.Middle, top) - edge, across), w = (f.Facing % 2 == 0 ? s.Foot.Length : s.Foot.Width) / 2;
            return (From: m - w + 0.05f, To: m + w - 0.05f);
        }).OrderBy(g => g.From).Append((half, half)).ToList();
        float from = -half;
        foreach (var (g0, g1) in gaps) { if (g0 - from > 0.2f) Rail(b, solid, edge + across * from, edge + across * g0); from = g1; }
    }

    private void Pillar(Fixture f)
    {
        var (b, solid) = On(f.Room);
        float floor = f.Room.Floor, top = f.Room.Ceiling;
        solid.Box(f.Foot, floor, top);
        b.Box(f.Foot, floor + 1.3f, top, Material.Concrete, _wallHigh * 0.9f, (1, -1), (1, 1));
        b.Box(f.Foot.Grow(0.03f), floor, floor + 1.3f, Material.Paint, _wallLow, (1, -1));
        if (_level == 2) return;
        b.Box(f.Foot.Grow(0.035f), floor + 1.12f, floor + 1.26f, Material.Paint, ColorOf(f.Room));
        // It widens under the ceiling, as pillars that carry a mountain do.
        b.Box(f.Foot.Grow(0.25f), top - 0.35f, top, Material.Concrete, _wallHigh * 0.8f, (1, 1));
        b.Box(f.Foot.Grow(0.06f), floor, floor + 0.2f, Material.Metal, _dark);
    }

    /// <summary>Steel uprights with four shelves, half full of boxes. One bumps into all of it as one block.</summary>
    private void Rack(Fixture f)
    {
        var (b, solid) = On(f.Room);
        solid.Box(f.Foot, f.Room.Floor, f.Room.Floor + f.Height);
        Vector3 across = Compass.Vector(f.Facing), along = Compass.Vector(f.Facing + 1), o = Geo.Flat(f.Foot.Middle, f.Room.Floor);
        float half = MathF.Max(f.Foot.Width, f.Foot.Length) / 2, deep = MathF.Min(f.Foot.Width, f.Foot.Length) / 2;
        Vector3 P(float s, float y, float q) => o + along * s + Vector3.UnitY * y + across * q;
        void Box(float s0, float s1, float y0, float y1, float q0, float q1, Material m, Vector3 c) => b.Box(Vector3.Min(P(s0, y0, q0), P(s1, y1, q1)), Vector3.Max(P(s0, y0, q0), P(s1, y1, q1)), m, c);
        int bays = Math.Max(1, (int)MathF.Round(half * 2 / 2.7f));
        var beam = Geo.Linear(_plan.Recipe.OwnerColor);
        var rng = Rng.For(_seed, f.Id);
        float[] shelves = [0.12f, 1.55f, 3.0f];
        for (int i = 0; i <= bays; i++)
        {
            float s = Math.Clamp(-half + i * half * 2 / bays, -half + 0.06f, half - 0.06f);
            foreach (int q in new[] { -1, 1 }) Box(s - 0.05f, s + 0.05f, 0, f.Height, q * (deep - 0.05f) - 0.05f, q * (deep - 0.05f) + 0.05f, Material.Metal, _steel * 0.8f);
            if (_level == 0) for (int k = 0; k < 3; k++) b.Beam(P(s, 0.2f + k * 1.4f, k % 2 == 0 ? -deep + 0.05f : deep - 0.05f), P(s, 1.6f + k * 1.4f, k % 2 == 0 ? deep - 0.05f : -deep + 0.05f), 0.04f, 0.04f, Material.Metal, _steel * 0.8f, ends: false);
        }
        foreach (float y in shelves)
        {
            Box(-half, half, y - 0.02f, y + 0.02f, -deep + 0.05f, deep - 0.05f, Material.Metal, _dark);
            if (_level < 2) foreach (int q in new[] { -1, 1 }) Box(-half, half, y - 0.1f, y + 0.02f, q * (deep - 0.04f) - 0.03f, q * (deep - 0.04f) + 0.03f, Material.Paint, beam);
            for (int i = 0; i < bays; i++) for (int k = 0; k < 2; k++)
            {
                // The same boxes at every level of detail, so nothing jumps.
                float wide = rng.Between(0.7f, 1.15f), high = rng.Between(0.5f, 1.15f), far = rng.Between(0.8f, 1.1f), s = -half + (i + 0.27f + k * 0.46f) * half * 2 / bays;
                var color = rng.Next() switch { < 0.5f => new Vector3(0.23f, 0.15f, 0.08f), < 0.7f => new Vector3(0.12f, 0.17f, 0.12f), < 0.85f => new Vector3(0.3f, 0.3f, 0.28f), _ => new Vector3(0.09f, 0.14f, 0.2f) };
                if (!rng.Chance(0.62f)) continue;
                Box(s - wide / 2, s + wide / 2, y + 0.02f, y + 0.02f + high, -far / 2, far / 2, Material.Paint, color);
                if (_level == 0) Box(s - wide / 2 - 0.01f, s + wide / 2 + 0.01f, y + high * 0.45f, y + high * 0.55f, -far / 2 - 0.01f, far / 2 + 0.01f, Material.Metal, color * 0.5f);
            }
        }
    }

    /// <summary>Two bars on posts. The points lie on the floor. One bumps into a thin wall as high as the upper bar.</summary>
    private void Rail(MeshBuilder b, Solid solid, Vector3 from, Vector3 to)
    {
        float length = Vector3.Distance(from, to);
        if (length < 0.15f) return;
        Vector3 up = Vector3.UnitY * RailHeight, way = Geo.Normal((to - from) with { Y = 0 }), side = Vector3.Cross(way, Vector3.UnitY) * 0.03f;
        solid.Block([from - side, from + side, from + side + up, from - side + up], [to - side, to + side, to + side + up, to - side + up]);
        b.Beam(from + up, to + up, 0.05f, 0.05f, Material.Paint, _warning, ends: false);
        if (_level == 2) return;
        b.Beam(from + up * 0.55f, to + up * 0.55f, 0.035f, 0.035f, Material.Paint, _warning, ends: false);
        int posts = Math.Max(1, (int)MathF.Round(length / 1.3f));
        for (int i = 0; i <= posts; i++) { var p = Vector3.Lerp(from, to, i / (float)posts); b.Beam(p, p + up, 0.045f, 0.045f, Material.Paint, _warning, ends: false); }
    }

    /// <summary>Around the open edges of the catwalk and of the hole in the hut.</summary>
    private void Railings()
    {
        var deck = _plan.Fixtures.First(f => f.Id == "catwalk_1");
        var platform = _plan.Fixtures.First(f => f.Id == "catwalk_1_platform");
        var stairs = _plan.Fixtures.First(f => f.Id == "stairs_1");
        var ladder = _plan.Climbs.First(c => c.Id == "ladder_b");
        var (b, solid) = On(deck.Room);
        float top = deck.Room.Floor + deck.Above;
        Vector3 inward = Compass.Vector(deck.Facing), side = Compass.Vector(deck.Facing + 1);
        float S(Vector2 p) => p.X * side.X + p.Y * side.Z;
        (float, float) Span(Area a) { float p = S(new(a.X0, a.Z0)), q = S(new(a.X1, a.Z1)); return (MathF.Min(p, q), MathF.Max(p, q)); }
        var (start, end) = Span(deck.Foot);
        var (p0, p1) = Span(platform.Foot);
        float climb = S(new(ladder.Bottom.X, ladder.Bottom.Z));
        float edge = Vector3.Dot(Geo.Flat(deck.Foot.Middle, 0), inward) + Planner.DeckWidth / 2 - 0.04f;
        Vector3 At(float s, float off = 0) => side * s + inward * (edge + off) + Vector3.UnitY * top;
        // Open towards the platform and where the ladder comes up.
        float from = start;
        foreach (var (g0, g1) in new[] { (p0 + 0.04f, p1 - 0.04f), (climb - 0.45f, climb + 0.45f), (end, end) }.OrderBy(g => g.Item1)) { Rail(b, solid, At(from), At(g0)); from = g1; }
        // The platform is open towards the catwalk and the stairs.
        bool rising = Vector3.Dot(Compass.Vector(stairs.Facing), side) > 0;
        float far = Planner.StairWidth, closed = rising ? p1 - 0.04f : p0 + 0.04f;
        Rail(b, solid, At(closed, 0.04f), At(closed, far));
        Rail(b, solid, At(p0 + 0.04f, far), At(p1 - 0.04f, far));

        foreach (var room in _plan.Rooms.Where(r => r.Hole is not null)) for (int way = 0; way < 4; way++)
        {
            var hut = On(room);
            var hole = room.Hole!.Bounds.Metres.Grow(0.1f);
            Vector3 n = Compass.Vector(way), t = Compass.Vector(way + 1), middle = Geo.Flat(hole.Middle, room.Floor) + n * (hole.Width / 2);
            if (way != _plan.Climbs.First(c => c.Shaft == room.Hole).Facing) { Rail(hut.Mesh, hut.Solid, middle - t * (hole.Width / 2), middle + t * (hole.Width / 2)); continue; }
            // A gap for the one who climbs out.
            Rail(hut.Mesh, hut.Solid, middle - t * (hole.Width / 2), middle - t * 0.55f);
            Rail(hut.Mesh, hut.Solid, middle + t * 0.55f, middle + t * (hole.Width / 2));
        }
    }

    /// <summary>One climbs between its rails and steps off at the top without turning round. It has no solid: a game knows it from the file.</summary>
    private void Ladder(Climb c)
    {
        var (b, _) = On(c.From);
        Vector3 side = Compass.Vector(c.Facing + 1), wall = Compass.Vector(c.Facing);
        float top = c.Top.Y + 1.05f;
        foreach (int s in new[] { -1, 1 })
        {
            Vector3 o = side * (s * 0.42f);
            for (float y = c.Bottom.Y; y < top - 0.01f; y += 3) b.Beam((c.Bottom + o) with { Y = y }, (c.Bottom + o) with { Y = MathF.Min(y + 3, top) }, 0.05f, 0.08f, Material.Paint, _warning, wall, false);
            if (_level == 0) for (float y = c.Bottom.Y + 1; y < c.Top.Y - 0.3f; y += 2) b.Beam((c.Bottom + o) with { Y = y }, (c.Bottom + o + wall * 0.14f) with { Y = y }, 0.04f, 0.04f, Material.Metal, _dark, ends: false);
        }
        float step = _level switch { 0 => 0.3f, 1 => 0.6f, _ => 1.5f };
        for (float y = c.Bottom.Y + 0.3f; y <= c.Top.Y - 0.05f; y += step) b.Beam((c.Bottom - side * 0.42f) with { Y = y }, (c.Bottom + side * 0.42f) with { Y = y }, 0.035f, 0.035f, Material.Metal, _steel, ends: false);
    }

    // ---------------------------------------------------------------- machines

    private void Generator(Fixture f)
    {
        var (b, solid) = On(f.Room);
        // Its own space: L along the machine, D towards the panel.
        Vector3 d = Compass.Vector(f.Facing), l = Compass.Vector(f.Facing + 1), o = Geo.Flat(f.Foot.Middle, f.Room.Floor), up = Vector3.UnitY;
        Vector3 P(float s, float y, float q) => o + l * s + up * y + d * q;
        void Box(float s0, float s1, float y0, float y1, float q0, float q1, Material m, Vector3 c, bool hard = false)
        {
            Vector3 p = P(s0, y0, q0), q = P(s1, y1, q1), min = Vector3.Min(p, q), max = Vector3.Max(p, q);
            b.Box(min, max, m, c);
            if (hard) solid.Box(min, max);
        }
        var body = Geo.Linear(_plan.Recipe.OwnerColor);
        // Yellow line on the floor: keep out.
        if (_level < 2) foreach (var (s0, s1, q0, q1) in new[] { (-3.6f, 3.6f, 1.75f, 1.87f), (-3.6f, 3.6f, -1.87f, -1.75f), (-3.6f, -3.48f, -1.75f, 1.75f), (3.48f, 3.6f, -1.75f, 1.75f) })
            b.Quad(P(s0, 0.012f, q0), P(s1, 0.012f, q0), P(s1, 0.012f, q1), P(s0, 0.012f, q1), up, Material.Paint, _warning * 0.8f);
        Box(-3.1f, 3.1f, 0, 0.35f, -1.3f, 1.3f, Material.Concrete, _wallHigh * 0.8f, true); // plinth
        Box(-2.9f, 2.9f, 0.35f, 0.55f, -1.0f, 1.0f, Material.Metal, _dark, true);
        Box(-2.4f, 0.7f, 0.55f, 1.9f, -0.8f, 0.8f, Material.Paint, body, true); // the engine
        Box(-2.3f, 0.6f, 1.9f, 2.35f, -0.55f, 0.55f, Material.Metal, _steel, true);
        solid.Box(Vector3.Min(P(0.7f, 0.55f, -0.75f), P(2.7f, 2.2f, 0.75f)), Vector3.Max(P(0.7f, 0.55f, -0.75f), P(2.7f, 2.2f, 0.75f)));
        b.Round(P(0.7f, 1.35f, 0), P(2.5f, 1.35f, 0), 0.8f, 0.8f, 20, Material.Paint, body * 0.85f); // the alternator
        b.Round(P(2.5f, 1.35f, 0), P(2.7f, 1.35f, 0), 0.8f, 0.45f, 20, Material.Metal, _dark);
        Box(-2.85f, -2.45f, 0.55f, 2.4f, -0.95f, 0.95f, Material.Metal, _dark, true); // the radiator
        if (_level == 0)
        {
            for (int i = 0; i < 9; i++) Box(-2.88f, -2.84f, 0.75f + i * 0.17f, 0.82f + i * 0.17f, -0.85f, 0.85f, Material.Metal, _steel);
            for (int i = 0; i < 6; i++)
            {
                float s = -2.05f + i * 0.48f;
                Box(s, s + 0.34f, 2.35f, 2.5f, -0.42f, 0.42f, Material.Paint, body); // valve covers
                foreach (int side in new[] { -1, 1 }) { b.Pipe([P(s + 0.17f, 1.75f, side * 0.8f), P(s + 0.17f, 1.75f, side * 0.98f), P(s + 0.17f, 2.2f, side * 0.98f)], 0.06f, Material.Metal, _rust, 7); Box(s + 0.02f, s + 0.32f, 0.75f, 1.2f, side * 0.8f, side * 0.84f, Material.Metal, _steel); }
            }
            foreach (float s in new[] { 0.95f, 1.6f, 2.25f }) b.Round(P(s, 1.35f, 0), P(s + 0.08f, 1.35f, 0), 0.84f, 0.84f, 20, Material.Metal, _dark);
        }
        foreach (int side in new[] { -1, 1 }) b.Round(P(-2.25f, 2.28f, side * 0.98f), P(0.7f, 2.28f, side * 0.98f), 0.13f, 0.13f, 9, Material.Metal, _rust); // exhaust manifolds
        // The exhaust goes up through the ceiling, right below the stack.
        b.Pipe([P(0.6f, 2.28f, 0.98f), P(0.6f, 2.75f, 0.98f), P(0, 2.75f, 0.0f)], 0.13f, Material.Metal, _rust, 9);
        b.Pipe([P(0.6f, 2.28f, -0.98f), P(0.6f, 2.75f, -0.98f), P(0, 2.75f, 0.0f)], 0.13f, Material.Metal, _rust, 9);
        float ceiling = f.Room.Height;
        b.Round(P(0, 2.55f, 0), P(0, ceiling, 0), 0.34f, 0.34f, 16, Material.Metal, _rust * 1.3f);
        if (_level < 2) for (float y = 3.2f; y < ceiling; y += 1.6f) b.Round(P(0, y, 0), P(0, y + 0.08f, 0), 0.4f, 0.4f, 16, Material.Metal, _dark);
        b.Round(P(0, ceiling - 0.18f, 0), P(0, ceiling, 0), 0.62f, 0.62f, 16, Material.Metal, _dark);
        // The control panel, with the lever that somebody will have to pull.
        Box(-0.5f, 0.5f, 0.35f, 1.75f, 0.85f, 1.3f, Material.Metal, _steel, true);
        if (_level < 2)
        {
            Box(-0.42f, 0.42f, 1.1f, 1.65f, 1.3f, 1.32f, Material.Metal, _dark);
            Box(0.18f, 0.26f, 1.2f, 1.5f, 1.32f, 1.42f, Material.Paint, new Vector3(0.7f, 0.05f, 0.03f));
            for (int i = 0; i < 3; i++) b.Round(P(-0.3f + i * 0.17f, 1.5f, 1.32f), P(-0.3f + i * 0.17f, 1.5f, 1.34f), 0.06f, 0.06f, 10, Material.Paint, new(0.75f, 0.75f, 0.7f));
            for (int i = 0; i < 4; i++) Box(-0.36f + i * 0.13f, -0.28f + i * 0.13f, 1.2f, 1.27f, 1.32f, 1.345f, Material.Paint, i == 1 ? _warning : _dark * 2);
        }
        // A light that comes on with the machine.
        Glow("generator_1_light", f.Room, P(0.3f, 1.62f, 1.34f), (g, at) => g.Box(Vector3.Min(P(0.24f, 1.56f, 1.32f), P(0.36f, 1.62f, 1.35f)) - at, Vector3.Max(P(0.24f, 1.56f, 1.32f), P(0.36f, 1.62f, 1.35f)) - at, Material.Glow, new(0.3f, 1, 0.4f)),
            new("generator_1_light", f.Room, P(0.3f, 1.62f, 1.34f), d, MainState, "main", "#5CFF7A", 4, 2));
    }

    /// <summary>What a lamp on the circuit of the generator does when somebody arrives.</summary>
    private string MainState => _plan.Recipe.Works ? "on" : "off";

    /// <summary>A part that is seen only while its lamp burns.</summary>
    private void Glow(string id, Room? room, Vector3 at, Action<MeshBuilder, Vector3> draw, Lamp lamp)
    {
        string name = id + "_glow";
        var (mesh, _) = On(name, room, () => new Part(name, room) { At = at, Lamp = lamp });
        mesh.Shade = (_, _) => 1;
        draw(mesh, at);
    }

    private void Desk(Fixture f)
    {
        var (b, solid) = On(f.Room);
        Vector3 d = Compass.Vector(f.Facing), l = Compass.Vector(f.Facing + 1), o = Geo.Flat(f.Foot.Middle, f.Room.Floor), up = Vector3.UnitY;
        float half = MathF.Max(f.Foot.Width, f.Foot.Length) / 2, deep = 0.4f;
        solid.Box(f.Foot, f.Room.Floor, f.Room.Floor + f.Height);
        Vector3 P(float s, float y, float q) => o + l * s + up * y + d * q;
        b.Box(Vector3.Min(P(-half, 0, -deep), P(half, 0.75f, 0.2f)), Vector3.Max(P(-half, 0, -deep), P(half, 0.75f, 0.2f)), Material.Paint, _wallLow);
        // The top slopes towards whoever sits there, that is away from the window.
        Vector3 a0 = P(-half, 0.95f, -deep), a1 = P(half, 0.95f, -deep), c0 = P(-half, 0.75f, deep), c1 = P(half, 0.75f, deep);
        b.Quad(a0, a1, c1, c0, up, Material.Metal, _dark * 1.6f);
        b.Quad(a0, a1, P(half, 0.7f, -deep), P(-half, 0.7f, -deep), -d, Material.Metal, _steel);
        b.Quad(c0, c1, P(half, 0.7f, deep), P(-half, 0.7f, deep), d, Material.Metal, _steel);
        b.Quad(P(-half, 0.7f, deep), P(half, 0.7f, deep), P(half, 0.7f, 0.2f), P(-half, 0.7f, 0.2f), -up, Material.Metal, _dark);
        foreach (int s in new[] { -1, 1 }) b.Quad(P(s * half, 0.7f, -deep), P(s * half, 0.95f, -deep), P(s * half, 0.75f, deep), P(s * half, 0.7f, deep), l * s, Material.Metal, _steel);
        if (_level > 0) return;
        var rng = Rng.For(_seed, f.Id);
        var n = Geo.Normal(Vector3.Cross(a1 - a0, c0 - a0)); if (n.Y < 0) n = -n;
        var down = Geo.Normal(c0 - a0);
        for (float s = -half + 0.15f; s < half - 0.3f; s += 0.42f)
        {
            Vector3 at = P(s, 0.95f, -deep) + n * 0.004f;
            if (rng.Chance(0.45f)) { b.Quad(at + down * 0.1f, at + down * 0.1f + l * 0.32f, at + down * 0.36f + l * 0.32f, at + down * 0.36f, up, Material.Paint, new(0.02f, 0.05f, 0.045f)); continue; }
            for (int i = 0; i < 4; i++) for (int j = 0; j < 4; j++)
            {
                var k = at + down * (0.12f + j * 0.12f) + l * (0.02f + i * 0.08f);
                var color = rng.Next() switch { < 0.15f => new Vector3(0.6f, 0.05f, 0.03f), < 0.3f => _warning, < 0.45f => new Vector3(0.08f, 0.3f, 0.12f), _ => new Vector3(0.5f, 0.5f, 0.46f) };
                b.Quad(k, k + l * 0.05f, k + l * 0.05f + down * 0.05f, k + down * 0.05f, up, Material.Paint, color);
            }
        }
    }

    private void Bench(Fixture f)
    {
        var (b, solid) = On(f.Room);
        Vector3 d = Compass.Vector(f.Facing), l = Compass.Vector(f.Facing + 1), o = Geo.Flat(f.Foot.Middle, f.Room.Floor), up = Vector3.UnitY;
        float half = (f.Facing % 2 == 0 ? f.Foot.Length : f.Foot.Width) / 2, deep = (f.Facing % 2 == 0 ? f.Foot.Width : f.Foot.Length) / 2;
        bool island = f.Id.StartsWith("island");
        solid.Box(f.Foot, f.Room.Floor, f.Room.Floor + f.Height);
        Vector3 P(float s, float y, float q) => o + l * s + up * y + d * q;
        void Box(float s0, float s1, float y0, float y1, float q0, float q1, Material m, Vector3 c) => b.Box(Vector3.Min(P(s0, y0, q0), P(s1, y1, q1)), Vector3.Max(P(s0, y0, q0), P(s1, y1, q1)), m, c);
        Vector3 white = new(0.55f, 0.57f, 0.55f);
        Box(-half + 0.03f, half - 0.03f, 0.1f, 0.86f, -deep + 0.02f, deep - 0.05f, Material.Paint, white * 0.8f);
        Box(-half, half, 0.86f, 0.92f, -deep, deep, Material.Paint, new(0.05f, 0.055f, 0.06f));
        if (_level == 2) return;
        var rng = Rng.For(_seed, f.Id);
        int doors = (int)MathF.Round(half * 2 / 0.6f);
        for (int i = 0; i < doors; i++)
        {
            float s = -half + (i + 0.5f) * half * 2 / doors;
            foreach (int side in island ? new[] { 1, -1 } : [1])
            {
                float q = side > 0 ? deep - 0.05f : -deep + 0.02f;
                Box(s - 0.26f, s + 0.26f, 0.16f, 0.8f, q, q + 0.02f * side, Material.Paint, white);
                if (_level == 0) Box(s + 0.12f, s + 0.2f, 0.66f, 0.7f, q + 0.02f * side, q + 0.05f * side, Material.Metal, _dark);
            }
        }
        if (!island)
        {
            // A shelf on the wall above, with what nobody cleaned up.
            Box(-half + 0.1f, half - 0.1f, 1.5f, 1.54f, -deep, -deep + 0.32f, Material.Metal, _steel);
            foreach (int s in new[] { -1, 1 }) Box(s * (half - 0.14f) - 0.02f, s * (half - 0.14f) + 0.02f, 0.92f, 1.95f, -deep, -deep + 0.05f, Material.Metal, _steel);
        }
        if (_level > 0) return;
        for (float s = -half + 0.25f; s < half - 0.2f; s += rng.Between(0.16f, 0.5f))
        {
            bool shelf = !island && rng.Chance(0.6f);
            float y = shelf ? 1.54f : 0.92f, q = shelf ? -deep + 0.17f : rng.Between(-deep + 0.45f, deep - 0.15f), h = rng.Between(0.12f, 0.3f), r = rng.Between(0.035f, 0.07f);
            var color = rng.Next() switch { < 0.4f => new Vector3(0.35f, 0.42f, 0.4f), < 0.6f => new Vector3(0.35f, 0.16f, 0.04f), < 0.8f => new Vector3(0.12f, 0.3f, 0.34f), _ => white };
            if (rng.Chance(0.25f)) Box(s - 0.12f, s + 0.12f, y, y + h, q - 0.1f, q + 0.1f, Material.Paint, color * 0.6f);
            else { b.Round(P(s, y, q), P(s, y + h * 0.7f, q), r, r, 9, Material.Paint, color); b.Round(P(s, y + h * 0.7f, q), P(s, y + h, q), r * 0.45f, r * 0.45f, 7, Material.Paint, color); }
        }
    }

    // ---------------------------------------------------------------- lift

    public const float CarHalf = 2.62f, CarHeight = 2.9f;

    /// <summary>The car, with its origin in the middle of its floor. It hangs at the top in the file.</summary>
    private void LiftCar(Climb c)
    {
        var shaft = c.Shaft!;
        float rise = c.Top.Y - c.Bottom.Y;
        var (b, solid) = On(c.Id + "_car", shaft, () => new Part(c.Id + "_car", shaft) { At = c.Top, Move = new(Vector3.UnitY, rise, rise, c.Id) });
        b.Shade = (p, n) => 1 - 0.3f / (1 + p.Y * p.Y * 5);
        float h = CarHalf;
        void Box(Vector3 min, Vector3 max, Material m, Vector3 color, bool hard = true) { b.Box(min, max, m, color); if (hard) solid.Box(min, max); }
        Box(new(-h, -0.22f, -h), new(h, 0, h), Material.Metal, _steel);
        b.Quad(new(-h, 0.006f, -h), new(h, 0.006f, -h), new(h, 0.006f, h), new(-h, 0.006f, h), Vector3.UnitY, Material.Floor, _style["floor"] * 0.8f);
        Box(new(-h, CarHeight, -h), new(h, CarHeight + 0.12f, h), Material.Metal, _dark);
        var open = _plan.Ways.Where(w => w.Kind == WayKind.Landing).Select(w => w.Facing).ToHashSet();
        for (int way = 0; way < 4; way++)
        {
            Vector3 n = Compass.Vector(way), t = Compass.Vector(way + 1);
            void Wall(float s0, float s1, float y0, float y1, float thick, Material m, Vector3 color, bool hard = true) { Vector3 p = n * h + t * s0 + Vector3.UnitY * y0, q = n * (h - thick) + t * s1 + Vector3.UnitY * y1; Box(Vector3.Min(p, q), Vector3.Max(p, q), m, color, hard); }
            if (open.Contains(way))
            {
                // Open where a landing is, with a yellow edge.
                Wall(-h, -1.55f, 0, CarHeight, 0.08f, Material.Panel, _wallLow);
                Wall(1.55f, h, 0, CarHeight, 0.08f, Material.Panel, _wallLow);
                Wall(-1.55f, 1.55f, 2.72f, CarHeight, 0.08f, Material.Metal, _dark);
                Vector3 e = n * (h - 0.2f), k = n * h, s = t * 1.5f, y = Vector3.UnitY * 0.012f;
                b.Quad(e - s + y, e + s + y, k + s + y, k - s + y, Vector3.UnitY, Material.Paint, _warning);
                continue;
            }
            Wall(-h, h, 0, CarHeight, 0.08f, Material.Panel, _wallLow);
            if (_level < 2) { Wall(-h + 0.1f, h - 0.1f, 0.95f, 1.03f, 0.16f, Material.Metal, _steel, false); Wall(-h + 0.1f, h - 0.1f, 0.2f, 0.32f, 0.13f, Material.Paint, _warning, false); }
        }
        if (_level < 2)
        {
            foreach (int x in new[] { -1, 1 }) b.Beam(new(x * 1.1f, CarHeight + 0.2f, -h), new(x * 1.1f, CarHeight + 0.2f, h), 0.16f, 0.2f, Material.Metal, _dark);
            b.Beam(new(-h, -0.32f, 0), new(h, -0.32f, 0), 0.2f, 0.2f, Material.Metal, _dark);
        }
        // The buttons, on the closed wall or beside the door.
        int panelWall = Enumerable.Range(0, 4).First(w => !open.Contains(w));
        Vector3 pn = -Compass.Vector(panelWall), pa = pn * -(h - 0.1f) + Vector3.UnitY * 1.25f, pt = Compass.Vector(panelWall + 1);
        Vector3 b0 = pa - pt * 0.16f - Vector3.UnitY * 0.25f, b1 = pa + pt * 0.16f + Vector3.UnitY * 0.25f + pn * 0.09f;
        b.Box(Vector3.Min(b0, b1), Vector3.Max(b0, b1), Material.Metal, _dark);
        for (int i = 0; i < 2 && _level == 0; i++) b.Round(pa + pn * 0.09f + Vector3.UnitY * (0.1f - i * 0.2f), pa + pn * 0.11f + Vector3.UnitY * (0.1f - i * 0.2f), 0.05f, 0.05f, 10, Material.Paint, i == 0 ? new(0.1f, 0.5f, 0.15f) : new(0.6f, 0.06f, 0.03f));

        // Rails and brackets in the shaft, which the car runs between.
        var (s_, _) = On(shaft);
        int railWay = Enumerable.Range(0, 2).First(w => !open.Contains(w) || !open.Contains(w + 2));
        foreach (int side in new[] { 0, 2 })
        {
            int w = railWay + side;
            if (open.Contains(w)) continue;
            Vector3 n = Compass.Vector(w), t = Compass.Vector(w + 1);
            foreach (float s in new[] { -1.2f, 1.2f })
            {
                Vector3 at = n * 2.7f + t * s;
                for (float y = shaft.Floor - 0.7f; y < shaft.Ceiling - 0.05f; y += 3) s_.Beam(at with { Y = y }, at with { Y = MathF.Min(y + 3, shaft.Ceiling) }, 0.09f, 0.08f, Material.Metal, _steel, n, false);
            }
            if (_level == 0) for (float y = shaft.Floor; y < shaft.Ceiling; y += 2.5f) s_.Beam((n * 2.72f - t * 1.4f) with { Y = y }, (n * 2.72f + t * 1.4f) with { Y = y }, 0.05f, 0.14f, Material.Metal, _dark, ends: false);
        }
    }

    /// <summary>A small box on the wall with a button or a handle.</summary>
    private void ControlBox(Control c)
    {
        var room = _plan.Rooms.First(r => r.Kind != RoomKind.Shaft && c.At.Y > r.Floor && c.At.Y < r.Ceiling && r.Holds(new Vector2(c.At.X, c.At.Z) + Compass.Flat(c.Facing) * 0.3f));
        var (b, _) = On(room);
        Vector3 n = Compass.Vector(c.Facing), t = Compass.Vector(c.Facing + 1), p = c.At - t * 0.13f - Vector3.UnitY * 0.2f, q = c.At + t * 0.13f + Vector3.UnitY * 0.2f + n * 0.09f;
        b.Box(Vector3.Min(p, q), Vector3.Max(p, q), Material.Paint, _warning);
        if (_level == 2) return;
        if (c.Kind == "button") b.Round(c.At + n * 0.09f, c.At + n * 0.12f, 0.055f, 0.055f, 10, Material.Paint, new(0.65f, 0.05f, 0.03f));
        else b.Beam(c.At + n * 0.13f - t * 0.02f - Vector3.UnitY * 0.12f, c.At + n * 0.16f + Vector3.UnitY * 0.14f, 0.05f, 0.05f, Material.Paint, new(0.65f, 0.05f, 0.03f));
    }
}
