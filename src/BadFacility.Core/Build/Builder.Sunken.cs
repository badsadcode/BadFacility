using System.Numerics;

namespace BadFacility.Core;

/// <summary>
/// The inside of a station on the sea bed: raw concrete that still shows the boards it was poured in, ceilings on beams, pressure doors on
/// hinges, the pool of the boat, hatches, hiding places and pumps. Stairs, the tank and ordinary doors are the same as underground.
/// </summary>
public sealed partial class Builder
{
    /// <summary>The walls of a brutalist building: pilasters of concrete instead of ribs of steel.</summary>
    private static Style Poured(Style s) => s with { Wall = s.Wall with { RibWidth = 0.5f, RibDepth = 0.12f, SkirtingHeight = 0.14f, TopRail = 0.12f } };

    /// <summary>Concrete everywhere. Where people lived, worked at desks or did research, the lower part is clad.</summary>
    private (Material, Vector3) Concrete(Room r, float y, float dado, float line, Vector3 stripe)
    {
        if (y >= dado && y < line) return (Material.Paint, stripe);
        if (y > line || r.Kind == RoomKind.Corridor || r.Span > 1) return (Material.Boards, _wallHigh * (y < dado ? 0.56f : 0.66f));
        return r.Department switch
        {
            "living" or "command" => (Material.Panel, Vector3.Lerp(new(0.20f, 0.105f, 0.05f), stripe, 0.15f)), // the brown of old wood
            "research" => (Material.Panel, new(0.52f, 0.55f, 0.52f)),
            _ => (Material.Boards, _wallHigh * 0.56f),
        };
    }

    /// <summary>What lies below the water line is dark and a little green, and stays so when the water is gone.</summary>
    private static (Material, Vector3) Soaked((Material Material, Vector3 Color) face, float? water, float y) => water > y ? (face.Material, Vector3.Lerp(face.Color * 0.55f, new(0.05f, 0.075f, 0.045f), 0.35f)) : face;

    /// <summary>Hiding places and open pressure doors, which nothing on the walls may run into.</summary>
    private bool Taken(Room r, Area a) => _plan.Sea is { } sea && (sea.Hides.Any(h => h.Room == r && h.Foot.Touches(a)) || _plan.WaysOf(r).Any(w => w.Heavy && w.Swing == w.Into(r) && Sea.OpenLeaf(w).Touches(a)));

    /// <summary>The holes in the floor and in the ceiling of a room: the pool, and the hatches of ladders.</summary>
    private (List<Area> Floor, List<Area> Ceiling) HolesOf(Room r)
    {
        if (_plan.Sea is null) return ([], []);
        var above = _plan.Climbs.Where(c => c.From == r).Select(c => c.Id + "_hatch").ToHashSet();
        return ([.. _plan.Fixtures.Where(f => f.Room == r && f.Kind is "pool" or "hatch").Select(f => f.Foot)], [.. _plan.Fixtures.Where(f => above.Contains(f.Id)).Select(f => f.Foot)]);
    }

    /// <summary>What is left of a rectangle outside of some others, as rectangles.</summary>
    private static List<Area> Without(Area all, List<Area> cuts)
    {
        var left = new List<Area> { all };
        foreach (var c in cuts)
            left = [.. left.SelectMany(a =>
            {
                if (!a.Touches(c)) return new[] { a };
                float x0 = MathF.Max(a.X0, c.X0), x1 = MathF.Min(a.X1, c.X1);
                return new[] { a with { X1 = x0 }, a with { X0 = x1 }, new(x0, a.Z0, x1, MathF.Max(a.Z0, c.Z0)), new(x0, MathF.Min(a.Z1, c.Z1), x1, a.Z1) }.Where(p => p.Width > 1e-3f && p.Length > 1e-3f);
            })];
        return left;
    }

    /// <summary>A plain rectangle, which has beams under its ceiling. They run across the shorter side.</summary>
    private static bool Beamed(Room r) => r.Kind == RoomKind.Room && r.Cells.Count == r.Bounds.Width * r.Bounds.Length;
    /// <summary>Lamps hang in every third gap between the beams.</summary>
    private int LampRows(Room r) => Math.Max(1, (int)MathF.Round(MathF.Max(r.Bounds.Metres.Width, r.Bounds.Metres.Length) / (r.Height > 6 ? _style.Lamps.Spacing * 1.5f : _style.Lamps.Spacing)));

