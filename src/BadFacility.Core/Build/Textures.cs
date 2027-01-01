using System.Collections.Concurrent;
using System.Numerics;

namespace BadFacility.Core;

/// <summary>
/// The painted surfaces. Each picture repeats without a seam and is bright and nearly grey, because the colour comes from the vertices.
/// They are the same for all seeds, so a game that loads several stations keeps them once.
/// </summary>
public sealed record TextureSet(Image Color, Image Normal, Image Orm)
{
    /// <param name="High">Height of the surface in metres.</param>
    private readonly record struct Point(float High, Vector3 Color, float Rough, float Metal, float Alpha = 1);

    private static readonly ConcurrentDictionary<(Material, int), Lazy<TextureSet>> Known = new();

    /// <summary>Glass and lamps have none.</summary>
    public static TextureSet? For(Material m, int size) => m is Material.Glass or Material.Glow ? null : Known.GetOrAdd((m, size), k => new(() => Paint(k.Item1, k.Item2))).Value;

    private static TextureSet Paint(Material m, int size)
    {
        Image color = new(size, size), normal = new(size, size), orm = new(size, size);
        var points = new Point[size * size];
        Parallel.For(0, size, y => { for (int x = 0; x < size; x++) points[y * size + x] = At(m, (x + 0.5f) / size, (y + 0.5f) / size); });
        float pixel = MeshBuilder.Tile(m) / size;
        Parallel.For(0, size, y =>
        {
            for (int x = 0; x < size; x++)
            {
                float High(int dx, int dy) => points[((y + dy + size) % size) * size + (x + dx + size) % size].High;
                var p = points[y * size + x];
                // Green points up the picture, as glTF wants it.
                var n = Geo.Normal(new((High(-1, 0) - High(1, 0)) / (2 * pixel), (High(0, 1) - High(0, -1)) / (2 * pixel), 1));
                float around = (High(-3, 0) + High(3, 0) + High(0, -3) + High(0, 3)) / 4, hollow = Math.Clamp(1 - (around - p.High) * 90, 0.35f, 1);
                color.Set(x, y, new(Geo.ToSrgb(p.Color.X), Geo.ToSrgb(p.Color.Y), Geo.ToSrgb(p.Color.Z)), p.Alpha);
                normal.Set(x, y, n * 0.5f + new Vector3(0.5f));
                orm.Set(x, y, new(hollow, p.Rough, p.Metal));
            }
        });
        return new(color, normal, orm);
    }

    /// <summary>How close a value is to a line that comes back every <paramref name="every"/>, 1 on the line and 0 beyond its half width.</summary>
    private static float Line(float v, float every, float half) { float d = MathF.Abs(v / every - MathF.Floor(v / every + 0.5f)) * every; return 1 - Geo.Smooth(half * 0.5f, half, d); }

