using System.Numerics;

namespace BadFacility.Core;

/// <summary>The proof for the outside of a sunken station, on the finished collision mesh: no gaps, a free way for the boat, and a way down for the divers.</summary>
public static class HullProof
{
    /// <summary>A window shows at least so much sea before the next concrete.</summary>
    public const float View = 3;

    public static List<Check> Run(Facility f)
    {
        var checks = new List<Check>();
        void Say(string id, string rule, bool ok, string detail) => checks.Add(new(id, rule, ok, detail));
        var (plan, sea, hull) = (f.Plan, f.Plan.Sea!, f.Hull!);

        // Everything as it stands at the start, with both hatches shut and a lid under the pool.
        Soup all = new(), outside = new();
        foreach (var p in f.Parts) { var part = p; bool hatch = p.Move is { } m && plan.Ways.Any(w => w.Id == m.Works && w.B is null); all.Add(p.Solid, q => hatch ? part.Placed(q, 0) : part.At + q); if (p.Room is null) outside.Add(p.Solid, p.At); }
        if (sea.Dock.Kind == "pool")
        {
            var lid = new Solid();
            var a = sea.Dock.Opening.Grow(0.1f);
            float y = sea.Dock.Room.Floor - Hull.BelowPool + 0.1f;
            lid.Quad(new(a.X0, y, a.Z0), new(a.X1, y, a.Z0), new(a.X1, y, a.Z1), new(a.X0, y, a.Z1), -Vector3.UnitY);
            all.Add(lid);
        }
        string? gap = null;
        var rng = Rng.For(f.Recipe.Seed, "hull");
        int rays = 0;
        var massive = sea.Buttresses.Select(b => b.Foot.Grow(0.05f)).ToList();
        if (hull.Stairs is { } down) massive.Add(Area.Before(down.From, down.Way, 2 * Hull.Stair.Half + 0.2f, down.Run + down.Landing + 0.1f));
        foreach (var r in plan.Rooms) for (int i = 0; i < 60 && gap is null; i++)
        {
            // Not in a doorway, where one may stand in front of a hatch that is shut.
            var m = r.Bounds.Metres.Grow(-0.5f);
            var to = new Vector3(rng.Between(m.X0, m.X1), rng.Between(r.Floor, r.Ceiling), rng.Between(m.Z0, m.Z1));
            float turn = rng.Between(0, 2 * Geo.Pi), up = rng.Between(-0.9f, 1), flat = MathF.Sqrt(1 - up * up);
            if (!r.Holds(new Vector2(to.X, to.Z))) continue;
            // From the sea bed upwards, and not from within a leg, a fin or the stair.
            float most = up < 0 ? MathF.Min(200, to.Y / -up) : 200;
            var way = -new Vector3(Geo.Cos(turn) * flat, up, Geo.Sin(turn) * flat);
            var start = to - way * most;
            if (hull.At(start) >= 0 || massive.Any(a => a.Holds(new Vector2(start.X, start.Z)))) continue;
            rays++;
            // A ray exactly along an edge may slip between two faces, so a gap has to be wide enough for a second one beside it.
            var aside = new Vector3(0.003f, 0.004f, -0.005f);
            if (Through(start) is { } hole && Through(start + aside) is not null) gap = $"into {r.Id} near {hole}";
            Vector3? Through(Vector3 from) { var (far, front) = all.Ray(from, way, most); return far > most - 0.01f || !front ? from + way * far : null; }
        }
        Say("hull_closed", "From the sea one sees no gap in the concrete", gap is null, gap ?? $"{rays} rays");

        // The boat, with a hand's breadth around it.
        var boat = plan.Recipe.Boat;
        var lane = sea.Lane();
        float low = sea.Dock.At.Y - boat.Height / 2 - 0.1f, high = sea.Dock.Kind == "pool" ? sea.Dock.Room.Floor - Hull.BelowPool - 0.05f : sea.Dock.At.Y + boat.Height / 2 + 0.3f;
        string? hit = null;
        foreach (var p in f.Parts.Where(p => p.Room is null)) for (int i = 0; i < p.Solid.Points.Count; i += 3)
        {
            Vector3 a = p.Solid.Points[i], b = p.Solid.Points[i + 1], c = p.Solid.Points[i + 2], min = Vector3.Min(a, Vector3.Min(b, c)), max = Vector3.Max(a, Vector3.Max(b, c));
            if (max.Y > low + 1e-3f && min.Y < high - 1e-3f && max.X > lane.X0 + 1e-3f && min.X < lane.X1 - 1e-3f && max.Z > lane.Z0 + 1e-3f && min.Z < lane.Z1 - 1e-3f) hit ??= $"{p.Name} at {(a + b + c) / 3}";
        }
        Say("hull_boat", "No concrete stands in the way of the boat to the dock", hit is null, hit ?? $"{lane.Width:0.0} x {lane.Length:0.0} m");

        // Nothing that belongs outside may stick out into a room.
        string? inside = null;
        foreach (var p in f.Parts.Where(p => p.Room is null)) foreach (var s in p.Levels[0].Shapes.Values) for (int i = 0; i < s.Indices.Count && inside is null; i += 3)
        {
            Vector3 a = s.Vertices[s.Indices[i]].Position + p.At, b = s.Vertices[s.Indices[i + 1]].Position + p.At, c = s.Vertices[s.Indices[i + 2]].Position + p.At;
            foreach (var q in new[] { a, b, c, (a + b) / 2, (b + c) / 2, (c + a) / 2, (a + b + c) / 3 })
                if (plan.Rooms.FirstOrDefault(r => q.Y > r.Floor + 0.03f && q.Y < r.Ceiling - 0.03f && r.Bounds.Metres.Holds(new Vector2(q.X, q.Z)) && r.HoldsAll(Area.Around(new(q.X, q.Z), 0.06f, 0.06f))) is { } r) inside = $"{p.Name} in {r.Id} at {q}";
        }
        Say("hull_inside", "Nothing from outside sticks out into a room", inside is null, inside ?? "every triangle");

        var blind = new List<string>();
        foreach (var w in plan.Ways.Where(w => w.Kind == WayKind.Window)) foreach (float s in new[] { -0.3f, 0, 0.3f })
        {
            var from = Geo.Flat(w.At + Compass.Flat(w.Facing) * 0.3f + Compass.Flat(w.Facing + 1) * (s * w.Width), (w.Bottom + w.Top) / 2 + 0.2f);
            if (outside.Ray(from, Compass.Vector(w.Facing), View) is var (far, _) && far < View) { blind.Add($"{w.Id} in {w.A.Id} looks at concrete after {far:0.0} m at {from + Compass.Vector(w.Facing) * far}"); break; }
        }
        Say("hull_windows", $"From every window one looks at least {View} m into the sea", blind.Count == 0, blind.Count == 0 ? $"{plan.Ways.Count(w => w.Kind == WayKind.Window)} windows" : string.Join(", ", blind));

        var afloat = hull.Legs.Where(l => l.Key.Block is not null && l.Value < 1).Select(l => l.Key.Id).ToList();
        Say("hull_stands", "Every building stands on legs or on a plinth", afloat.Count == 0, afloat.Count == 0 ? $"{hull.Legs.Values.Sum()} pieces" : string.Join(", ", afloat));

        string? stuck = Blocked(f, all);
        Say("hull_stairs", "The divers' hatch has a platform, and where a stair fits, one can walk down to the sea bed", stuck is null, stuck ?? (hull.Stairs is null ? "no space for a stair: a diver swims down" : "free all the way"));
        return checks;
    }