    private void CeilingBeams(Room r, MeshBuilder b, List<Area> holes)
    {
        if (_level == 2 || !Beamed(r)) return;
        var m = r.Bounds.Metres;
        bool x = r.Bounds.Width >= r.Bounds.Length, high = r.Height > 6;
        float long_ = x ? m.Width : m.Length, deep = high ? 0.7f : 0.28f, half = high ? 0.17f : 0.09f;
        int parts = LampRows(r) * 3;
        for (int i = 1; i < parts; i++)
        {
            float s = (x ? m.X0 : m.Z0) + long_ * i / parts;
            // None across a hatch: somebody has to climb through it.
            foreach (var a in Without(x ? new(s - half, m.Z0, s + half, m.Z1) : new(m.X0, s - half, m.X1, s + half), [.. holes.Select(h => h.Grow(0.12f))]))
                b.Box(a, r.Ceiling - deep, r.Ceiling, Material.Boards, _wallHigh * 0.8f, (1, 1));
        }
    }

    private void SunkenThings()
    {
        foreach (var f in _plan.Fixtures)
            switch (f.Kind)
            {
                case "stairs": Flight(f); break;
                case "slab": Slab(f); break;
                case "pillar": Pillar(f); break;
                case "tank": Tank(f); break;
                case "generator": SmallGenerator(f); break;
                case "screen": Screen(f); break;
                case "pool": PoolWalls(f); break;
                case "hatch": Hatch(f); break;
                case "desk": Desk(f); break;
                case "bench": Bench(f); break;
                case "server": Server(f); break;
                case "cell": CellOf(f); break;
                case "bunk": Bunk(f); break;
                case "vessel": Vessel(f); break;
            }
        foreach (var c in _plan.Climbs) Ladder(c);
        foreach (var h in _plan.Sea!.Hides) HideOf(h);
        foreach (var c in _plan.Controls) if (c.Kind == "pump") PumpPanel(c); else if (c.Kind != "switch") ControlBox(c);
    }

    // ---------------------------------------------------------------- pressure doors

    /// <summary>
    /// One thick leaf of steel on a hinge, with a wheel on both sides. It lies on the frame, not in it, so that the water presses it shut
    /// from one side at least. The part is made as it stands; the axis is the hinge.
    /// </summary>
    private void HeavyLeaf(Way w)
    {
        Vector3 up = Vector3.UnitY, swing = Compass.Vector(w.Swing), span = Compass.Vector(w.Facing + 1) * -w.Hinge;
        bool open = w.State == "open";
        // Turning right-handed about +Y takes +Z to +X.
        var axis = Vector3.Dot(Vector3.Cross(up, span), swing) > 0 ? up : -up;
        const float quarter = Geo.Pi / 2;
        var room = w.Swing == w.Into(w.A) ? w.A : w.B!;
        Vector3 at = Geo.Flat(w.At, w.Bottom) - span * (w.Width / 2 + Sea.LeafOver) + swing * Sea.LeafOff;
        string name = w.Id + "_leaf";
        var (b, solid) = On(name, room, () => new Part(name, room) { Other = w.Other(room), At = at, Move = new(axis, quarter, open ? quarter : 0, w.Id, true) });
        b.Shade = (p, _) => 1 - 0.3f / (1 + p.Y * p.Y * 6);
        // U runs along the leaf and N is its thickness, for the door as it stands.
        Vector3 u = open ? swing : span, n = open ? -span : swing;
        float wide = w.Width + 2 * Sea.LeafOver, high = w.Height + Sea.LeafOver, thick = Sea.LeafThick;
        Vector3 P(float s, float y, float d) => u * s + up * y + n * d;
        void Box(float s0, float s1, float y0, float y1, float d0, float d1, Material m, Vector3 c) => b.Box(Vector3.Min(P(s0, y0, d0), P(s1, y1, d1)), Vector3.Max(P(s0, y0, d0), P(s1, y1, d1)), m, c);
        var paint = w.Circuit is not null ? _warning * 0.8f : w.Kind == WayKind.Entrance ? Geo.Linear(_plan.Recipe.OwnerColor) * 0.8f : new Vector3(0.20f, 0.25f, 0.23f);
        Box(0.02f, wide, 0.02f, high, 0, thick, Material.Paint, paint);
        solid.Box(Vector3.Min(P(0.02f, 0.02f, 0), P(wide, high, thick)), Vector3.Max(P(0.02f, 0.02f, 0), P(wide, high, thick)));
        if (_level == 2) return;
        // A raised rim and two ribs across, on the side that swings out; on the other side they would hit the frame.
        foreach (var (s0, s1, y0, y1) in new[] { (0.02f, wide, 0.02f, 0.14f), (0.02f, wide, high - 0.12f, high), (0.02f, 0.14f, 0.14f, high - 0.12f), (wide - 0.12f, wide, 0.14f, high - 0.12f), (0.14f, wide - 0.12f, 0.62f, 0.72f), (0.14f, wide - 0.12f, 1.78f, 1.88f) })
            Box(s0, s1, y0, y1, thick, thick + 0.04f, Material.Metal, _dark * 1.3f);
        // The hinge.
        foreach (float y in new[] { 0.45f, high - 0.45f }) { b.Round(P(0, y - 0.16f, thick / 2), P(0, y + 0.16f, thick / 2), 0.07f, 0.07f, 12, Material.Metal, _steel); Box(0, 0.55f, y - 0.06f, y + 0.06f, thick, thick + 0.055f, Material.Metal, _steel); }
        foreach (var (d, side) in new[] { (thick + 0.04f, 1), (0f, -1) })
        {
            // The wheel, on a hub, turns six times before the door lets go.
            Vector3 hub = P(wide / 2, 1.25f, d + side * 0.07f);
            b.Round(P(wide / 2, 1.25f, d), P(wide / 2, 1.25f, d + side * 0.09f), 0.06f, 0.05f, 12, Material.Metal, _steel);
            const float r = 0.26f;
            int pieces = _level == 0 ? 16 : 8;
            Vector3 On_(int i, int of) => hub + (u * Geo.Cos(i * 2 * Geo.Pi / of) + up * Geo.Sin(i * 2 * Geo.Pi / of)) * r;
            for (int i = 0; i < pieces; i++) b.Beam(On_(i, pieces), On_(i + 1, pieces), 0.035f, 0.035f, Material.Paint, new(0.55f, 0.05f, 0.03f), n, false);
            for (int i = 0; i < 4; i++) b.Beam(hub, On_(i, 4), 0.03f, 0.03f, Material.Paint, new(0.55f, 0.05f, 0.03f), n, false);
        }
        if (_level > 0) return;
        // Bolts that reach behind the frame, and a small thick window.
        foreach (float y in new[] { 0.35f, 1.25f, 2.15f }) b.Beam(P(wide - 0.5f, y, thick + 0.05f), P(wide + 0.03f, y, thick + 0.05f), 0.06f, 0.04f, Material.Metal, _steel, n);
        b.Round(P(wide / 2, 2.15f, thick), P(wide / 2, 2.15f, thick + 0.05f), 0.17f, 0.15f, 16, Material.Metal, _steel);
        b.Round(P(wide / 2, 2.15f, thick + 0.05f), P(wide / 2, 2.15f, thick + 0.056f), 0.11f, 0.11f, 16, Material.Paint, new(0.01f, 0.02f, 0.025f));
    }

