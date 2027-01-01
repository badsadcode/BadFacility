using System.Numerics;

namespace BadFacility.Core;

/// <summary>The surfaces of a style. Each has one set of textures, shared by all rooms.</summary>
public enum Material { Concrete, Panel, Floor, Metal, Paint, Grate, Shell, Glass, Glow, Boards }

/// <summary>Colour is linear and is multiplied with the texture. It also holds the shade in corners.</summary>
public readonly record struct Vertex(Vector3 Position, Vector3 Normal, Vector2 Uv, uint Color)
{
    public static uint Pack(Vector3 c, float alpha = 1)
    {
        static uint B(float v) => (uint)Math.Clamp((int)(v * 255 + 0.5f), 0, 255);
        return B(c.X) | B(c.Y) << 8 | B(c.Z) << 16 | B(alpha) << 24;
    }
}

/// <summary>Triangles of one material, counter-clockwise from the front.</summary>
public sealed class Shape
{
    public List<Vertex> Vertices { get; } = [];
    public List<int> Indices { get; } = [];
    public int Triangles => Indices.Count / 3;
}

/// <summary>Triangles to walk on and bump into. They have a front too, but no colours.</summary>
public sealed class Solid
{
    public List<Vector3> Points { get; } = [];
    public int Count => Points.Count / 3;

    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 front) { Triangle(a, b, c, front); Triangle(a, c, d, front); }
    public void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector3 front)
    {
        if (Vector3.Dot(Vector3.Cross(b - a, c - a), front) < 0) (b, c) = (c, b);
        Points.AddRange([a, b, c]);
    }

    /// <summary>A box along the axes.</summary>
    public void Box(Vector3 min, Vector3 max)
    {
        for (int axis = 0; axis < 3; axis++) foreach (int side in new[] { -1, 1 })
        {
            var (a, b, c, d, n) = MeshBuilder.FaceOf(min, max, axis, side);
            Quad(a, b, c, d, n);
        }
    }
    public void Box(Area foot, float bottom, float top) => Box(new(foot.X0, bottom, foot.Z0), new(foot.X1, top, foot.Z1));

    /// <summary>Six-sided block between two rectangles, each given as four corners in the same order.</summary>
    public void Block(Vector3[] low, Vector3[] high)
    {
        var middle = (low.Aggregate((a, b) => a + b) + high.Aggregate((a, b) => a + b)) / 8;
        void Side(Vector3 a, Vector3 b, Vector3 c, Vector3 d) => Quad(a, b, c, d, (a + b + c + d) / 4 - middle);
        Side(low[0], low[1], low[2], low[3]);
        Side(high[0], high[1], high[2], high[3]);
        for (int i = 0; i < 4; i++) Side(low[i], low[(i + 1) % 4], high[(i + 1) % 4], high[i]);
    }
}

/// <summary>
/// Builds the drawn triangles of one part. Textures are laid on in metres of the world, so panels and tiles line up from one piece to the
/// next without anybody caring about it.
/// </summary>
public sealed class MeshBuilder(int level)
{
    public SortedDictionary<Material, Shape> Shapes { get; } = [];
    /// <summary>0 is the closest. Coarser levels leave out small things.</summary>
    public int Level { get; } = level;
    /// <summary>How much light a point gets from its surroundings, 0 to 1. Set by whoever knows the room.</summary>
    public Func<Vector3, Vector3, float> Shade { get; set; } = (_, _) => 1;
    /// <summary>Moving parts are built around their own origin, but should have their texture and shade as in the world.</summary>
    public int Triangles => Shapes.Values.Sum(s => s.Triangles);

    /// <summary>How many metres one picture covers.</summary>
    public static float Tile(Material m) => m switch { Material.Concrete => 3, Material.Panel => 2, Material.Floor => 4, Material.Grate => 0.5f, Material.Shell => 1.5f, Material.Boards => 3, _ => 1 };

    private Shape Of(Material m) => Shapes.TryGetValue(m, out var s) ? s : Shapes[m] = new();

