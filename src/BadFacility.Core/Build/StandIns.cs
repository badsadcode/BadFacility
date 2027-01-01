using System.Numerics;

namespace BadFacility.Core;

/// <summary>
/// Plain figures where props will stand, so that a picture shows how full a room is. BadProps makes the real ones.
/// They never go into an exported file.
/// </summary>
public static class StandIns
{
    /// <summary>All of one room in one mesh, or null if there are none.</summary>
    public static MeshBuilder? Of(Plan plan, Room room)
    {
        var places = plan.Places.Where(p => p.Room == room).ToList();
        if (places.Count == 0) return null;
        var b = new MeshBuilder(0);
        foreach (var p in places) Draw(b, p);
        return b;
    }

    /// <summary>The boat in its dock, plain: a round hull with a hatch on top. The game brings the real one.</summary>
    public static MeshBuilder Boat(Plan plan)
    {
        var b = new MeshBuilder(0);
        var (size, dock) = (plan.Recipe.Boat, plan.Sea!.Dock);
        Vector3 ahead = Compass.Vector(dock.Facing), up = Vector3.UnitY;
        float r = MathF.Min(size.Width, size.Height) / 2 - 0.1f, half = size.Length / 2;
        Vector3 hull = new(0.30f, 0.20f, 0.05f), dark = new(0.05f, 0.055f, 0.06f);
        b.Round(dock.At - ahead * (half - r), dock.At + ahead * (half - r), r, r, 28, Material.Paint, hull);
        foreach (int s in new[] { -1, 1 }) for (int i = 0; i < 6; i++)
        {
            float a0 = i * Geo.Pi / 12, a1 = (i + 1) * Geo.Pi / 12;
            b.Round(dock.At + ahead * (s * (half - r + r * Geo.Sin(a0))), dock.At + ahead * (s * (half - r + r * Geo.Sin(a1))), r * Geo.Cos(a0), MathF.Max(0.02f, r * Geo.Cos(a1)), 28, Material.Paint, hull);
        }
        b.Round(dock.At + up * (r - 0.1f), dock.At + up * (r + 0.28f), 0.55f, 0.55f, 20, Material.Metal, dark);
        return b;
    }