    // ---------------------------------------------------------------- holes in the floor

    /// <summary>The rim of the pool and its walls, down through the floor. Below them is the sea. There is no water in the model; the data say where it stands.</summary>
    private void PoolWalls(Fixture f)
    {
        var (b, solid) = On(f.Room);
        float top = f.Room.Floor, low = top - (Sea.FloorToFloor - Sea.RoomHeight) - 0.3f;
        Ring(b, solid, f.Foot, low, top, Material.Boards, _wallHigh * 0.45f);
        foreach (var a in Without(f.Foot.Grow(0.35f), [f.Foot]))
        {
            b.Box(a, top, top + 0.1f, Material.Metal, _steel, (1, -1));
            solid.Box(a, top, top + 0.1f);
        }
        if (_level == 2) return;
        foreach (var a in Without(f.Foot.Grow(0.6f), [f.Foot.Grow(0.35f)])) b.Quad(new(a.X0, top + 0.012f, a.Z0), new(a.X1, top + 0.012f, a.Z0), new(a.X1, top + 0.012f, a.Z1), new(a.X0, top + 0.012f, a.Z1), Vector3.UnitY, Material.Paint, _warning * 0.8f);
        // Bollards for the lines of the boat, rungs for whoever fell in.
        var m = f.Foot;
        foreach (float x in new[] { m.X0 - 0.18f, m.X1 + 0.18f }) foreach (float z in new[] { m.Z0 + 0.6f, m.Z1 - 0.6f })
        {
            b.Round(new(x, top + 0.1f, z), new(x, top + 0.42f, z), 0.1f, 0.1f, 12, Material.Metal, _dark);
            b.Round(new(x, top + 0.42f, z), new(x, top + 0.5f, z), 0.15f, 0.13f, 12, Material.Metal, _dark);
            solid.Box(Area.Around(new(x, z), 0.28f, 0.28f), top, top + 0.5f);
        }
        if (_level == 0) foreach (int s in new[] { -1, 1 }) for (float y = low + 0.15f; y < top; y += 0.3f) { float x = s < 0 ? m.X0 + 0.07f : m.X1 - 0.07f; b.Beam(new(x, y, m.Middle.Y - 0.25f), new(x, y, m.Middle.Y + 0.25f), 0.035f, 0.035f, Material.Metal, _steel, ends: false); }
    }

