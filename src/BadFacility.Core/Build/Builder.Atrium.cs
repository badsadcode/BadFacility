using System.Numerics;

namespace BadFacility.Core;

/// <summary>What hangs in an atrium besides its balconies: bridges with a walk around the machine, and the small platforms below the ladders.</summary>
public sealed partial class Builder
{
    /// <summary>
    /// Two bridges that run from opposite sides of the balcony to a walk around the machine. The walk has ten sides, and two of them are
    /// where the bridges begin.
    /// </summary>
    private void Bridge(Fixture f)
    {
        const int sides = 10;
        var r = f.Room;
        var (b, solid) = On(r);
        float top = r.Floor + f.Above;
        Vector3 along = Compass.Vector(f.Facing), across = Compass.Vector(f.Facing + 1), middle = Geo.Flat(r.Middle, top), up = Vector3.UnitY;
        // Both are distances from the middle to the middle of a side.
        float inner = _plan.Fixtures.First(m => m.Room == r && m.Machine).Core + 0.2f, outer = inner + Planner.WalkWidth, half = Planner.BridgeWidth / 2;
        Vector3 Corner(int i, float far)
        {
            float a = (i - 0.5f) * 2 * Geo.Pi / sides;
            return middle + (along * Geo.Cos(a) + across * Geo.Sin(a)) * (far / Geo.Cos(Geo.Pi / sides));
        }
        for (int i = 0; i < sides; i++)
        {
            Vector3 a = Corner(i, inner), c = Corner(i + 1, inner), d = Corner(i + 1, outer), e = Corner(i, outer);
            Grating(b, solid, [a, c, d, e], f.Height);
            Rail(b, solid, a + (e - a) * 0.03f, c + (d - c) * 0.03f);
            Vector3 p = e + (a - e) * 0.03f, q = d + (c - d) * 0.03f;
            if (i % (sides / 2) != 0) Rail(b, solid, p, q);
            else
            {
                // Beside the bridge a little of the edge is left.
                Vector3 m = (p + q) / 2, way = Geo.Normal(q - p);
                Rail(b, solid, p, m - way * half);
                Rail(b, solid, m + way * half, q);
            }
            // It rests on the machine.
            if (_level < 2) b.Beam(e + (a - e) * 0.1f - up * f.Height, middle + (a - middle) * 0.8f - up * 1.3f, 0.09f, 0.12f, Material.Metal, _dark);
        }
        float edge = Planner.RingEdge(r);
        foreach (int s in new[] { -1, 1 })
        {
            Vector3 near = middle + along * (s * outer), far = middle + along * (s * edge), side = across * half;
            Grating(b, solid, [near - side, near + side, far + side, far - side], f.Height);
            foreach (int k in new[] { -1, 1 })
            {
                Vector3 line = side * (k * 0.97f);
                Rail(b, solid, near + line, far + line);
                // A girder under each edge.
                b.Beam(near + line - up * 0.2f, far + line - up * 0.2f, 0.08f, 0.22f, Material.Metal, _dark, up);
            }
        }
    }

    /// <summary>A platform that a balcony holds out over the hole. A ladder to the next balcony begins on it.</summary>
    private void Perch(Fixture f)
    {
        var (b, solid) = On(f.Room);
        float top = f.Room.Floor + f.Above;
        Vector3 inward = -Compass.Vector(f.Facing), side = Compass.Vector(f.Facing + 1) * (Planner.PerchWidth / 2), o = Geo.Flat(f.Foot.Middle, top), deep = inward * (Planner.PerchDepth / 2), up = Vector3.UnitY;
        Vector3 a = o - deep - side, c = o - deep + side, d = o + deep + side, e = o + deep - side;
        Grating(b, solid, [a, c, d, e], f.Height);
        Vector3 s = side * 0.03f, t = deep * 0.03f;
        Rail(b, solid, a + s, e + s - t);
        Rail(b, solid, e + s - t, d - s - t);
        Rail(b, solid, d - s - t, c - s);
        if (_level < 2) foreach (var (edge, back) in new[] { (e, a), (d, c) }) b.Beam(edge - up * f.Height, back - up * 1.2f - deep * 0.05f, 0.08f, 0.1f, Material.Metal, _dark);
    }

    /// <summary>A piece of floor made of grating, with a steel edge. Its four corners are given at the height one walks on.</summary>
    private void Grating(MeshBuilder b, Solid solid, Vector3[] corners, float thick)
    {
        Vector3 down = Vector3.UnitY * thick, a = corners[0], c = corners[1], d = corners[2], e = corners[3], middle = (a + c + d + e) / 4;
        solid.Block([.. corners.Select(p => p - down)], corners);
        b.Quad(a, c, d, e, Vector3.UnitY, Material.Grate, _steel);
        if (_level < 2) b.Quad(a - down * 0.05f, c - down * 0.05f, d - down * 0.05f, e - down * 0.05f, -Vector3.UnitY, Material.Grate, _steel * 0.8f);
        for (int i = 0; i < 4; i++)
        {
            Vector3 p = corners[i], q = corners[(i + 1) % 4], way = ((p + q) / 2 - middle) with { Y = 0 };
            foreach (int s in new[] { 1, -1 }) b.Quad(p - down, q - down, q, p, way * s, Material.Metal, _dark);
        }
    }
}
