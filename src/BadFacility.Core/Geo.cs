using System.Numerics;

namespace BadFacility.Core;

/// <summary>
/// Small maths helpers. Sine and power are our own, because those of the platform may differ in the last digit from one computer to the
/// next, and a seed should give the same place everywhere.
/// </summary>
public static class Geo
{
    public const float Pi = 3.14159265f;

    public static float Lerp(float a, float b, float t) => a + (b - a) * t;
    public static float Smooth(float from, float to, float v) { float t = Math.Clamp((v - from) / (to - from), 0, 1); return t * t * (3 - 2 * t); }

    /// <summary>Sine from a polynomial, good to about 0.000004.</summary>
    public static float Sin(float a)
    {
        double turns = a / (2 * Math.PI);
        double x = (turns - Math.Floor(turns + 0.5)) * 2 * Math.PI; // -pi to pi
        if (x > Math.PI / 2) x = Math.PI - x;
        if (x < -Math.PI / 2) x = -Math.PI - x;
        double s = x * x;
        return (float)(x * (1 + s * (-1.0 / 6 + s * (1.0 / 120 + s * (-1.0 / 5040 + s * (1.0 / 362880 - s / 39916800))))));
    }
    public static float Cos(float a) => Sin(a + Pi / 2);

    /// <summary>From an sRGB colour such as 0xC8641E to linear light.</summary>
    public static Vector3 Linear(int hex) => new(ToLinear((hex >> 16 & 255) / 255f), ToLinear((hex >> 8 & 255) / 255f), ToLinear((hex & 255) / 255f));
    public static Vector3 Linear(string hex) => Linear(Convert.ToInt32(hex.TrimStart('#'), 16));

    /// <summary>A close fit of the sRGB curve that needs no power function.</summary>
    public static float ToLinear(float c) => c <= 0.04045f ? c / 12.92f : c * (c * (c * 0.305306011f + 0.682171111f) + 0.012522878f);
    /// <summary>The way back, found by halving. Only used while painting textures.</summary>
    public static float ToSrgb(float v)
    {
        float low = 0, high = 1;
        for (int i = 0; i < 14; i++) { float mid = (low + high) / 2; if (ToLinear(mid) < v) low = mid; else high = mid; }
        return (low + high) / 2;
    }

    public static Vector3 Normal(Vector3 v) { float l = MathF.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z); return l < 1e-9f ? Vector3.UnitY : new(v.X / l, v.Y / l, v.Z / l); }
    public static Vector3 Flat(Vector2 v, float y) => new(v.X, y, v.Y);
}

/// <summary>Random numbers from a seed. Every use has its own name, so a new one does not change the others.</summary>
public sealed class Rng(ulong seed)
{
    private ulong _state = Mix(seed + 0x9E3779B97F4A7C15);

    public static ulong Mix(ulong v)
    {
        v = (v ^ (v >> 30)) * 0xBF58476D1CE4E5B9;
        v = (v ^ (v >> 27)) * 0x94D049BB133111EB;
        return v ^ (v >> 31);
    }

    public static ulong Key(ulong seed, string name)
    {
        ulong hash = seed ^ 0xCBF29CE484222325;
        foreach (char c in name) hash = (hash ^ c) * 0x100000001B3;
        return Mix(hash);
    }

    public static Rng For(ulong seed, string name) => new(Key(seed, name));

    public float Next() => ((_state = Mix(_state + 0x9E3779B97F4A7C15)) >> 40) / (float)(1 << 24);
    public float Between(float min, float max) => min + (max - min) * Next();
    /// <summary>A whole number, both ends included.</summary>
    public int Whole(int min, int max) => min + Math.Min((int)(Next() * (max - min + 1)), max - min);
    public bool Chance(float share) => Next() < share;
    public T Pick<T>(IReadOnlyList<T> from) => from[Whole(0, from.Count - 1)];
    /// <summary>
    /// Picks one by lot, so that the choice stays the same when other candidates come or go. <paramref name="mark"/> tells them apart.
    /// </summary>
    public static T Steady<T>(ulong seed, string name, IEnumerable<T> from, Func<T, (int, int, int)> mark)
    {
        ulong key = Key(seed, name);
        return from.MinBy(t => { var (a, b, c) = mark(t); return Mix(Mix(Mix(key ^ (uint)a) + (uint)b) + (uint)c); })!;
    }
    public void Shuffle<T>(IList<T> list) { for (int i = list.Count - 1; i > 0; i--) { int j = Whole(0, i); (list[i], list[j]) = (list[j], list[i]); } }
}

/// <summary>Smooth noise from 0 to 1, the same everywhere for the same seed.</summary>
public static class Noise
{
    public static uint Hash(int x, int y, int z, int seed)
    {
        uint h = (uint)x * 0x27D4EB2D ^ (uint)y * 0x165667B1 ^ (uint)z * 0x9E3779B1 ^ (uint)seed * 0x85EBCA77;
        h = (h ^ (h >> 15)) * 0x85EBCA6B;
        h = (h ^ (h >> 13)) * 0xC2B2AE35;
        return h ^ (h >> 16);
    }
    public static float Random(int x, int y, int z, int seed) => (Hash(x, y, z, seed) & 0xFFFFFF) / (float)0xFFFFFF;

    public static float At(Vector3 p, int seed)
    {
        int x = (int)MathF.Floor(p.X), y = (int)MathF.Floor(p.Y), z = (int)MathF.Floor(p.Z);
        float u = Geo.Smooth(0, 1, p.X - x), v = Geo.Smooth(0, 1, p.Y - y), w = Geo.Smooth(0, 1, p.Z - z);
        float C(int i, int j, int k) => Random(x + i, y + j, z + k, seed);
        float Side(int k) => Geo.Lerp(Geo.Lerp(C(0, 0, k), C(1, 0, k), u), Geo.Lerp(C(0, 1, k), C(1, 1, k), u), v);
        return Geo.Lerp(Side(0), Side(1), w);
    }

    /// <summary>Noise in a picture that repeats after <paramref name="period"/> grains in both directions.</summary>
    public static float Tiled(float x, float y, int period, int seed)
    {
        int i = (int)MathF.Floor(x), j = (int)MathF.Floor(y);
        float u = Geo.Smooth(0, 1, x - i), v = Geo.Smooth(0, 1, y - j);
        float C(int a, int b) => Random(((i + a) % period + period) % period, ((j + b) % period + period) % period, 0, seed);
        return Geo.Lerp(Geo.Lerp(C(0, 0), C(1, 0), u), Geo.Lerp(C(0, 1), C(1, 1), u), v);
    }

    /// <summary>Several grains on top of each other. <paramref name="x"/> and <paramref name="y"/> run from 0 to 1 over the picture.</summary>
    public static float Cloud(float x, float y, int period, int seed, int octaves = 4)
    {
        float sum = 0, weight = 0.5f, total = 0;
        for (int i = 0; i < octaves; i++, period *= 2, weight *= 0.5f) { sum += Tiled(x * period, y * period, period, seed + i * 17) * weight; total += weight; }
        return sum / total;
    }
}
