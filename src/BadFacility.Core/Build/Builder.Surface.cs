using System.Numerics;

namespace BadFacility.Core;

/// <summary>The buildings over the shafts from outside, and the exhaust stack. Their foundations go 1.5 m into the ground.</summary>
public sealed partial class Builder
{
    private const float Foundation = -1.5f;

    private void Surface()
    {
        foreach (var building in _plan.Buildings) Outside(building);
        Tower(_plan.Buildings.First(b => b.Id == "lift_house"));
        foreach (var s in _plan.Signs) Stack(s);
    }

    private void Outside(Building h)
    {
        var (b, solid) = On(h.Id + "_outside", null);
        b.Shade = (p, n) => n.Y > 0.9f ? 1 : 1 - 0.35f / (1 + MathF.Max(p.Y, 0) * MathF.Max(p.Y, 0) * 5);
        var a = h.Outer;
        var w = h.Door;
        var rng = Rng.For(_seed, h.Id + " outside");
        float hole = w.Width / 2 + w.Frame;
        for (int way = 0; way < 4; way++)
        {
            Vector3 n = Compass.Vector(way), t = Compass.Vector(way + 1), middle = Geo.Flat(a.Middle, 0) + n * ((way % 2 == 0 ? a.Width : a.Length) / 2);
            float half = (way % 2 == 0 ? a.Length : a.Width) / 2, door = Vector3.Dot(Geo.Flat(w.At, 0) - middle, t);
            bool front = way == w.Facing;
            Vector3 P(float s, float y, float off = 0) => middle + t * s + Vector3.UnitY * y + n * off;
            void Wall(List<float> ss, List<float> ys, Action<Vector3, Vector3, Vector3, Vector3, float> face)
            {
                for (int i = 1; i < ss.Count; i++) for (int j = 1; j < ys.Count; j++)
                {
                    float s = (ss[i - 1] + ss[i]) / 2, y = (ys[j - 1] + ys[j]) / 2;
                    if (front && MathF.Abs(s - door) < hole && y > w.Bottom && y < w.Top + w.Frame) continue;
                    face(P(ss[i - 1], ys[j - 1]), P(ss[i], ys[j - 1]), P(ss[i], ys[j]), P(ss[i - 1], ys[j]), y);
                }
            }
            var cuts = front ? new[] { door - hole, door + hole } : [];
            var levels = front ? new[] { w.Bottom, w.Top + w.Frame } : [];
            Wall(Lines(-half, half, 1000, cuts), Lines(Foundation, h.Roof, 1000, levels), (p, q, r, s, _) => solid.Quad(p, q, r, s, n));
            Wall(Lines(-half, half, _level == 0 ? 1.5f : 1000, cuts), Lines(Foundation, h.Roof, _level == 0 ? 1.3f : 1000, levels.Append(0.6f).Append(0)), (p, q, r, s, y) =>
                { var (m, c) = y < 0.6f ? (Material.Concrete, _wallHigh * 0.8f) : (Material.Shell, _style["shell"]); b.Quad(p, q, r, s, n, m, Dirty(c, p), Dirty(c, q), Dirty(c, r), Dirty(c, s)); });
            if (_level == 2) continue;
            // Corners, the edge of the roof, and a base that stands out a little.
            b.Beam(P(half - 0.02f, 0.6f, 0), P(half - 0.02f, h.Roof, 0), 0.22f, 0.22f, Material.Metal, _dark, n);
            b.Beam(P(-half, h.Roof + 0.05f, 0.02f), P(half, h.Roof + 0.05f, 0.02f), 0.2f, 0.36f, Material.Metal, _dark);
            // Shutters and fans, but none that looks like a door.
            for (float s = -half + 1.6f; s < half - 1.4f; s += 3)
            {
                if (front && MathF.Abs(s - door) < hole + 1.1f || !rng.Chance(0.6f) || _level > 0) continue;
                float y = h.Roof - 1.5f;
                b.Box(Vector3.Min(P(s - 0.7f, y - 0.45f, -0.02f), P(s + 0.7f, y + 0.45f, 0.07f)), Vector3.Max(P(s - 0.7f, y - 0.45f, -0.02f), P(s + 0.7f, y + 0.45f, 0.07f)), Material.Metal, _dark);
                for (int i = 0; i < 6; i++) { float l = y - 0.36f + i * 0.13f; b.Quad(P(s - 0.62f, l, 0.08f), P(s + 0.62f, l, 0.08f), P(s + 0.62f, l + 0.1f, 0.12f), P(s - 0.62f, l + 0.1f, 0.12f), n - Vector3.UnitY * 0.1f, Material.Metal, _steel); }
            }
            if (!front) continue;
            // The name of the owner over the door, and a small roof against the snow.
            float high = 0.42f, text = Letters.Width(_plan.Recipe.OwnerText, high);
            if (_level == 0 && h.Id == "lift_house" && text < half * 2 - 0.6f && h.Roof - w.Top > 0.9f) Letters.Write(b, _plan.Recipe.OwnerText, P(Math.Clamp(door, -half + 0.3f + text / 2, half - 0.3f - text / 2) + text / 2, h.Roof - 0.28f, 0.03f), n, high, Geo.Linear(_plan.Recipe.OwnerColor));
            Vector3 c0 = P(door - hole - 0.3f, w.Top + 0.32f, 0), c1 = P(door + hole + 0.3f, w.Top + 0.24f, 1.1f);
            b.Box(Vector3.Min(c0, c1), Vector3.Max(c0, c1), Material.Metal, _dark);
        }
        // The roof.
        Vector3 r0 = new(a.X0, h.Roof, a.Z0), r1 = new(a.X1, h.Roof, a.Z0), r2 = new(a.X1, h.Roof, a.Z1), r3 = new(a.X0, h.Roof, a.Z1);
        solid.Quad(r0, r1, r2, r3, Vector3.UnitY);
        b.Quad(r0, r1, r2, r3, Vector3.UnitY, Material.Concrete, _style["roof"]);
        // A slope up to the threshold, so that nobody stumbles.
        Vector3 dn = Compass.Vector(w.Facing), dt = Compass.Vector(w.Facing + 1), step = Geo.Flat(w.At, 0) + dn * (w.Thick / 2);
        float wide = hole + 0.25f;
        Vector3[] near = [step - dt * wide + Vector3.UnitY * Foundation, step + dt * wide + Vector3.UnitY * Foundation, step + dt * wide + Vector3.UnitY * Plan.Sill, step - dt * wide + Vector3.UnitY * Plan.Sill];
        Vector3[] far = [.. near.Select((p, i) => p + dn * 1.8f - (i > 1 ? Vector3.UnitY * 0.35f : default))];
        solid.Block(near, far);
        for (int i = 0; i < 4; i++) { var mid = (near[i] + near[(i + 1) % 4] + far[i] + far[(i + 1) % 4]) / 4; b.Quad(near[i], near[(i + 1) % 4], far[(i + 1) % 4], far[i], mid - (near[0] + near[2] + far[0] + far[2]) / 4, Material.Concrete, _wallHigh * 0.75f); }
    }