    /// <param name="u">0 to 1 across the picture.</param>
    /// <param name="v">0 to 1 down the picture.</param>
    private static Point At(Material m, float u, float v)
    {
        float big = Noise.Cloud(u, v, 3, 11), fine = Noise.Cloud(u, v, 24, 23), grain = Noise.Tiled(u * 256, v * 256, 256, 31);
        Vector3 Grey(float g) => new(g);
        switch (m)
        {
            case Material.Concrete:
            {
                // 3 m: poured in boards of 1.5 m, with small holes where air was.
                float x = u * 3, y = v * 3, seam = MathF.Max(Line(x, 1.5f, 0.012f), Line(y, 1.5f, 0.012f));
                float pore = Geo.Smooth(0.84f, 0.90f, Noise.Tiled(u * 200, v * 200, 200, 5)) * Geo.Smooth(0.45f, 0.62f, Noise.Cloud(u, v, 5, 8, 2)) * 0.7f;
                float runs = Noise.Tiled(u * 40, v * 2, 40, 41) * Geo.Smooth(0.4f, 0.75f, Noise.Cloud(u, v, 4, 43, 2));
                float g = 0.72f + (big - 0.5f) * 0.32f + (fine - 0.5f) * 0.22f + (grain - 0.5f) * 0.05f - seam * 0.22f - pore * 0.3f - runs * 0.10f;
                return new(fine * 0.003f + grain * 0.0006f - seam * 0.006f - pore * 0.004f, new Vector3(1, 0.985f, 0.95f) * g, 0.92f - big * 0.08f, 0);
            }
            case Material.Boards:
            {
                // 3 m: concrete that was poured against rough boards 15 cm wide. Each board left its grain, its edge and its own shade.
                float y = v * 3, x = u * 3, board = MathF.Floor(v * 20), shift = Noise.Random((int)board, 0, 0, 51), edge = Line(y, 0.15f, 0.010f);
                float butt = Line(x + shift * 3, 1.5f, 0.007f), deep = Noise.Random((int)board, 1, 0, 53), tone = Noise.Random((int)board, 2, 0, 57);
                float along = MathF.Abs(2 * (u + shift - MathF.Floor(u + shift)) - 1); // there and back again, so the grain has no seam
                float veins = Noise.Tiled(along * 4 + board * 3, v * 240, 240, 59), fibre = Noise.Tiled(along * 14 + board * 5, v * 480, 480, 67);
                float hole = Geo.Smooth(0.030f, 0.022f, MathF.Sqrt(MathF.Pow(x - MathF.Round(x / 1.5f) * 1.5f, 2) + MathF.Pow(y - 0.75f - MathF.Round((y - 0.75f) / 1.5f) * 1.5f, 2)));
                float runs = Noise.Tiled(u * 40, v * 2, 40, 41) * Geo.Smooth(0.4f, 0.75f, Noise.Cloud(u, v, 4, 43, 2));
                float g = 0.70f + (big - 0.5f) * 0.28f + (tone - 0.5f) * 0.14f + (veins - 0.5f) * 0.12f + (fibre - 0.5f) * 0.05f - edge * 0.16f - butt * 0.14f - hole * 0.35f - runs * 0.10f;
                return new(deep * 0.004f + veins * 0.0016f + fibre * 0.0004f - edge * 0.004f - butt * 0.003f - hole * 0.012f, new Vector3(1, 0.985f, 0.95f) * g, 0.94f - big * 0.06f, 0);
            }
            case Material.Panel:
            {
                // Sheets of 2 by 1 m, screwed on.
                float x = u * 2, y = v * 2, seam = MathF.Max(Line(x, 2, 0.008f), Line(y, 1, 0.008f));
                float sx = MathF.Abs(x - MathF.Round(x / 0.5f) * 0.5f), sy = MathF.Abs(MathF.Abs(y - MathF.Round(y)) - 0.05f), screw = 1 - Geo.Smooth(0.007f, 0.011f, MathF.Sqrt(sx * sx + sy * sy));
                float chip = Geo.Smooth(0.70f, 0.73f, Noise.Cloud(u, v, 14, 61, 5)) * Geo.Smooth(0.50f, 0.56f, big), scratch = Geo.Smooth(0.93f, 0.97f, Noise.Tiled(u * 14, v * 170, 170, 63)) * Geo.Smooth(0.5f, 0.7f, fine);
                float g = 0.80f + (big - 0.5f) * 0.20f + (grain - 0.5f) * 0.03f - seam * 0.45f - scratch * 0.1f;
                var c = Vector3.Lerp(Grey(g), new Vector3(0.36f, 0.25f, 0.18f) * (0.7f + fine * 0.6f), chip * 0.85f);
                return new(screw * 0.003f - seam * 0.005f - chip * 0.0007f + fine * 0.0003f, c, 0.55f + big * 0.2f + chip * 0.25f, chip * 0.4f);
            }
            case Material.Floor:
            {
                // Slabs of 1 m, worn smooth where people walked.
                float x = u * 4, y = v * 4, seam = MathF.Max(Line(x, 1, 0.012f), Line(y, 1, 0.012f)), slab = Noise.Random((int)x, (int)y, 0, 71);
                float worn = Geo.Smooth(0.4f, 0.65f, big), speck = Geo.Smooth(0.70f, 0.80f, Noise.Tiled(u * 250, v * 250, 250, 73));
                float crack = (1 - Geo.Smooth(0.004f, 0.02f, MathF.Abs(Noise.Cloud(u, v, 7, 77, 5) - 0.5f))) * Geo.Smooth(0.66f, 0.74f, Noise.Cloud(u, v, 4, 79, 2));
                float g = 0.68f + (slab - 0.5f) * 0.10f + (fine - 0.5f) * 0.18f + worn * 0.08f - speck * 0.10f - seam * 0.35f - crack * 0.3f;
                return new(fine * 0.0012f - seam * 0.005f - crack * 0.003f, new Vector3(1, 0.98f, 0.95f) * g, 0.86f - worn * 0.28f, 0);
            }
            case Material.Metal:
            {
                float brushed = Noise.Tiled(u * 6, v * 220, 220, 81), rust = Geo.Smooth(0.56f, 0.72f, Noise.Cloud(u, v, 5, 83));
                var c = Vector3.Lerp(Grey(0.80f + (big - 0.5f) * 0.2f + (brushed - 0.5f) * 0.08f), new Vector3(0.62f, 0.36f, 0.20f) * (0.6f + fine * 0.7f), rust * 0.8f);
                return new(rust * fine * 0.0018f + brushed * 0.0001f, c, Geo.Lerp(0.42f + big * 0.15f, 0.9f, rust), Geo.Lerp(0.75f, 0.1f, rust));
            }
            case Material.Paint:
            {
                float chip = Geo.Smooth(0.69f, 0.72f, Noise.Cloud(u, v, 22, 91, 5)) * Geo.Smooth(0.50f, 0.58f, Noise.Cloud(u, v, 3, 93, 2)), scuff = Geo.Smooth(0.5f, 0.8f, fine) * big;
                var c = Vector3.Lerp(Grey(0.86f + (big - 0.5f) * 0.18f + (grain - 0.5f) * 0.03f), new Vector3(0.34f, 0.27f, 0.22f) * (0.7f + fine * 0.6f), MathF.Max(chip, scuff * 0.22f));
                return new(fine * 0.0003f - chip * 0.0006f, c, 0.5f + big * 0.18f + chip * 0.3f, chip * 0.3f);
            }
            case Material.Grate:
            {
                // 0.5 m: flat bars every 5 cm and round ones every 12.5 cm. Between them one sees through.
                float x = u * 0.5f, y = v * 0.5f, bar = Line(x, 0.05f, 0.0105f), cross = Line(y, 0.125f, 0.011f), any = MathF.Max(bar, cross);
                return new(bar * 0.004f + cross * 0.002f, Grey(0.72f + (big - 0.5f) * 0.25f + (fine - 0.5f) * 0.2f), 0.55f + fine * 0.2f, 0.7f, any > 0.35f ? 1 : 0);
            }
            default:
            {
                // Shell, 1.5 m: corrugated sheet with a joint across.
                float wave = Geo.Cos(u * 2 * Geo.Pi * 10), joint = Line(v * 1.5f, 1.5f, 0.012f), rust = Geo.Smooth(0.45f, 0.95f, Noise.Cloud(u, v, 6, 97, 5)) * (0.4f + 0.6f * Noise.Tiled(u * 60, v * 3, 60, 99));
                var c = Vector3.Lerp(Grey(0.80f + wave * 0.05f + (big - 0.5f) * 0.18f - joint * 0.3f), new Vector3(0.55f, 0.33f, 0.2f) * (0.6f + fine * 0.6f), rust * 0.75f);
                return new(wave * 0.012f - joint * 0.004f, c, 0.6f + big * 0.15f + rust * 0.2f, 0.25f * (1 - rust));
            }
        }
    }
}
