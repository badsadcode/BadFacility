using System.Numerics;

namespace BadFacility.Core;

/// <summary>Triangles sorted into columns of one metre, so that asking what is near stays cheap.</summary>
public sealed class Soup
{
    private const float Column = 1;
    private readonly record struct Triangle(Vector3 A, Vector3 B, Vector3 C, Vector3 Normal);
    private readonly List<Triangle> _all = [];
    private readonly Dictionary<(int, int), List<int>> _columns = [];
    private int[] _seen = [];
    private int _question;

    public int Count => _all.Count;
    public Vector3 Min { get; private set; } = new(float.MaxValue);
    public Vector3 Max { get; private set; } = new(float.MinValue);

    public void Add(Solid s, Vector3 shift = default) { for (int i = 0; i < s.Points.Count; i += 3) Add(s.Points[i] + shift, s.Points[i + 1] + shift, s.Points[i + 2] + shift); }

    public void Add(Solid s, Func<Vector3, Vector3> to) { for (int i = 0; i < s.Points.Count; i += 3) Add(to(s.Points[i]), to(s.Points[i + 1]), to(s.Points[i + 2])); }

    private void Add(Vector3 a, Vector3 b, Vector3 c)
    {
        var n = Vector3.Cross(b - a, c - a);
        if (n.LengthSquared() < 1e-12f) return;
        Vector3 min = Vector3.Min(a, Vector3.Min(b, c)), max = Vector3.Max(a, Vector3.Max(b, c));
        (Min, Max) = (Vector3.Min(Min, min), Vector3.Max(Max, max));
        for (int x = At(min.X); x <= At(max.X); x++) for (int z = At(min.Z); z <= At(max.Z); z++)
        {
            if (!_columns.TryGetValue((x, z), out var list)) _columns[(x, z)] = list = [];
            list.Add(_all.Count);
        }
        _all.Add(new(a, b, c, Geo.Normal(n)));
    }

    private static int At(float v) => (int)MathF.Floor(v / Column);

    /// <summary>Each triangle near a box once.</summary>
    private IEnumerable<int> Near(Vector3 min, Vector3 max)
    {
        if (_seen.Length != _all.Count) _seen = new int[_all.Count];
        int question = ++_question;
        for (int x = At(min.X); x <= At(max.X); x++) for (int z = At(min.Z); z <= At(max.Z); z++)
        {
            if (!_columns.TryGetValue((x, z), out var list)) continue;
            foreach (int i in list)
            {
                if (_seen[i] == question) continue;
                _seen[i] = question;
                var t = _all[i];
                if (MathF.Max(t.A.Y, MathF.Max(t.B.Y, t.C.Y)) < min.Y || MathF.Min(t.A.Y, MathF.Min(t.B.Y, t.C.Y)) > max.Y) continue;
                yield return i;
            }
        }
    }

    /// <summary>All places where a vertical line meets a triangle: how high, and whether it is a floor (up) or a ceiling.</summary>
    public List<(float Y, float Up)> Heights(float x, float z)
    {
        var hits = new List<(float, float)>();
        if (!_columns.TryGetValue((At(x), At(z)), out var list)) return hits;
        foreach (int i in list)
        {
            var (a, b, c, n) = _all[i];
            if (MathF.Abs(n.Y) < 1e-3f) continue;
            float d = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
            float u = ((b.Z - c.Z) * (x - c.X) + (c.X - b.X) * (z - c.Z)) / d, v = ((c.Z - a.Z) * (x - c.X) + (a.X - c.X) * (z - c.Z)) / d;
            if (u >= -1e-5f && v >= -1e-5f && u + v <= 1 + 1e-5f) hits.Add((u * a.Y + v * b.Y + (1 - u - v) * c.Y, n.Y));
        }
        hits.Sort();
        return hits;
    }

    /// <summary>How far a line goes until it meets a triangle, and whether it meets its front.</summary>
    public (float Distance, bool Front) Ray(Vector3 from, Vector3 way, float most)
    {
        float best = most;
        bool front = true;
        var to = from + way * most;
        foreach (int i in Near(Vector3.Min(from, to), Vector3.Max(from, to)))
        {
            var (a, b, c, n) = _all[i];
            float slope = Vector3.Dot(n, way);
            if (MathF.Abs(slope) < 1e-7f) continue;
            float t = Vector3.Dot(n, a - from) / slope;
            if (t < 0 || t >= best) continue;
            var p = from + way * t;
            const float edge = -1e-5f;
            if (Vector3.Dot(Vector3.Cross(b - a, p - a), n) < edge || Vector3.Dot(Vector3.Cross(c - b, p - b), n) < edge || Vector3.Dot(Vector3.Cross(a - c, p - c), n) < edge) continue;
            (best, front) = (t, slope < 0);
        }
        return (best, front);
    }

    /// <summary>How close an upright line comes to any triangle, up to <paramref name="most"/>.</summary>
    public float Closest(Vector3 low, float height, float most)
    {
        float best = most;
        var high = low + Vector3.UnitY * height;
        foreach (int i in Near(low - new Vector3(most), high + new Vector3(most)))
        {
            Between(low, high, _all[i], out var p, out var q);
            best = MathF.Min(best, Vector3.Distance(p, q));
        }
        return best;
    }