    /// <summary>Four walls that look inwards.</summary>
    private static void Ring(MeshBuilder b, Solid solid, Area a, float low, float top, Material m, Vector3 color)
    {
        foreach (var (p, q, n) in new[] { (new Vector2(a.X0, a.Z0), new Vector2(a.X1, a.Z0), Vector3.UnitZ), (new(a.X1, a.Z0), new(a.X1, a.Z1), -Vector3.UnitX), (new(a.X1, a.Z1), new(a.X0, a.Z1), -Vector3.UnitZ), (new(a.X0, a.Z1), new(a.X0, a.Z0), Vector3.UnitX) })
        {
            b.Quad(Geo.Flat(p, low), Geo.Flat(q, low), Geo.Flat(q, top), Geo.Flat(p, top), n, m, color * 0.6f, color * 0.6f, color, color);
            solid.Quad(Geo.Flat(p, low), Geo.Flat(q, low), Geo.Flat(q, top), Geo.Flat(p, top), n);
        }
    }

    /// <summary>A hatch in the floor: a way down through the thickness of the concrete, a rail on two sides and the open lid behind whoever climbs.</summary>
    private void Hatch(Fixture f)
    {
        var (b, solid) = On(f.Room);
        var climb = _plan.Climbs.First(c => f.Id == c.Id + "_hatch");
        float top = f.Room.Floor;
        Ring(b, solid, f.Foot, climb.From.Ceiling, top, Material.Boards, _wallHigh * 0.6f);
        Vector3 ahead = Compass.Vector(f.Facing), side = Compass.Vector(f.Facing + 1), o = Geo.Flat(f.Foot.Middle, top), up = Vector3.UnitY;
        float deep = (f.Facing % 2 == 0 ? f.Foot.Width : f.Foot.Length) / 2, half = (f.Facing % 2 == 0 ? f.Foot.Length : f.Foot.Width) / 2;
        void Box(Vector3 p, Vector3 q, Material m, Vector3 c, bool hard) { Vector3 min = Vector3.Min(p, q), max = Vector3.Max(p, q); b.Box(min, max, m, c); if (hard) solid.Box(min, max); }
        // The lid stands upright on its hinge.
        Box(o - ahead * (deep + 0.02f) - side * half, o - ahead * (deep + 0.10f) + side * half + up * (2 * deep), Material.Paint, new(0.20f, 0.25f, 0.23f), true);
        foreach (int s in new[] { -1, 1 }) Rail(b, solid, o - ahead * deep + side * (s * (half + 0.06f)), o + ahead * deep + side * (s * (half + 0.06f)));
        if (_level == 2) return;
        foreach (var a in Without(f.Foot.Grow(0.1f), [f.Foot])) b.Quad(new(a.X0, top + 0.012f, a.Z0), new(a.X1, top + 0.012f, a.Z0), new(a.X1, top + 0.012f, a.Z1), new(a.X0, top + 0.012f, a.Z1), up, Material.Paint, _warning);
        foreach (int s in new[] { -1, 1 }) b.Round(o - ahead * (deep + 0.02f) + side * (s * (half - 0.15f) - 0.08f) + up * 0.05f, o - ahead * (deep + 0.02f) + side * (s * (half - 0.15f) + 0.08f) + up * 0.05f, 0.05f, 0.05f, 10, Material.Metal, _steel);
        b.Round(o - ahead * (deep + 0.02f) + up * deep, o - ahead * (deep - 0.04f) + up * deep, 0.16f, 0.16f, 14, Material.Metal, _dark);
    }

    // ---------------------------------------------------------------- what stands in the rooms

    /// <summary>A wall of concrete that stands alone, so that nobody sees from one end of the station to the other.</summary>
    private void Screen(Fixture f)
    {
        var (b, solid) = On(f.Room);
        float floor = f.Room.Floor, top = floor + f.Height;
        solid.Box(f.Foot, floor, top);
        b.Box(f.Foot, floor + 0.14f, top, Material.Boards, _wallHigh * 0.92f, (1, -1));
        b.Box(f.Foot.Grow(-0.05f), floor, floor + 0.14f, Material.Metal, _dark, (1, -1), (1, 1));
        if (_level < 2) b.Box(f.Foot.Grow(0.012f), floor + _style.Wall.Dado, floor + _style.Wall.Dado + _style.Wall.Stripe, Material.Paint, ColorOf(f.Room));
    }