    /// <summary>Texture coordinates for a point on a face with this normal: from above for floors, along the wall for walls.</summary>
    private static Vector2 Uv(Vector3 p, Vector3 n, Material m)
    {
        float t = Tile(m);
        if (MathF.Abs(n.Y) > 0.9f) return new(p.X / t, p.Z / t);
        var side = Geo.Normal(new(n.Z, 0, -n.X));
        return new(Vector3.Dot(p, side) / t, -p.Y / t);
    }

    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 front, Material m, Vector3 color) => Quad(a, b, c, d, front, m, color, color, color, color);

    /// <summary>A flat face with four corners in order, each with its own colour. Front only says which side is seen.</summary>
    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 front, Material m, Vector3 ca, Vector3 cb, Vector3 cc, Vector3 cd)
    {
        var n = Vector3.Cross(b - a, c - a);
        if (n.LengthSquared() < 1e-12f) n = Vector3.Cross(c - a, d - a);
        if (Vector3.Dot(n, front) < 0) { (b, d, cb, cd) = (d, b, cd, cb); n = -n; }
        n = Geo.Normal(n);
        var s = Of(m);
        int first = s.Vertices.Count;
        Span<float> light = stackalloc float[4];
        int i = 0;
        foreach (var (p, color) in new[] { (a, ca), (b, cb), (c, cc), (d, cd) }) { light[i] = Shade(p, n); s.Vertices.Add(new(p, n, Uv(p, n, m), Vertex.Pack(color * light[i++]))); }
        // The diagonal between the brighter pair keeps the shade of corners smooth.
        if (light[0] + light[2] >= light[1] + light[3]) s.Indices.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
        else s.Indices.AddRange([first + 1, first + 2, first + 3, first + 1, first + 3, first]);
    }

    /// <summary>Changes the last points that were added, for walls that are round although each piece is flat.</summary>
    public void Bend(Material m, int count, Func<Vertex, Vertex> how)
    {
        var points = Of(m).Vertices;
        for (int i = points.Count - count; i < points.Count; i++) points[i] = how(points[i]);
    }

    public void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector3 front, Material m, Vector3 color)
    {
        var n = Vector3.Cross(b - a, c - a);
        if (Vector3.Dot(n, front) < 0) { (b, c) = (c, b); n = -n; }
        n = Geo.Normal(n);
        var s = Of(m);
        int first = s.Vertices.Count;
        foreach (var p in new[] { a, b, c }) s.Vertices.Add(new(p, n, Uv(p, n, m), Vertex.Pack(color * Shade(p, n))));
        s.Indices.AddRange([first, first + 1, first + 2]);
    }

    /// <summary>The corners and the normal of one side of a box.</summary>
    public static (Vector3 A, Vector3 B, Vector3 C, Vector3 D, Vector3 Normal) FaceOf(Vector3 min, Vector3 max, int axis, int side)
    {
        int u = (axis + 1) % 3, v = (axis + 2) % 3;
        Vector3 a = min, n = Vector3.Zero;
        a[axis] = side > 0 ? max[axis] : min[axis];
        n[axis] = side;
        Vector3 b = a, c = a, d = a;
        b[u] = max[u]; c[u] = max[u]; c[v] = max[v]; d[v] = max[v];
        return (a, b, c, d, n);
    }

    /// <summary>A box along the axes. Faces listed in <paramref name="without"/> as (axis, side) are left out, because nobody sees them.</summary>
    public void Box(Vector3 min, Vector3 max, Material m, Vector3 color, params (int, int)[] without)
    {
        for (int axis = 0; axis < 3; axis++) foreach (int side in new[] { -1, 1 })
        {
            if (without.Contains((axis, side))) continue;
            var (a, b, c, d, n) = FaceOf(min, max, axis, side);
            Quad(a, b, c, d, n, m, color);
        }
    }
    public void Box(Area foot, float bottom, float top, Material m, Vector3 color, params (int, int)[] without) => Box(new(foot.X0, bottom, foot.Z0), new(foot.X1, top, foot.Z1), m, color, without);

    /// <summary>A bar from one point to another. Up says which way its height points.</summary>
    public void Beam(Vector3 from, Vector3 to, float width, float height, Material m, Vector3 color, Vector3? up = null, bool ends = true)
    {
        var way = Geo.Normal(to - from);
        var top = up ?? (MathF.Abs(way.Y) > 0.95f ? Vector3.UnitX : Vector3.UnitY);
        var side = Geo.Normal(Vector3.Cross(way, top));
        top = Vector3.Cross(side, way);
        Vector3 s = side * (width / 2), t = top * (height / 2);
        Vector3[] ring = [-s - t, s - t, s + t, -s + t];
        for (int i = 0; i < 4; i++) { Vector3 a = ring[i], b = ring[(i + 1) % 4]; Quad(from + a, from + b, to + b, to + a, a + b, m, color); }
        if (!ends) return;
        Quad(from + ring[0], from + ring[1], from + ring[2], from + ring[3], -way, m, color);
        Quad(to + ring[0], to + ring[1], to + ring[2], to + ring[3], way, m, color);
    }

    /// <summary>A round bar, tube or cone.</summary>
    public void Round(Vector3 from, Vector3 to, float r0, float r1, int sides, Material m, Vector3 color, bool ends = true)
    {
        if (Level == 1) sides = Math.Max(5, sides * 2 / 3);
        if (Level >= 2) sides = Math.Max(4, sides / 2);
        var way = Geo.Normal(to - from);
        var u = Geo.Normal(Vector3.Cross(way, MathF.Abs(way.Y) > 0.9f ? Vector3.UnitX : Vector3.UnitY));
        var v = Vector3.Cross(way, u);
        var s = Of(m);
        float tile = Tile(m), long_ = Vector3.Distance(from, to), around = 2 * Geo.Pi * MathF.Max(r0, r1);
        int first = s.Vertices.Count;
        for (int i = 0; i <= sides; i++)
        {
            float a = i * 2 * Geo.Pi / sides;
            var n = u * Geo.Cos(a) + v * Geo.Sin(a);
            foreach (var (p, r, w) in new[] { (from, r0, 0f), (to, r1, long_) }) { var at = p + n * r; s.Vertices.Add(new(at, n, new(around * i / sides / tile, w / tile), Vertex.Pack(color * Shade(at, n)))); }
        }
        for (int i = 0; i < sides; i++) { int k = first + i * 2; s.Indices.AddRange([k, k + 2, k + 3, k, k + 3, k + 1]); }
        if (!ends) return;
        for (int i = 0; i < sides; i++)
        {
            Vector3 P(int k, float r) => (u * Geo.Cos(k * 2 * Geo.Pi / sides) + v * Geo.Sin(k * 2 * Geo.Pi / sides)) * r;
            if (r0 > 0.001f) Triangle(from, from + P(i, r0), from + P(i + 1, r0), -way, m, color);
            if (r1 > 0.001f) Triangle(to, to + P(i, r1), to + P(i + 1, r1), way, m, color);
        }
    }

    /// <summary>A pipe through several points, with a flange at each bend.</summary>
    public void Pipe(IReadOnlyList<Vector3> line, float radius, Material m, Vector3 color, int sides = 10)
    {
        for (int i = 1; i < line.Count; i++)
        {
            Round(line[i - 1], line[i], radius, radius, sides, m, color, false);
            var way = Geo.Normal(line[i] - line[i - 1]);
            if (i < line.Count - 1) { Round(line[i] - way * radius * 1.6f, line[i] + way * radius * 1.3f, radius * 1.3f, radius * 1.3f, sides, m, color); var next = Geo.Normal(line[i + 1] - line[i]); Round(line[i] - next * radius * 1.3f, line[i] + next * radius * 1.6f, radius * 1.3f, radius * 1.3f, sides, m, color); }
        }
    }
}