    /// <summary>Moves a body along the line of the stair and says where it gets stuck or finds nothing to stand on.</summary>
    private static string? Blocked(Facility f, Soup soup)
    {
        var hatch = f.Plan.WaysOf(f.Plan.Sea!.Escape).First(w => w.B is null && w.Kind == WayKind.Entrance);
        var person = f.Recipe.Person;
        var line = f.Hull!.Stairs?.Line ?? [Geo.Flat(f.Hull.Platform.Middle, hatch.Bottom)];
        line.InsertRange(0, [Geo.Flat(hatch.At + Compass.Flat(hatch.Facing) * (f.Hull.Stairs is null ? 1 : 2.2f), hatch.Bottom)]);
        for (int i = 1; i < line.Count; i++) for (float t = 0; t < 1; t += 0.1f)
        {
            var at = Vector3.Lerp(line[i - 1], line[i], t);
            if (at.Y < 0.1f) continue;
            float r = person.Width / 2;
            // On a slope the lower end of the body has to float a little.
            if (soup.Closest(at + Vector3.UnitY * (r + 0.25f), person.Height - 2 * r, 1) < r - 0.02f) return $"stuck at {at}";
            if (soup.Ray(at + Vector3.UnitY * 0.5f, -Vector3.UnitY, 1.2f) is var (far, front) && (far > 0.8f || !front)) return $"nothing to stand on at {at}";
        }
        return null;
    }
}