    /// <summary>
    /// How far it is to the nearest wall beside a point, seen from above. Only what lies between two heights over the point counts, so
    /// that neither a floor nor the top of a door makes a way narrow.
    /// </summary>
    public float Beside(Vector3 feet, float from, float to, float most)
    {
        float best = most, low = feet.Y + from, high = feet.Y + to;
        Span<Vector3> face = stackalloc Vector3[5], cut = stackalloc Vector3[5];
        foreach (int i in Near(new(feet.X - most, low, feet.Z - most), new(feet.X + most, high, feet.Z + most)))
        {
            var t = _all[i];
            if (MathF.Abs(t.Normal.Y) > WalkMap.Steepest) continue;
            // Cut off what is below and above.
            (face[0], face[1], face[2]) = (t.A, t.B, t.C);
            int n = Cut(face, 3, cut, low, 1);
            n = Cut(cut, n, face, high, -1);
            for (int k = 0; k < n; k++)
            {
                Vector2 a = new(face[k].X - feet.X, face[k].Z - feet.Z), b = new(face[(k + 1) % n].X - feet.X, face[(k + 1) % n].Z - feet.Z), way = b - a;
                float s = way.LengthSquared() < 1e-9f ? 0 : Math.Clamp(-Vector2.Dot(a, way) / way.LengthSquared(), 0, 1);
                best = MathF.Min(best, (a + way * s).Length());
            }
        }
        return best;

        static int Cut(ReadOnlySpan<Vector3> of, int count, Span<Vector3> into, float y, int side)
        {
            int n = 0;
            for (int k = 0; k < count; k++)
            {
                Vector3 a = of[k], b = of[(k + 1) % count];
                float da = (a.Y - y) * side, db = (b.Y - y) * side;
                if (da >= 0) into[n++] = a;
                if (da >= 0 != db >= 0) into[n++] = Vector3.Lerp(a, b, da / (da - db));
            }
            return n;
        }
    }

    /// <summary>Moves a capsule out of everything it touches. Returns whether it stands on something.</summary>
    public bool Push(ref Vector3 feet, float radius, float height)
    {
        bool stands = false;
        for (int pass = 0; pass < 4; pass++)
        {
            bool moved = false;
            foreach (int i in Near(feet - new Vector3(radius, 0, radius), feet + new Vector3(radius, height, radius)).ToList())
            {
                var t = _all[i];
                Vector3 low = feet + Vector3.UnitY * radius, high = feet + Vector3.UnitY * MathF.Max(height - radius, radius + 0.001f);
                Between(low, high, t, out var p, out var q);
                var away = p - q;
                float d = away.Length();
                if (d >= radius) continue;
                // On the line itself there is no direction, so the front of the triangle has to do.
                var n = d < 1e-5f ? t.Normal : away / d;
                feet += n * (radius - d);
                if (n.Y > WalkMap.Steepest) stands = true;
                moved = true;
            }
            if (!moved) break;
        }
        return stands;
    }

    /// <summary>The closest points of an upright line and a triangle.</summary>
    private static void Between(Vector3 low, Vector3 high, Triangle t, out Vector3 onLine, out Vector3 onTriangle)
    {
        // Where the line goes through the triangle, they touch.
        float slope = t.Normal.Y;
        if (MathF.Abs(slope) > 1e-6f)
        {
            float y = low.Y + Vector3.Dot(t.Normal, t.A - low) / slope;
            var p = low with { Y = y };
            if (y >= low.Y && y <= high.Y && Vector3.DistanceSquared(p, OnTriangle(p, t)) < 1e-10f) { onLine = onTriangle = p; return; }
        }
        (onLine, onTriangle) = (low, OnTriangle(low, t));
        float best = Vector3.DistanceSquared(onLine, onTriangle);
        var top = OnTriangle(high, t);
        if (Vector3.DistanceSquared(high, top) < best) { best = Vector3.DistanceSquared(high, top); (onLine, onTriangle) = (high, top); }
        foreach (var (a, b) in new[] { (t.A, t.B), (t.B, t.C), (t.C, t.A) })
        {
            Lines(low, high, a, b, out var p, out var q);
            float d = Vector3.DistanceSquared(p, q);
            if (d < best) { best = d; (onLine, onTriangle) = (p, q); }
        }
    }

    private static Vector3 OnTriangle(Vector3 p, Triangle t)
    {
        Vector3 ab = t.B - t.A, ac = t.C - t.A, ap = p - t.A;
        float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0 && d2 <= 0) return t.A;
        var bp = p - t.B;
        float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0 && d4 <= d3) return t.B;
        float vc = d1 * d4 - d3 * d2;
        if (vc <= 0 && d1 >= 0 && d3 <= 0) return t.A + ab * (d1 / (d1 - d3));
        var cp = p - t.C;
        float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0 && d5 <= d6) return t.C;
        float vb = d5 * d2 - d1 * d6;
        if (vb <= 0 && d2 >= 0 && d6 <= 0) return t.A + ac * (d2 / (d2 - d6));
        float va = d3 * d6 - d5 * d4;
        if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) return t.B + (t.C - t.B) * ((d4 - d3) / (d4 - d3 + (d5 - d6)));
        float all = 1 / (va + vb + vc);
        return t.A + ab * (vb * all) + ac * (vc * all);
    }

    private static void Lines(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out Vector3 c1, out Vector3 c2)
    {
        Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
        float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r), c = Vector3.Dot(d1, r), b = Vector3.Dot(d1, d2), den = a * e - b * b;
        float s = den > 1e-9f ? Math.Clamp((b * f - c * e) / den, 0, 1) : 0, t = (b * s + f) / e;
        if (t < 0) { t = 0; s = Math.Clamp(-c / a, 0, 1); } else if (t > 1) { t = 1; s = Math.Clamp((b - c) / a, 0, 1); }
        (c1, c2) = (p1 + d1 * s, p2 + d2 * t);
    }
}