    /// <summary>The winch house and the wheel above the lift: seen from afar, this says that something goes down here.</summary>
    private void Tower(Building h)
    {
        var (b, solid) = On("lift_house_tower", null);
        var a = _plan.Room("lift_shaft").Bounds.Metres.Grow(0.5f);
        float y0 = h.Roof, y1 = y0 + 1.9f, y2 = y1 + 4.2f;
        b.Box(a, y0, y1, Material.Shell, _style["shell"] * 0.85f, (1, -1));
        solid.Box(a, y0, y1);
        if (_level < 2) b.Box(a.Grow(0.12f), y1 - 0.12f, y1 + 0.1f, Material.Metal, _dark);
        var m = a.Middle;
        Vector3 Leg(int x, int z, float t) => new(m.X + x * Geo.Lerp(2.4f, 0.9f, t), Geo.Lerp(y1, y2, t), m.Y + z * Geo.Lerp(2.4f, 0.9f, t));
        (int X, int Z)[] corners = [(-1, -1), (1, -1), (1, 1), (-1, 1)];
        for (int i = 0; i < 4; i++)
        {
            var (p, q) = (corners[i], corners[(i + 1) % 4]);
            b.Beam(Leg(p.X, p.Z, 0), Leg(p.X, p.Z, 1), 0.2f, 0.2f, Material.Metal, _steel);
            if (_level < 2) for (int k = 0; k < 2; k++) { b.Beam(Leg(p.X, p.Z, k * 0.5f), Leg(q.X, q.Z, k * 0.5f + 0.5f), 0.09f, 0.09f, Material.Metal, _steel, ends: false); b.Beam(Leg(q.X, q.Z, k * 0.5f), Leg(p.X, p.Z, k * 0.5f + 0.5f), 0.09f, 0.09f, Material.Metal, _steel, ends: false); }
            b.Beam(Leg(p.X, p.Z, 1), Leg(q.X, q.Z, 1), 0.18f, 0.18f, Material.Metal, _steel);
        }
        // The wheel and its rope.
        Vector3 hub = new(m.X, y2 + 0.45f, m.Y);
        const int spokes = 16;
        for (int i = 0; i < spokes; i++)
        {
            Vector3 Rim(int k) => hub + new Vector3(Geo.Cos(k * 2 * Geo.Pi / spokes), Geo.Sin(k * 2 * Geo.Pi / spokes), 0) * 1.1f;
            b.Beam(Rim(i), Rim(i + 1), 0.2f, 0.12f, Material.Metal, _rust, Vector3.UnitZ, false);
            if (i % 2 == 0 && _level < 2) b.Beam(hub, Rim(i), 0.07f, 0.07f, Material.Metal, _rust, Vector3.UnitZ, false);
        }
        b.Round(hub - Vector3.UnitZ * 1.0f, hub + Vector3.UnitZ * 1.0f, 0.12f, 0.12f, 10, Material.Metal, _dark);
        b.Beam(new(m.X - 1.1f, y1, m.Y), new(m.X - 1.1f, hub.Y, m.Y), 0.05f, 0.05f, Material.Metal, _dark, ends: false);
    }