    private static void Draw(MeshBuilder b, Place p)
    {
        Vector3 front = Compass.Vector(p.Facing), side = Compass.Vector(p.Facing + 1);
        float w = p.Size.X / 2, h = p.Size.Y, d = p.Size.Z / 2;
        b.Shade = (at, n) => n.Y > 0.9f ? 1 : 1 - 0.4f / (1 + (at.Y - p.At.Y) * (at.Y - p.At.Y) * 12);
        void Box(float s0, float s1, float y0, float y1, float q0, float q1, Material m, Vector3 c)
        {
            Vector3 a = p.At + side * s0 + Vector3.UnitY * y0 + front * q0, z = p.At + side * s1 + Vector3.UnitY * y1 + front * q1;
            b.Box(Vector3.Min(a, z), Vector3.Max(a, z), m, c);
        }
        Vector3 wood = new(0.26f, 0.17f, 0.09f), steel = new(0.17f, 0.19f, 0.20f), green = new(0.13f, 0.18f, 0.12f), pale = new(0.33f, 0.35f, 0.33f);
        switch (p.Type)
        {
            case "oil_drum": case "plastic_drum": case "water_tank": case "rubbish_bin": case "gas_bottle": case "tyre_stack":
                var color = p.Type switch { "oil_drum" => p.Seed % 3 == 0 ? new Vector3(0.35f, 0.08f, 0.04f) : green, "plastic_drum" => new(0.05f, 0.13f, 0.28f), "water_tank" => pale, "tyre_stack" => new(0.03f, 0.03f, 0.035f), _ => steel };
                float r = MathF.Min(w, d);
                b.Round(p.At, p.At + Vector3.UnitY * h, r, r, 16, Material.Paint, color);
                foreach (float t in new[] { 0.02f, 0.34f, 0.66f, 0.95f }) b.Round(p.At + Vector3.UnitY * (h * t), p.At + Vector3.UnitY * (h * t + 0.03f), r * 1.03f, r * 1.03f, 16, Material.Paint, color * 0.8f);
                break;
            case "modern_table": case "modern_bench": case "modern_workbench": case "modern_kitchen_table": case "modern_chair": case "modern_stool":
                float seat = p.Type == "modern_chair" ? h * 0.52f : h;
                Box(-w, w, seat - 0.05f, seat, -d, d, Material.Paint, p.Type == "modern_workbench" ? wood : pale);
                foreach (int s in new[] { -1, 1 }) foreach (int q in new[] { -1, 1 }) Box(s * (w - 0.03f) - 0.025f, s * (w - 0.03f) + 0.025f, 0, seat - 0.05f, q * (d - 0.03f) - 0.025f, q * (d - 0.03f) + 0.025f, Material.Metal, steel);
                if (p.Type == "modern_chair") Box(-w, w, seat, h, -d, -d + 0.04f, Material.Paint, pale);
                if (p.Type == "modern_workbench") Box(-w + 0.05f, w * 0.3f, 0.12f, seat - 0.1f, -d + 0.04f, d - 0.06f, Material.Paint, green);
                break;
            case "modern_shelf":
                foreach (int s in new[] { -1, 1 }) Box(s * (w - 0.02f) - 0.02f, s * (w - 0.02f) + 0.02f, 0, h, -d, d, Material.Metal, steel);
                var rng = new Rng(p.Seed);
                for (int i = 0; i < 4; i++)
                {
                    float y = 0.1f + i * (h - 0.2f) / 3;
                    Box(-w, w, y, y + 0.03f, -d, d, Material.Metal, steel);
                    if (i == 3) continue;
                    for (float s = -w + 0.08f; s < w - 0.3f; s += rng.Between(0.25f, 0.55f)) if (rng.Chance(0.7f)) Box(s, s + rng.Between(0.16f, 0.24f), y + 0.03f, y + 0.03f + rng.Between(0.15f, 0.42f), -d + 0.05f, d - 0.05f, Material.Paint, rng.Pick(new[] { wood, green, pale, new(0.28f, 0.12f, 0.05f) }));
                }
                break;
            case "modern_bed":
                Box(-w, w, 0.25f, h * 0.55f, -d, d, Material.Paint, steel); Box(-w + 0.03f, w - 0.03f, h * 0.55f, h * 0.72f, -d + 0.05f, d - 0.03f, Material.Paint, pale * 1.4f);
                Box(-w * 0.7f, w * 0.7f, h * 0.72f, h * 0.85f, -d + 0.08f, -d + 0.42f, Material.Paint, pale * 1.8f); Box(-w, w, 0, h, -d, -d + 0.04f, Material.Metal, steel);
                Box(-w, w, 0, h * 0.7f, d - 0.04f, d, Material.Metal, steel); Box(-w + 0.02f, w - 0.02f, h * 0.72f, h * 0.76f, -d + 0.7f, d - 0.05f, Material.Paint, green);
                break;
            case "fridge": case "gas_cooker": case "washing_machine": case "toilet": case "sink_unit":
                Box(-w, w, 0, h, -d, d - 0.03f, Material.Paint, pale * 1.7f); Box(-w + 0.04f, w - 0.04f, h * 0.1f, h * 0.92f, d - 0.03f, d, Material.Paint, pale * 1.4f);
                break;
            case "electrical_cabinet": case "weapon_locker": case "vending_machine":
                var body = p.Type switch { "electrical_cabinet" => pale, "weapon_locker" => green, _ => new Vector3(0.36f, 0.06f, 0.04f) };
                Box(-w, w, 0, h, -d, d - 0.03f, Material.Paint, body);
                Box(-w + 0.04f, -0.01f, 0.1f, h - 0.06f, d - 0.03f, d, Material.Paint, body * 0.85f); Box(0.01f, w - 0.04f, 0.1f, h - 0.06f, d - 0.03f, d, Material.Paint, body * 0.85f);
                break;
            case "sandbag_wall":
                for (int row = 0; row < 5; row++) for (int i = 0; i < 4; i++) { float s = -w + (i + (row % 2) * 0.35f) * w * 2 / 4.35f; Box(s + 0.01f, s + w * 2 / 4.35f - 0.02f, row * h / 5, (row + 0.94f) * h / 5, -d + row * 0.02f, d - row * 0.02f, Material.Concrete, new(0.30f, 0.25f, 0.15f)); }
                break;
            case "concrete_barrier":
                Box(-w, w, 0, h * 0.3f, -d, d, Material.Concrete, pale * 1.2f); Box(-w, w, h * 0.3f, h, -d * 0.5f, d * 0.5f, Material.Concrete, pale * 1.2f);
                break;
            case "cargo_pallet":
                Box(-w, w, 0.1f, 0.15f, -d, d, Material.Paint, wood);
                foreach (float s in new[] { -w, -0.06f, w - 0.12f }) Box(s, s + 0.12f, 0, 0.1f, -d, d, Material.Paint, wood);
                Box(-w + 0.04f, -0.02f, 0.15f, h * 0.6f, -d + 0.04f, d - 0.04f, Material.Paint, green); Box(0.02f, w - 0.04f, 0.15f, h * 0.6f, -d + 0.04f, d - 0.04f, Material.Paint, wood * 1.3f); Box(-w * 0.7f, w * 0.5f, h * 0.6f, h, -d + 0.1f, d - 0.1f, Material.Paint, wood);
                break;
            default:
                var box = p.Type is "ammo_crate" or "toolbox" or "jerry_can" ? green : wood;
                Box(-w, w, 0, h, -d, d, Material.Paint, box);
                if (h > 0.8f) foreach (float y in new[] { 0.05f, h - 0.17f }) Box(-w - 0.015f, w + 0.015f, y, y + 0.12f, -d - 0.015f, d + 0.015f, Material.Paint, box * 0.7f);
                break;
        }
    }
}