    /// <summary>A diesel in a frame, no longer than a car. Its panel looks towards Facing.</summary>
    private void SmallGenerator(Fixture f)
    {
        var (b, solid) = On(f.Room);
        Vector3 d = Compass.Vector(f.Facing), l = Compass.Vector(f.Facing + 1), o = Geo.Flat(f.Foot.Middle, f.Room.Floor), up = Vector3.UnitY;
        Vector3 P(float s, float y, float q) => o + l * s + up * y + d * q;
        void Box(float s0, float s1, float y0, float y1, float q0, float q1, Material m, Vector3 c) => b.Box(Vector3.Min(P(s0, y0, q0), P(s1, y1, q1)), Vector3.Max(P(s0, y0, q0), P(s1, y1, q1)), m, c);
        solid.Box(f.Foot, f.Room.Floor, f.Room.Floor + f.Height);
        var body = Geo.Linear(_plan.Recipe.OwnerColor);
        Box(-1.5f, 1.5f, 0, 0.18f, -0.7f, 0.7f, Material.Concrete, _wallHigh * 0.7f);
        Box(-1.45f, 1.45f, 0.18f, 0.34f, -0.6f, 0.6f, Material.Metal, _dark);
        Box(-1.0f, 0.35f, 0.34f, 1.45f, -0.45f, 0.45f, Material.Paint, body);
        Box(-0.95f, 0.3f, 1.45f, 1.75f, -0.28f, 0.28f, Material.Metal, _steel);
        b.Round(P(0.35f, 0.95f, 0), P(1.3f, 0.95f, 0), 0.5f, 0.5f, 18, Material.Paint, body * 0.85f);
        b.Round(P(1.3f, 0.95f, 0), P(1.42f, 0.95f, 0), 0.5f, 0.3f, 18, Material.Metal, _dark);
        Box(-1.42f, -1.12f, 0.34f, 1.7f, -0.6f, 0.6f, Material.Metal, _dark);
        // The frame around it, and the exhaust up into the ceiling.
        foreach (int s in new[] { -1, 1 }) foreach (int q in new[] { -1, 1 }) { b.Beam(P(s * 1.45f, 0.18f, q * 0.64f), P(s * 1.45f, 2.3f, q * 0.64f), 0.07f, 0.07f, Material.Paint, _warning * 0.8f, d, false); if (s > 0) b.Beam(P(-1.48f, 2.3f, q * 0.64f), P(1.48f, 2.3f, q * 0.64f), 0.07f, 0.07f, Material.Paint, _warning * 0.8f); }
        foreach (int s in new[] { -1, 1 }) b.Beam(P(s * 1.45f, 2.3f, -0.64f), P(s * 1.45f, 2.3f, 0.64f), 0.07f, 0.07f, Material.Paint, _warning * 0.8f);
        b.Pipe([P(-0.3f, 1.7f, -0.1f), P(-0.3f, 2.1f, -0.1f), P(-0.3f, 2.1f, -0.45f), P(-0.3f, f.Room.Height, -0.45f)], 0.1f, Material.Metal, _rust, 10);
        if (_level == 0)
        {
            for (int i = 0; i < 8; i++) Box(-1.45f, -1.41f, 0.5f + i * 0.15f, 0.56f + i * 0.15f, -0.52f, 0.52f, Material.Metal, _steel);
            for (int i = 0; i < 4; i++) { float s = -0.85f + i * 0.3f; Box(s, s + 0.2f, 1.75f, 1.86f, -0.2f, 0.2f, Material.Paint, body); b.Pipe([P(s + 0.1f, 1.3f, -0.45f), P(s + 0.1f, 1.3f, -0.56f), P(s + 0.1f, 1.68f, -0.56f)], 0.04f, Material.Metal, _rust, 7); }
            foreach (float s in new[] { 0.5f, 0.8f, 1.1f }) b.Round(P(s, 0.95f, 0), P(s + 0.05f, 0.95f, 0), 0.53f, 0.53f, 18, Material.Metal, _dark);
        }
        // The panel with its lever, right where the plan has the switch.
        Box(-0.45f, 0.45f, 0.85f, 1.75f, 0.46f, 0.64f, Material.Metal, _steel);
        if (_level < 2)
        {
            Box(-0.38f, 0.38f, 1.0f, 1.66f, 0.64f, 0.655f, Material.Metal, _dark);
            Box(-0.04f, 0.04f, 1.14f, 1.44f, 0.655f, 0.74f, Material.Paint, new(0.7f, 0.05f, 0.03f));
            for (int i = 0; i < 2; i++) b.Round(P(-0.26f + i * 0.52f, 1.5f, 0.655f), P(-0.26f + i * 0.52f, 1.5f, 0.675f), 0.07f, 0.07f, 12, Material.Paint, new(0.75f, 0.75f, 0.7f));
            for (int i = 0; i < 3; i++) Box(-0.32f + i * 0.09f, -0.26f + i * 0.09f, 1.12f, 1.18f, 0.655f, 0.68f, Material.Paint, i == 1 ? _warning : _dark * 2);
        }
        var lamp = P(0.26f, 1.2f, 0.68f);
        Glow("generator_1_light", f.Room, lamp, (g, at) => g.Box(Vector3.Min(P(0.22f, 1.16f, 0.655f), P(0.30f, 1.24f, 0.685f)) - at, Vector3.Max(P(0.22f, 1.16f, 0.655f), P(0.30f, 1.24f, 0.685f)) - at, Material.Glow, new(0.3f, 1, 0.4f)),
            new("generator_1_light", f.Room, lamp, d, MainState, "main", "#5CFF7A", 4, 2));
    }

