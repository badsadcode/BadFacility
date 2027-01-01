using System.Numerics;

namespace BadFacility.Core;

/// <summary>What stands in the big halls below: the balcony of a round hall, the machine in its middle, turbines, server racks and cells.</summary>
public sealed partial class Builder
{
    /// <summary>A round thing that one bumps into. Its sides are flat pieces, few enough for a physics engine.</summary>
    private static void Drum(Solid solid, Vector3 middle, float radius, float bottom, float top, int sides = 16)
    {
        Vector3 At(int i, float y) => (middle + new Vector3(Geo.Cos(i * 2 * Geo.Pi / sides), 0, Geo.Sin(i * 2 * Geo.Pi / sides)) * radius) with { Y = y };
        Vector3 low = middle with { Y = bottom }, high = middle with { Y = top };
        for (int i = 0; i < sides; i++)
        {
            Vector3 a = At(i, bottom), b = At(i + 1, bottom), c = At(i + 1, top), d = At(i, top);
            solid.Quad(a, b, c, d, (a + b) / 2 - low);
            solid.Triangle(low, a, b, -Vector3.UnitY);
            solid.Triangle(high, d, c, Vector3.UnitY);
        }
    }

    /// <summary>A yellow line around something round: keep out.</summary>
    private void Circle(MeshBuilder b, Vector3 floor, float radius)
    {
        if (_level == 2) return;
        const int sides = 32;
        for (int i = 0; i < sides; i++)
        {
            Vector3 P(int k, float r) => floor + new Vector3(Geo.Cos(k * 2 * Geo.Pi / sides) * r, 0.012f, Geo.Sin(k * 2 * Geo.Pi / sides) * r);
            b.Quad(P(i, radius), P(i + 1, radius), P(i + 1, radius + 0.12f), P(i, radius + 0.12f), Vector3.UnitY, Material.Paint, i % 2 == 0 ? _warning * 0.8f : _dark);
        }
    }

    // ---------------------------------------------------------------- the balcony

    /// <summary>A ring of grating along the wall, with a railing that is open where a ladder comes up, a bridge begins or a platform hangs.</summary>
    private void Balcony(Fixture f)
    {
        var r = f.Room;
        var (b, solid) = On(r);
        float top = r.Floor + f.Above, low = top - f.Height, share = (r.Radius - Planner.RingWidth) / r.Radius;
        // The sides with a gap, and half its width.
        var gaps = new Dictionary<int, float>();
        foreach (var c in _plan.Climbs) if (!c.Lift && c.From == r && c.To == r && MathF.Abs(c.Top.Y - top) < 0.1f) gaps[c.Facing] = 0.45f;
        foreach (var o in _plan.Fixtures.Where(o => o.Room == r && o.Above == f.Above))
            if (o.Kind == "perch") gaps[o.Facing] = Planner.PerchWidth / 2 - 0.03f;
            else if (o.Kind == "bridge") gaps[o.Facing] = gaps[o.Facing + 2] = Planner.BridgeWidth / 2 * 0.97f;
        Vector2 In(Vector2 p) => r.Middle + (p - r.Middle) * share;
        for (int i = 0; i < r.Edges.Count; i++)
        {
            var e = r.Edges[i];
            Vector2 a = In(e.From), z = In(e.To);
            Vector3[] under = [Geo.Flat(e.From, low), Geo.Flat(e.To, low), Geo.Flat(z, low), Geo.Flat(a, low)], over = [.. under.Select(p => p with { Y = top })];
            solid.Block(under, over);
            var front = Geo.Flat(e.Inward, 0);
            b.Quad(over[0], over[1], over[2], over[3], Vector3.UnitY, Material.Grate, _steel);
            if (_level < 2) b.Quad(over[0] - Vector3.UnitY * 0.008f, over[1] - Vector3.UnitY * 0.008f, over[2] - Vector3.UnitY * 0.008f, over[3] - Vector3.UnitY * 0.008f, -Vector3.UnitY, Material.Grate, _steel * 0.8f);
            // The edge, and a beam below it on brackets from the wall.
            b.Quad(under[3], under[2], over[2], over[3], front, Material.Paint, _warning * 0.8f);
            b.Quad(under[3] - front * 0.08f, under[2] - front * 0.08f, over[2] - front * 0.08f, over[3] - front * 0.08f, -front, Material.Metal, _dark);
            b.Quad(under[3], under[2], under[2] - front * 0.08f, under[3] - front * 0.08f, -Vector3.UnitY, Material.Metal, _dark);
            if (_level < 2 && i % 3 == 0)
            {
                Vector3 wall = Geo.Flat(e.From, low - 1.3f), edge = Geo.Flat(a + (e.From - a) * 0.12f, low + 0.02f), back = Geo.Flat(e.From, low + 0.02f);
                b.Beam(wall, edge, 0.08f, 0.1f, Material.Metal, _dark);
                b.Beam(back, edge, 0.08f, 0.12f, Material.Metal, _dark);
            }
            Vector3 ra = Geo.Flat(a + (e.From - a) * 0.02f, top), rz = Geo.Flat(z + (e.To - z) * 0.02f, top);
            // The first piece of each quarter is the flat one.
            if (i % (Room.Arcs + 1) != 0 || !gaps.TryGetValue(i / (Room.Arcs + 1), out float open)) { Rail(b, solid, ra, rz); continue; }
            var (middle, half) = ((ra + rz) / 2, Geo.Normal(rz - ra) * open);
            Rail(b, solid, ra, middle - half);
            Rail(b, solid, middle + half, rz);
        }
    }