    private void Stack(Sign s)
    {
        var (b, solid) = On(s.Above, null);
        var m = Geo.Flat(s.Foot.Middle, 0);
        Vector3 Y(float y) => m + Vector3.UnitY * y;
        var foot = s.Foot.Grow(-0.25f);
        b.Box(foot, Foundation, 0.9f, Material.Concrete, _wallHigh * 0.8f, (1, -1));
        solid.Box(foot, Foundation, 0.9f);
        solid.Box(Area.Around(s.Foot.Middle, 1.5f, 1.5f), 0.9f, s.Height);
        int bands = 5;
        for (int i = 0; i < bands; i++)
        {
            // Red and white near the top, for whoever flies.
            float t0 = i / (float)bands, t1 = (i + 1) / (float)bands;
            var color = i == bands - 1 ? new Vector3(0.45f, 0.05f, 0.03f) : i == bands - 2 ? new Vector3(0.55f, 0.55f, 0.52f) : _style["shell"] * 0.8f;
            b.Round(Y(Geo.Lerp(0.9f, s.Height, t0)), Y(Geo.Lerp(0.9f, s.Height, t1)), Geo.Lerp(0.85f, 0.6f, t0), Geo.Lerp(0.85f, 0.6f, t1), 18, Material.Paint, color, false);
            if (_level < 2) b.Round(Y(Geo.Lerp(0.9f, s.Height, t0)), Y(Geo.Lerp(0.9f, s.Height, t0) + 0.12f), Geo.Lerp(0.95f, 0.7f, t0), Geo.Lerp(0.95f, 0.7f, t0), 18, Material.Metal, _dark);
        }
        b.Round(Y(s.Height - 0.02f), Y(s.Height + 0.16f), 0.66f, 0.66f, 18, Material.Metal, _dark);
        b.Round(Y(s.Height + 0.16f), Y(s.Height + 0.17f), 0.5f, 0.5f, 14, Material.Metal, _dark * 0.15f);
        if (_level > 0) return;
        for (int i = 0; i < 3; i++) { float a = (i + 0.25f) * 2 * Geo.Pi / 3; Vector3 o = new(Geo.Cos(a), 0, Geo.Sin(a)); b.Beam(Y(s.Height * 0.72f) + o * 0.65f, Y(0.85f) + o * 1.2f, 0.03f, 0.03f, Material.Metal, _dark, ends: false); }
    }
}