    /// <summary>A locker of steel with two doors, or a niche between two slabs of concrete. Both are open at the front, so one can step in.</summary>
    private void HideOf(Hide h)
    {
        var (b, solid) = On(h.Room);
        Vector3 d = Compass.Vector(h.Facing), l = Compass.Vector(h.Facing + 1), o = Geo.Flat(h.At, h.Room.Floor), up = Vector3.UnitY;
        void Box(float s0, float s1, float y0, float y1, float q0, float q1, Material m, Vector3 c, bool hard = true)
        {
            Vector3 p = o + l * s0 + up * y0 + d * q0, q = o + l * s1 + up * y1 + d * q1, min = Vector3.Min(p, q), max = Vector3.Max(p, q);
            b.Box(min, max, m, c);
            if (hard) solid.Box(min, max);
        }
        if (h.Kind == "niche")
        {
            const float side = 0.16f, high = 2.5f;
            foreach (int s in new[] { -1, 1 }) Box(s * 0.9f - (s > 0 ? side : 0), s * 0.9f + (s < 0 ? side : 0), 0, high, 0, 0.7f, Material.Boards, _wallHigh * 0.9f);
            Box(-0.9f + side, 0.9f - side, 2.1f, high, 0, 0.7f, Material.Boards, _wallHigh * 0.8f);
            if (_level < 2) Box(-0.9f + side, 0.9f - side, 0.42f, 0.47f, 0, 0.3f, Material.Metal, _steel, false); // a narrow seat
            return;
        }
        var paint = ColorOf(h.Room) * 0.45f + new Vector3(0.06f);
        const float wide = 0.5f, tall = 2.1f, sheet = 0.03f;
        Box(-wide, -wide + sheet, 0, tall, 0, 0.68f, Material.Paint, paint);
        Box(wide - sheet, wide, 0, tall, 0, 0.68f, Material.Paint, paint);
        Box(-wide, wide, tall, tall + 0.08f, 0, 0.7f, Material.Paint, paint);
        Box(-wide + sheet, wide - sheet, 0, tall, 0, sheet, Material.Paint, paint * 0.6f, false);
        if (_level < 2) { Box(-wide + sheet, wide - sheet, 1.82f, 1.85f, 0, 0.35f, Material.Metal, _steel, false); b.Round(o + up * 1.74f + d * 0.3f - l * (wide - sheet), o + up * 1.74f + d * 0.3f + l * (wide - sheet), 0.015f, 0.015f, 8, Material.Metal, _steel); }
        // The doors are parts of their own, so that whoever hides can pull them shut. They have no solid.
        for (int i = 0; i < 2; i++)
        {
            int s = i == 0 ? -1 : 1;
            var at = o + l * (s * wide) + d * 0.68f;
            const float angle = 1.9f;
            var axis = Vector3.Dot(Vector3.Cross(up, -l * s), d) > 0 ? up : -up;
            string name = $"{h.Id}_door_{(char)('a' + i)}";
            var (leaf, _) = On(name, h.Room, () => new Part(name, h.Room) { At = at, Move = new(axis, angle, angle, h.Id, true) });
            leaf.Shade = (p, _) => 1 - 0.3f / (1 + p.Y * p.Y * 6);
            Vector3 u = Part.Turned(-l * s, axis.Y * angle), n = Part.Turned(d, axis.Y * angle);
            leaf.Beam(up * (tall / 2) + n * 0.01f, u * (wide - 0.005f) + up * (tall / 2) + n * 0.01f, 0.02f, tall - 0.04f, Material.Paint, paint);
            if (_level > 0) continue;
            for (int k = 0; k < 5; k++) leaf.Beam(u * 0.1f + up * (1.5f + k * 0.07f) + n * 0.022f, u * 0.4f + up * (1.5f + k * 0.07f) + n * 0.022f, 0.006f, 0.02f, Material.Paint, paint * 0.15f);
            leaf.Beam(u * 0.43f + up * 1.0f + n * 0.03f, u * 0.43f + up * 1.16f + n * 0.03f, 0.03f, 0.03f, Material.Metal, _steel, n);
        }
    }