    // ---------------------------------------------------------------- one machine for each purpose

    /// <summary>
    /// A glass tank with something in it. In a worn station the glass may be broken and the tank empty, and nobody left a note.
    /// </summary>
    private void Tank(Fixture f)
    {
        var (b, solid) = On(f.Room);
        Vector3 o = Geo.Flat(f.Foot.Middle, f.Room.Floor), up = Vector3.UnitY;
        float r = f.Foot.Width / 2, glass = r * 0.68f, sill = 0.95f, lid = f.Height - 1.1f;
        var rng = Rng.For(_seed, "tank " + f.Room.Id);
        bool gone = rng.Chance(_plan.Recipe.Wear);
        var paint = Geo.Linear(_plan.Recipe.OwnerColor);
        b.Round(o, o + up * 0.3f, r, r, 32, Material.Concrete, _wallHigh * 0.8f);
        b.Round(o + up * 0.3f, o + up * sill, r * 0.86f, r * 0.78f, 32, Material.Metal, _dark);
        b.Round(o + up * lid, o + up * (lid + 0.6f), r * 0.78f, r * 0.78f, 32, Material.Metal, _dark);
        b.Round(o + up * (lid + 0.6f), o + up * f.Height, r * 0.78f, r * 0.3f, 32, Material.Metal, _steel);
        b.Round(o + up * (lid + 0.2f), o + up * (lid + 0.4f), r * 0.8f, r * 0.8f, 32, Material.Paint, paint);
        Drum(solid, o, r * 0.99f, f.Room.Floor, f.Room.Floor + 0.3f);
        Drum(solid, o, r * 0.85f, f.Room.Floor + 0.3f, f.Room.Floor + sill);
        Drum(solid, o, r * 0.78f, f.Room.Floor + lid, f.Room.Floor + f.Height);
        Circle(b, o, r + 0.35f);
        // Steel posts hold the lid, and four pipes go up into the ceiling.
        for (int i = 0; i < 8; i++)
        {
            float a = (i + 0.5f) * Geo.Pi / 4;
            var way = new Vector3(Geo.Cos(a), 0, Geo.Sin(a));
            b.Beam(o + way * (glass + 0.1f) + up * sill, o + way * (glass + 0.1f) + up * lid, 0.12f, 0.12f, Material.Metal, _steel, way, false);
            if (i % 2 == 0 && _level < 2) b.Pipe([o + way * (r * 0.5f) + up * (lid + 0.5f), o + way * (r * 0.5f) + up * (f.Room.Height)], 0.12f, Material.Metal, _style["pipe"], 9);
        }
        var pane = On(f.Id + "_glass", f.Room, () => new Part(f.Id + "_glass", f.Room));
        const int panes = 16;
        // High glass is made of several rings, and only the lowest one can break.
        float joint = f.Room.Atrium ? 4.2f : lid;
        for (float y = joint; y < lid - 1; y += 4) b.Round(o + up * (y - 0.12f), o + up * (y + 0.12f), glass + 0.07f, glass + 0.07f, 32, Material.Metal, _dark, false);
        for (int i = 0; i < panes; i++)
        {
            // Four of them lie on the floor in small pieces.
            float upTo = gone && i is >= 2 and <= 5 ? sill + rng.Between(0.15f, 0.7f) : joint;
            Vector3 P(int k, float y) => o + new Vector3(Geo.Cos(k * 2 * Geo.Pi / panes), 0, Geo.Sin(k * 2 * Geo.Pi / panes)) * glass + up * y;
            Vector3 p = P(i, sill), q = P(i + 1, sill), way = (p + q) / 2 - o - up * sill;
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 d = Geo.Normal(way) * (0.01f * side);
                pane.Mesh.Quad(p + d, q + d, P(i + 1, upTo) + d, P(i, upTo) + d, way * side, Material.Glass, new(0.45f, 0.8f, 0.65f));
            }
            var thick = Geo.Normal(way) * 0.03f;
            Vector3 p1 = P(i, upTo), q1 = P(i + 1, upTo);
            pane.Solid.Block([p - thick, q - thick, q + thick, p + thick], [p1 - thick, q1 - thick, q1 + thick, p1 + thick]);
            if (joint < lid)
            {
                Vector3 j0 = P(i, joint), j1 = P(i + 1, joint), l0 = P(i, lid), l1 = P(i + 1, lid);
                foreach (int side in new[] { -1, 1 }) { Vector3 d = Geo.Normal(way) * (0.01f * side); pane.Mesh.Quad(j0 + d, j1 + d, l1 + d, l0 + d, way * side, Material.Glass, new(0.45f, 0.8f, 0.65f)); }
                pane.Solid.Block([j0 - thick, j1 - thick, j1 + thick, j0 + thick], [l0 - thick, l1 - thick, l1 + thick, l0 + thick]);
            }
            if (!gone || i is < 2 or > 5 || _level > 0) continue;
            for (int k = 0; k < 7; k++)
            {
                var at = o + Geo.Normal(way) * rng.Between(r + 0.05f, r + 1.7f) + Vector3.Cross(Geo.Normal(way), up) * rng.Between(-0.8f, 0.8f) + up * 0.02f;
                float size = rng.Between(0.04f, 0.16f);
                var turn = new Vector3(Geo.Cos(k * 1.7f + i), 0, Geo.Sin(k * 1.7f + i)) * size;
                pane.Mesh.Triangle(at - turn, at + turn, at + new Vector3(-turn.Z, 0, turn.X) * 1.3f, up, Material.Glass, new(0.45f, 0.8f, 0.65f));
            }
        }
        // In an atrium there is one for each storey, so everybody gets to see one.
        if (!gone && !f.Room.Atrium) Specimen(b, o + up * (sill + (lid - sill) * 0.5f), glass, rng);
        if (!gone && f.Room.Atrium) for (int i = 0; i < f.Room.Span; i++) Specimen(b, o + up * (i == 0 ? 3.4f : i * Planner.Storey + 1.2f), glass, rng);
        var glow = o + up * (sill + 0.06f);
        Glow(f.Id + "_light", f.Room, glow, (g, _) => g.Round(Vector3.Zero, up * 0.05f, glass * 0.8f, glass * 0.8f, 24, Material.Glow, new(0.25f, 1, 0.5f)),
            new(f.Id + "_light", f.Room, glow, up, MainState, "main", "#59FF9C", 160, 9));
    }

    /// <summary>Nobody knows what it is. It hangs in the middle of its tank and has more arms than it needs.</summary>
    private void Specimen(MeshBuilder b, Vector3 middle, float space, Rng rng)
    {
        Vector3 up = Vector3.UnitY, skin = new(0.10f, 0.13f, 0.10f);
        // The body, from below: how high, how wide.
        (float Y, float R)[] body = [(-0.35f, 0.10f), (-0.15f, 0.25f), (0.1f, 0.33f), (0.4f, 0.36f), (0.7f, 0.41f), (0.95f, 0.42f), (1.15f, 0.37f), (1.3f, 0.26f), (1.38f, 0.10f)];
        for (int i = 1; i < body.Length; i++) b.Round(middle + up * body[i - 1].Y, middle + up * body[i].Y, space * body[i - 1].R, space * body[i].R, 20, Material.Paint, skin, i == 1 || i == body.Length - 1);
        for (int i = 0; i < 7; i++)
        {
            float a = i * 2 * Geo.Pi / 7 + rng.Between(-0.2f, 0.2f), bend = rng.Between(-0.8f, 0.8f), long_ = rng.Between(1.2f, 1.75f);
            Vector3 At(float t) => middle + up * (0.05f - long_ * t) + new Vector3(Geo.Cos(a + bend * t), 0, Geo.Sin(a + bend * t)) * (space * (0.22f + 0.5f * Geo.Sin(t * 2.6f)));
            int parts = _level == 0 ? 12 : 4;
            for (int k = 0; k < parts; k++) b.Round(At(k / (float)parts), At((k + 1) / (float)parts), 0.11f * (1 - 0.8f * k / parts), 0.11f * (1 - 0.8f * (k + 1) / parts), 7, Material.Paint, skin * 0.9f, false);
        }
    }

    /// <summary>A missile on its stand, with the tower it is fuelled from.</summary>
    private void Missile(Fixture f)
    {
        var (b, solid) = On(f.Room);
        Vector3 o = Geo.Flat(f.Foot.Middle, f.Room.Floor), up = Vector3.UnitY, d = Compass.Vector(f.Facing), l = Compass.Vector(f.Facing + 1);
        // A longer one is thicker too, but not as much.
        float r = f.Foot.Width / 2, floor = f.Room.Floor, body = f.Height > 12 ? 1.25f : 0.95f, stand = 1.5f, neck = f.Height - 3, sides = 24;
        var paint = Geo.Linear(_plan.Recipe.OwnerColor);
        Vector3 white = new(0.55f, 0.56f, 0.53f);
        b.Round(o, o + up * 0.35f, r, r, 32, Material.Concrete, _wallHigh * 0.7f);
        Drum(solid, o, r * 0.99f, floor, floor + 0.35f);
        Drum(solid, o, body, floor + 0.35f, floor + f.Height - 1);
        Circle(b, o, r + 0.35f);
        // The stand and the engine.
        b.Round(o + up * 0.35f, o + up * 0.6f, 1.5f, 1.4f, (int)sides, Material.Metal, _dark);
        b.Round(o + up * 0.7f, o + up * stand, 0.72f, 0.4f, (int)sides, Material.Metal, _dark * 0.7f, false);
        for (int i = 0; i < 4; i++)
        {
            float a = (i + 0.5f) * Geo.Pi / 2;
            var way = new Vector3(Geo.Cos(a), 0, Geo.Sin(a));
            b.Beam(o + way * 1.35f + up * 0.5f, o + way * (body - 0.05f) + up * (stand + 0.25f), 0.14f, 0.14f, Material.Metal, _steel);
            // Fins.
            Vector3 side = Vector3.Cross(way, up) * 0.04f, a0 = o + way * body + up * (stand + 0.1f), a1 = o + way * (body + 0.75f) + up * (stand - 0.15f), a2 = o + way * (body + 0.75f) + up * (stand + 0.7f), a3 = o + way * body + up * (stand + 1.9f);
            foreach (int s in new[] { -1, 1 }) b.Quad(a0 + side * s, a1 + side * s, a2 + side * s, a3 + side * s, side * s, Material.Paint, paint);
            b.Quad(a1 - side, a1 + side, a2 + side, a2 - side, way, Material.Paint, paint * 0.8f);
            b.Quad(a2 - side, a2 + side, a3 + side, a3 - side, way + up, Material.Paint, paint * 0.8f);
        }
        // The body, with a band of the owner's colour, and a nose in four steps.
        b.Round(o + up * stand, o + up * neck, body, body, (int)sides, Material.Paint, white);
        foreach (float y in new[] { stand + 0.05f, 4.6f, neck - 0.25f }.Concat(Enumerable.Range(1, 3).Select(i => 4.6f + i * Planner.Storey)).Where(y => y < neck)) b.Round(o + up * y, o + up * (y + 0.18f), body + 0.012f, body + 0.012f, (int)sides, Material.Paint, y == stand + 0.05f || y == neck - 0.25f ? _dark : paint);
        float[] nose = [body, 0.84f * body, 0.59f * body, 0.28f * body, 0.02f];
        for (int i = 0; i < 4; i++) b.Round(o + up * (neck + i * (f.Height - neck) / 4), o + up * (neck + (i + 1) * (f.Height - neck) / 4), nose[i], nose[i + 1], (int)sides, Material.Paint, paint, false);
        // The tower stands beside it, inside the circle.
        Vector3 foot = o + d * (r - 0.75f) + up * 0.35f;
        const float half = 0.5f;
        float high = neck - 0.6f;
        solid.Box(Vector3.Min(foot - (d + l) * half, foot + (d + l) * half), Vector3.Max(foot - (d + l) * half, foot + (d + l) * half) + up * high);
        foreach (int s in new[] { -1, 1 }) foreach (int q in new[] { -1, 1 }) b.Beam(foot + l * (s * half) + d * (q * half), foot + l * (s * half) + d * (q * half) + up * high, 0.09f, 0.09f, Material.Paint, _warning * 0.8f, d);
        int bays = (int)MathF.Round(high / 1.33f);
        for (int i = 0; i < bays && _level < 2; i++) for (int way = 0; way < 4; way++)
        {
            Vector3 n = Compass.Vector(way) * half, t = Compass.Vector(way + 1) * half, y0 = up * (i * high / bays), y1 = up * ((i + 1) * high / bays);
            b.Beam(foot + n - t + y1, foot + n + t + y1, 0.05f, 0.05f, Material.Paint, _warning * 0.8f, ends: false);
            if (_level == 0) b.Beam(foot + n - t + (i % 2 == 0 ? y0 : y1), foot + n + t + (i % 2 == 0 ? y1 : y0), 0.04f, 0.04f, Material.Paint, _warning * 0.8f, ends: false);
        }
        // Hoses from the tower into its side.
        foreach (float y in new[] { neck * 0.37f, neck * 0.69f, neck * 0.88f }) b.Pipe([foot - d * half + up * (y + 0.3f), foot - d * (half + 0.25f) + up * y, o + d * body + up * y], 0.07f, Material.Metal, _style["cable"], 7);
        var lamp = foot + up * (high + 0.15f);
        Glow(f.Id + "_light", f.Room, lamp, (g, _) => g.Round(-up * 0.12f, up * 0.12f, 0.12f, 0.12f, 10, Material.Glow, new(1, 0.16f, 0.08f)), new(f.Id + "_light", f.Room, lamp, up, MainState, "main", "#FF4020", 60, 9));
    }

    /// <summary>A steel tank with water for years.</summary>
    private void Cistern(Fixture f)
    {
        var (b, solid) = On(f.Room);
        Vector3 o = Geo.Flat(f.Foot.Middle, f.Room.Floor), up = Vector3.UnitY, d = Compass.Vector(f.Facing);
        float r = f.Foot.Width / 2, wall = r * 0.93f;
        var paint = Geo.Linear(_plan.Recipe.OwnerColor);
        Vector3 blue = new(0.16f, 0.27f, 0.33f);
        b.Round(o, o + up * 0.4f, r, r, 32, Material.Concrete, _wallHigh * 0.8f);
        b.Round(o + up * 0.4f, o + up * (f.Height - 0.8f), wall, wall, 36, Material.Paint, blue, false);
        b.Round(o + up * (f.Height - 0.8f), o + up * f.Height, wall, 0.7f, 36, Material.Paint, blue * 0.9f);
        Drum(solid, o, r * 0.99f, f.Room.Floor, f.Room.Floor + f.Height - 0.8f);
        Drum(solid, o, 0.75f, f.Room.Floor + f.Height - 0.8f, f.Room.Floor + f.Height);
        Circle(b, o, r + 0.35f);
        for (float y = 1.4f; y < f.Height - 0.8f; y += 1.35f) b.Round(o + up * y, o + up * (y + 0.1f), wall + 0.05f, wall + 0.05f, 36, Material.Metal, _dark);
        b.Round(o + up * 3.5f, o + up * 3.9f, wall + 0.015f, wall + 0.015f, 36, Material.Paint, paint);
        // Three pipes to the wall, high enough to walk under, and one through the ceiling.
        for (int i = 0; i < 3; i++)
        {
            float a = Geo.Pi / 4 + i * Geo.Pi / 2;
            var way = new Vector3(Geo.Cos(a), 0, Geo.Sin(a));
            b.Pipe([o + way * (wall - 0.1f) + up * 5.4f, o + way * (f.Room.Radius - 0.05f) + up * 5.4f], 0.22f, Material.Metal, _style["pipe"], 12);
            b.Round(o + way * (wall + 0.02f) + up * 5.4f, o + way * (wall + 0.12f) + up * 5.4f, 0.34f, 0.34f, 12, Material.Metal, _dark);
        }
        b.Pipe([o + up * (f.Height - 0.1f), o + up * f.Room.Height], 0.3f, Material.Metal, _style["pipe"], 14);
        // A glass gauge says how much is left.
        b.Beam(o + d * (wall + 0.1f) + up * 0.6f, o + d * (wall + 0.1f) + up * (f.Height - 1.1f), 0.16f, 0.1f, Material.Metal, _steel, d);
        var at = o + d * (wall + 0.17f) + up * 1.7f;
        Glow(f.Id + "_light", f.Room, at, (g, _) => g.Beam(-up * 0.9f, up * 0.9f, 0.07f, 0.03f, Material.Glow, new(0.3f, 0.7f, 1), d), new(f.Id + "_light", f.Room, at, d, MainState, "main", "#66B8FF", 40, 5));
    }

    /// <summary>A reactor in its shield, with the drives of the control rods on top.</summary>
    private void Reactor(Fixture f)
    {
        var (b, solid) = On(f.Room);
        Vector3 o = Geo.Flat(f.Foot.Middle, f.Room.Floor), up = Vector3.UnitY;
        // Everything from the middle of the vessel up moves with its height.
        float r = f.Foot.Width / 2, vessel = r * 0.66f, floor = f.Room.Floor, more = f.Height - 9.4f;
        var paint = Geo.Linear(_plan.Recipe.OwnerColor);
        b.Round(o, o + up * 2.4f, r, r * 0.94f, 32, Material.Concrete, _wallHigh * 0.85f); // the shield
        b.Round(o + up * 1.7f, o + up * 2.0f, r * 0.965f, r * 0.955f, 32, Material.Paint, _warning);
        b.Round(o + up * 2.4f, o + up * (6.1f + more), vessel, vessel, 32, Material.Metal, _steel);
        b.Round(o + up * (6.1f + more), o + up * (6.9f + more), vessel, vessel * 0.78f, 32, Material.Metal, _steel, false);
        b.Round(o + up * (6.9f + more), o + up * (7.4f + more), vessel * 0.78f, vessel * 0.42f, 32, Material.Metal, _steel);
        b.Round(o + up * (5.7f + more), o + up * (6.1f + more), vessel + 0.16f, vessel + 0.16f, 32, Material.Metal, _dark);
        b.Round(o + up * 4.0f, o + up * 4.5f, vessel + 0.015f, vessel + 0.015f, 32, Material.Paint, paint);
        // A tall vessel is made of rings, welded and bolted.
        for (float y = Planner.Storey; y < 5 + more; y += Planner.Storey / 2) b.Round(o + up * (y + 0.9f), o + up * (y + 1.15f), vessel + 0.08f, vessel + 0.08f, 32, Material.Metal, _dark);
        Drum(solid, o, r * 0.97f, floor, floor + 2.4f);
        Drum(solid, o, vessel, floor + 2.4f, floor + 7.2f + more);
        Drum(solid, o, vessel * 0.42f, floor + 7.2f + more, floor + f.Height);
        Circle(b, o, r + 0.35f);
        // Bolts around the flange, and the drives.
        if (_level == 0) for (int i = 0; i < 28; i++) { float a = i * Geo.Pi / 14; var p = o + new Vector3(Geo.Cos(a), 0, Geo.Sin(a)) * (vessel + 0.07f); b.Round(p + up * (5.62f + more), p + up * (6.2f + more), 0.05f, 0.05f, 6, Material.Metal, _dark); }
        for (int i = -1; i <= 1; i++) for (int k = -1; k <= 1; k++)
        {
            if (_level == 2 && i * k != 0) continue;
            var p = o + new Vector3(i * 0.42f, 0, k * 0.42f);
            b.Round(p + up * (7.2f + more), p + up * (f.Height - 0.25f), 0.11f, 0.11f, 9, Material.Metal, _steel);
            b.Round(p + up * (f.Height - 0.25f), p + up * f.Height, 0.16f, 0.16f, 9, Material.Paint, paint);
        }
        // Four thick pipes to the wall, below the balcony and over people's heads.
        for (int i = 0; i < 4; i++)
        {
            float a = Geo.Pi / 4 + i * Geo.Pi / 2;
            var way = new Vector3(Geo.Cos(a), 0, Geo.Sin(a));
            b.Pipe([o + way * (vessel - 0.1f) + up * 5.0f, o + way * (f.Room.Radius - 0.05f) + up * 5.0f], 0.3f, Material.Metal, _style["pipe"], 14);
            if (_level < 2) foreach (float far in new[] { vessel + 0.1f, (vessel + f.Room.Radius) / 2, f.Room.Radius - 0.3f }) b.Round(o + way * far + up * 5.0f, o + way * (far + 0.14f) + up * 5.0f, 0.42f, 0.42f, 14, Material.Metal, _dark);
        }
        // It still shines a little through the gap under the flange.
        var at = o + up * (5.45f + more);
        Glow(f.Id + "_light", f.Room, at, (g, _) => g.Round(-up * 0.05f, up * 0.05f, vessel + 0.03f, vessel + 0.03f, 28, Material.Glow, new(0.25f, 0.65f, 1)), new(f.Id + "_light", f.Room, o + up * (7.8f + more), up, MainState, "main", "#4FB4FF", 150, 10));
    }

    // ---------------------------------------------------------------- smaller machines

    /// <summary>A steam turbine and its generator on one shaft, on a concrete bed.</summary>
    private void Turbine(Fixture f)
    {
        var (b, solid) = On(f.Room);
        Vector3 l = Compass.Vector(f.Facing), d = Compass.Vector(f.Facing + 1), o = Geo.Flat(f.Foot.Middle, f.Room.Floor), up = Vector3.UnitY;
        Vector3 P(float s, float y, float q) => o + l * s + up * y + d * q;
        void Box(float s0, float s1, float y0, float y1, float q0, float q1, Material m, Vector3 c, bool hard = false)
        {
            Vector3 p = P(s0, y0, q0), q = P(s1, y1, q1);
            b.Box(Vector3.Min(p, q), Vector3.Max(p, q), m, c);
            if (hard) solid.Box(Vector3.Min(p, q), Vector3.Max(p, q));
        }
        var paint = Geo.Linear(_plan.Recipe.OwnerColor);
        Box(-4.5f, 4.5f, 0, 0.6f, -1.6f, 1.6f, Material.Concrete, _wallHigh * 0.8f, true);
        solid.Box(Vector3.Min(P(-4.1f, 0.6f, -1.25f), P(4.2f, 2.9f, 1.25f)), Vector3.Max(P(-4.1f, 0.6f, -1.25f), P(4.2f, 2.9f, 1.25f)));
        const float axis = 1.65f;
        void Round(float s0, float s1, float r0, float r1, Material m, Vector3 c, bool ends = true) => b.Round(P(s0, axis, 0), P(s1, axis, 0), r0, r1, 24, m, c, ends);
        // Narrow where the steam comes in, wide where it leaves.
        Round(-4.1f, -3.7f, 0.45f, 0.75f, Material.Metal, _dark);
        Round(-3.7f, -0.9f, 0.75f, 1.22f, Material.Paint, paint * 0.9f);
        Round(-0.9f, 0.1f, 1.25f, 1.25f, Material.Paint, paint);
        Round(0.1f, 0.5f, 1.0f, 0.4f, Material.Metal, _dark);
        Round(0.5f, 1.2f, 0.22f, 0.22f, Material.Metal, _steel, false);
        Round(1.2f, 3.9f, 1.05f, 1.05f, Material.Metal, _steel);
        Round(3.9f, 4.2f, 0.7f, 0.5f, Material.Metal, _dark);
        if (_level < 2)
        {
            foreach (float s in new[] { -3.65f, -2.8f, -1.9f, -0.97f, -0.05f }) { float r = s < -0.9f ? 0.75f + (s + 3.7f) / 2.8f * 0.47f : 1.25f; Round(s, s + 0.1f, r + 0.07f, r + 0.07f, Material.Metal, _dark); }
            foreach (float s in new[] { 1.25f, 2.1f, 3.0f, 3.75f }) Round(s, s + 0.1f, 1.1f, 1.1f, Material.Metal, _dark);
            foreach (var (s, w) in new[] { (-2.9f, 0.5f), (-0.5f, 0.9f), (1.6f, 0.8f), (3.4f, 0.8f) }) Box(s - 0.2f, s + 0.2f, 0.6f, axis - 0.4f, -w, w, Material.Metal, _dark);
            // Steam pipes over the machine, down into the bed.
            foreach (int side in new[] { -1, 1 }) b.Pipe([P(-3.1f, axis + 0.6f, side * 0.35f), P(-3.1f, 3.1f, side * 0.35f), P(-3.1f, 3.1f, side * 1.42f), P(-3.1f, 0.6f, side * 1.42f)], 0.15f, Material.Metal, _style["pipe"], 9);
            Box(1.9f, 3.2f, axis + 0.9f, axis + 1.35f, -0.4f, 0.4f, Material.Paint, paint * 0.8f);
        }
        if (_level == 0) for (int i = 0; i < 3; i++) b.Round(P(-0.9f + i * 0.4f, axis + 0.3f, 1.22f), P(-0.9f + i * 0.4f, axis + 0.3f, 1.3f), 0.12f, 0.12f, 12, Material.Paint, new(0.7f, 0.7f, 0.66f));
        string id = f.Id + "_light";
        var at = P(2.55f, axis + 1.12f, 0.42f);
        Glow(id, f.Room, at, (g, o) => g.Box(Vector3.Min(P(2.3f, axis + 1.06f, 0.4f), P(2.8f, axis + 1.18f, 0.43f)) - o, Vector3.Max(P(2.3f, axis + 1.06f, 0.4f), P(2.8f, axis + 1.18f, 0.43f)) - o, Material.Glow, new(0.3f, 1, 0.4f)), new(id, f.Room, at, d, MainState, "main", "#5CFF7A", 4, 2));
    }

    /// <summary>Two server racks side by side, with small lights that blink nowhere but in one's mind.</summary>
    private void Server(Fixture f)
    {
        var (b, solid) = On(f.Room);
        solid.Box(f.Foot, f.Room.Floor, f.Room.Floor + f.Height);
        Vector3 d = Compass.Vector(f.Facing), l = Compass.Vector(f.Facing + 1), o = Geo.Flat(f.Foot.Middle, f.Room.Floor), up = Vector3.UnitY;
        float deep = (f.Facing % 2 == 0 ? f.Foot.Width : f.Foot.Length) / 2, half = (f.Facing % 2 == 0 ? f.Foot.Length : f.Foot.Width) / 2;
        Vector3 P(float s, float y, float q) => o + l * s + up * y + d * q;
        void Box(float s0, float s1, float y0, float y1, float q0, float q1, Material m, Vector3 c) => b.Box(Vector3.Min(P(s0, y0, q0), P(s1, y1, q1)), Vector3.Max(P(s0, y0, q0), P(s1, y1, q1)), m, c);
        Box(-half, half, 0, f.Height, -deep, deep - 0.06f, Material.Metal, _dark);
        var rng = Rng.For(_seed, f.Id);
        for (int side = 0; side < 2; side++)
        {
            float s0 = side == 0 ? -half + 0.06f : 0.04f, s1 = side == 0 ? -0.04f : half - 0.06f;
            for (int i = 0; i < 9; i++)
            {
                float y = 0.15f + i * 0.21f;
                bool there = rng.Chance(0.82f);
                float shade = rng.Between(0.25f, 0.5f);
                if (!there || _level == 2) continue;
                Box(s0, s1, y, y + 0.17f, deep - 0.06f, deep - 0.01f, Material.Paint, _steel * shade);
                if (_level == 0) for (int k = 0; k < 3; k++) Box(s0 + 0.05f + k * 0.06f, s0 + 0.08f + k * 0.06f, y + 0.06f, y + 0.09f, deep - 0.01f, deep - 0.004f, Material.Paint, k == 0 ? new Vector3(0.1f, 0.5f, 0.15f) : new(0.35f, 0.3f, 0.05f));
            }
        }
    }

    /// <summary>A cell of steel bars against the wall, with a bunk. Its door is gone, so nobody can be locked in.</summary>
    private void CellOf(Fixture f)
    {
        var (b, solid) = On(f.Room);
        Vector3 d = Compass.Vector(f.Facing), l = Compass.Vector(f.Facing + 1), o = Geo.Flat(f.Foot.Middle, f.Room.Floor), up = Vector3.UnitY;
        const float half = 1.17f, deep = 1.2f, door = 0.6f;
        // Two sides, and the front on both sides of the door.
        foreach (var (from, to) in new[] { (-l * half - d * deep, -l * half + d * (deep - 0.03f)), (l * half - d * deep, l * half + d * (deep - 0.03f)), (-l * half + d * (deep - 0.03f), -l * (half - 0.15f) + d * (deep - 0.03f)), (l * (half - 2 * half + 0.15f + 2 * door) + d * (deep - 0.03f), l * half + d * (deep - 0.03f)) })
        {
            Vector3 p = o + from, q = o + to, thick = Vector3.Abs(Vector3.Cross(Geo.Normal(q - p), up)) * 0.03f;
            solid.Box(Vector3.Min(p, q) - thick, Vector3.Max(p, q) + thick + up * f.Height);
            foreach (float y in new[] { 0.08f, 1.1f, f.Height - 0.05f }) b.Beam(p + up * y, q + up * y, 0.05f, 0.06f, Material.Metal, _dark);
            if (_level == 2) continue;
            int bars = Math.Max(1, (int)MathF.Round(Vector3.Distance(p, q) / (_level == 0 ? 0.13f : 0.26f)));
            for (int i = 0; i <= bars; i++) { var at = Vector3.Lerp(p, q, i / (float)bars); b.Beam(at, at + up * f.Height, 0.03f, 0.03f, Material.Metal, _steel * 0.7f, d, false); }
        }
        b.Beam(o - l * half + d * (deep - 0.03f) + up * (f.Height - 0.05f), o + l * half + d * (deep - 0.03f) + up * (f.Height - 0.05f), 0.06f, 0.08f, Material.Metal, _dark);
        // The bunk hangs on the wall, away from the door.
        Vector3 b0 = o + l * (half - 0.82f) - d * (deep - 0.02f) + up * 0.4f, b1 = o + l * (half - 0.05f) + d * (deep - 0.35f) + up * 0.48f;
        b.Box(Vector3.Min(b0, b1), Vector3.Max(b0, b1), Material.Metal, _dark);
        b.Box(Vector3.Min(b0, b1) + up * 0.08f, Vector3.Max(b0, b1) + up * 0.1f, Material.Paint, _wallLow * 0.7f);
        solid.Box(Vector3.Min(b0, b1), Vector3.Max(b0, b1) + up * 0.1f);
    }
}