    /// <summary>The panel of a pump: a cabinet with a big button, its pipe, and the number of the building it empties.</summary>
    private void PumpPanel(Control c)
    {
        var room = _plan.Rooms.First(r => c.At.Y > r.Floor && c.At.Y < r.Ceiling && r.Holds(new Vector2(c.At.X, c.At.Z) + Compass.Flat(c.Facing) * 0.3f));
        var (b, solid) = On(room);
        Vector3 n = Compass.Vector(c.Facing), t = Compass.Vector(c.Facing + 1), up = Vector3.UnitY;
        Vector3 P(float s, float y, float d) => c.At + t * s + up * y + n * d;
        void Box(float s0, float s1, float y0, float y1, float d0, float d1, Material m, Vector3 color, bool hard = false)
        {
            Vector3 min = Vector3.Min(P(s0, y0, d0), P(s1, y1, d1)), max = Vector3.Max(P(s0, y0, d0), P(s1, y1, d1));
            b.Box(min, max, m, color);
            if (hard) solid.Box(min, max);
        }
        float floor = room.Floor - c.At.Y;
        Box(-0.34f, 0.34f, -0.45f, 0.5f, 0, 0.2f, Material.Paint, new(0.07f, 0.16f, 0.24f), true);
        foreach (float s in new[] { -0.2f, 0.2f }) b.Pipe([P(s, floor, 0.11f), P(s, -0.45f, 0.11f)], 0.055f, Material.Metal, _style["pipe"], 9);
        b.Pipe([P(0, 0.5f, 0.11f), P(0, room.Ceiling - c.At.Y, 0.11f)], 0.055f, Material.Metal, _style["pipe"], 9);
        if (_level == 2) return;
        Box(-0.28f, 0.28f, 0.14f, 0.42f, 0.2f, 0.21f, Material.Metal, _dark);
        b.Round(P(0, -0.08f, 0.2f), P(0, -0.08f, 0.25f), 0.1f, 0.09f, 16, Material.Paint, new(0.6f, 0.05f, 0.03f));
        b.Round(P(0, -0.08f, 0.2f), P(0, -0.08f, 0.212f), 0.14f, 0.14f, 16, Material.Paint, _warning);
        if (_level == 0)
        {
            string number = c.Works.Split('_')[^1].ToUpperInvariant();
            float wide = Letters.Width(number, 0.17f);
            // Seen from the front, left is where right is for the wall.
            var right = Vector3.Cross(up, n);
            Letters.Write(b, number, P(0, 0.2f, 0.213f) - right * (wide / 2), n, 0.17f, new(0.7f, 0.68f, 0.6f));
            foreach (float s in new[] { -0.2f, 0.2f }) b.Round(P(s, -0.3f, 0.2f), P(s, -0.3f, 0.22f), 0.06f, 0.06f, 12, Material.Paint, new(0.75f, 0.75f, 0.7f));
        }
        var lamp = P(0, 0.56f, 0.12f);
        Glow(c.Id + "_light", room, lamp, (g, _) => g.Round(-up * 0.04f, up * 0.05f, 0.05f, 0.04f, 10, Material.Glow, new(0.15f, 0.6f, 1)), new(c.Id + "_light", room, lamp, n, MainState, "main", "#3FA0FF", 8, 4));
    }

    /// <summary>Two beds above each other in a frame of steel, with a curtain of concrete at the head.</summary>
    private void Bunk(Fixture f)
    {
        var (b, solid) = On(f.Room);
        solid.Box(f.Foot, f.Room.Floor, f.Room.Floor + f.Height);
        Vector3 d = Compass.Vector(f.Facing), l = Compass.Vector(f.Facing + 1), o = Geo.Flat(f.Foot.Middle, f.Room.Floor), up = Vector3.UnitY;
        float half = (f.Facing % 2 == 0 ? f.Foot.Length : f.Foot.Width) / 2, deep = (f.Facing % 2 == 0 ? f.Foot.Width : f.Foot.Length) / 2;
        void Box(float s0, float s1, float y0, float y1, float q0, float q1, Material m, Vector3 c) { Vector3 p = o + l * s0 + up * y0 + d * q0, q = o + l * s1 + up * y1 + d * q1; b.Box(Vector3.Min(p, q), Vector3.Max(p, q), m, c); }
        var rng = Rng.For(_seed, f.Id);
        Box(-half, -half + 0.14f, 0, f.Height, -deep, deep, Material.Boards, _wallHigh * 0.85f);
        Box(half - 0.14f, half, 0, f.Height, -deep, deep, Material.Boards, _wallHigh * 0.85f);
        for (int i = 0; i < 2; i++)
        {
            float y = 0.32f + i * 1.05f;
            Box(-half + 0.14f, half - 0.14f, y, y + 0.12f, -deep, deep, Material.Metal, _dark);
            Box(-half + 0.16f, half - 0.16f, y + 0.12f, y + 0.26f, -deep + 0.04f, deep - 0.06f, Material.Paint, new(0.34f, 0.33f, 0.28f));
            if (_level == 2) continue;
            var blanket = rng.Next() < 0.5f ? new Vector3(0.10f, 0.13f, 0.12f) : new Vector3(0.16f, 0.07f, 0.05f);
            Box(-half + 0.55f, half - 0.15f, y + 0.25f, y + 0.30f, -deep + 0.03f, deep - 0.04f, Material.Paint, blanket);
            Box(-half + 0.2f, -half + 0.5f, y + 0.26f, y + 0.36f, -deep + 0.14f, deep - 0.16f, Material.Paint, new(0.5f, 0.49f, 0.44f));
        }
        if (_level < 2) foreach (float s in new[] { half - 0.55f, half - 0.25f }) b.Beam(o + l * s + d * (deep + 0.02f) + up * 0.1f, o + l * s + d * (deep + 0.02f) + up * 1.6f, 0.03f, 0.03f, Material.Metal, _steel, d, false);
        if (_level == 0) for (float y = 0.35f; y < 1.6f; y += 0.28f) b.Beam(o + l * (half - 0.55f) + d * (deep + 0.02f) + up * y, o + l * (half - 0.25f) + d * (deep + 0.02f) + up * y, 0.025f, 0.025f, Material.Metal, _steel, ends: false);
    }

    /// <summary>A standing tank of steel with pipes up into the ceiling: ballast, filters, whatever keeps the station alive.</summary>
    private void Vessel(Fixture f)
    {
        var (b, solid) = On(f.Room);
        float r = f.Foot.Width / 2, floor = f.Room.Floor;
        Vector3 o = Geo.Flat(f.Foot.Middle, floor), up = Vector3.UnitY, d = Compass.Vector(f.Facing), l = Compass.Vector(f.Facing + 1);
        solid.Box(f.Foot, floor, floor + f.Height);
        var paint = Rng.For(_seed, f.Id).Next() < 0.5f ? new Vector3(0.24f, 0.28f, 0.26f) : ColorOf(f.Room) * 0.55f;
        b.Round(o, o + up * 0.15f, r, r, 20, Material.Concrete, _wallHigh * 0.7f);
        b.Round(o + up * 0.15f, o + up * (f.Height - 0.3f), r * 0.92f, r * 0.92f, 20, Material.Paint, paint, false);
        b.Round(o + up * (f.Height - 0.3f), o + up * f.Height, r * 0.92f, r * 0.45f, 20, Material.Paint, paint);
        b.Pipe([o + up * (f.Height - 0.05f), o + up * f.Room.Height], 0.09f, Material.Metal, _style["pipe"], 10);
        if (_level == 2) return;
        foreach (float y in new[] { 0.5f, f.Height * 0.55f }) b.Round(o + up * y, o + up * (y + 0.07f), r * 0.95f, r * 0.95f, 20, Material.Metal, _dark);
        b.Round(o + d * (r * 0.85f) + up * 1.1f, o + d * r + up * 1.1f, 0.24f, 0.24f, 14, Material.Metal, _steel);
        if (_level == 0) { b.Round(o + d * (r * 0.9f) + up * 1.6f, o + d * (r * 0.98f) + up * 1.6f, 0.09f, 0.09f, 12, Material.Paint, new(0.75f, 0.75f, 0.7f)); b.Pipe([o + l * (r * 0.5f) + d * (r * 0.9f) + up * 0.35f, o + l * (r * 0.5f) + d * r + up * 0.35f, o + l * (r * 0.5f) + d * r], 0.04f, Material.Metal, _style["pipe"], 8); }
    }
}
