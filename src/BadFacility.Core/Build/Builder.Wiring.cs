using System.Numerics;

namespace BadFacility.Core;

/// <summary>
/// Cables and pipes of a sunken station. They follow the same trees as underground, from the generator to every room, but lie lower, and
/// go from one floor to the next in the stairwells or beside a ladder.
/// </summary>
public sealed partial class Builder
{
    /// <summary>Above the frames of the doors, and still below the ceiling of a passage.</summary>
    private const float LowTray = 2.88f;

    private void Wiring()
    {
        if (_level == 2) return;
        var sea = _plan.Sea!;
        var machine = _plan.Fixture("generator");
        var hall = machine.Room;
        float height = hall.Floor + LowTray;
        // From the machine straight to the nearest wall.
        Vector2 middle = machine.Foot.Middle;
        var near = hall.Edges.MinBy(e => Vector2.Dot(middle - e.From, e.Inward));
        Vector2 wall = middle - near.Inward * Vector2.Dot(middle - near.From, near.Inward);
        Tray(hall, [wall + near.Inward * TrayInset, middle], height);
        var tree = Tree(hall, sea.Main);
        Follow(hall, wall, tree, [], height);
        foreach (var r in _plan.Rooms.Where(r => r.Kind == RoomKind.Corridor)) Pipes(r);
        foreach (var r in _plan.Rooms.Where(r => r.Kind == RoomKind.Room && (r.Department == "energy" || r.Department is "entrance" or "technical" && r.Job != "stairwell"))) Risers(r);

        foreach (var block in sea.Blocks) foreach (int level in block.Rooms.Select(r => r.Level).Distinct().Where(l => l != sea.Main).Order().ToList())
        {
            float there = _plan.FloorOf(level) + LowTray;
            if (block.Rooms.FirstOrDefault(r => r.Job == "stairwell" && r.Reaches(level) && r.Reaches(sea.Main)) is { } stairs)
            {
                var door = _plan.WaysOf(stairs).First(w => w.Level == level);
                // Beside the door of the other floor the cable runs up or down the wall.
                var at = new[] { 1.6f, -1.6f }.Select(s => door.Face(stairs) + Compass.Flat(door.Facing + 1) * s).FirstOrDefault(p => stairs.Holds(p + Compass.Flat(door.Into(stairs)) * 0.3f), door.Face(stairs));
                var off = at + Compass.Flat(door.Into(stairs)) * TrayInset;
                On(stairs).Mesh.Beam(Geo.Flat(off, MathF.Min(there, height)), Geo.Flat(off, MathF.Max(there, height)), 0.26f, 0.05f, Material.Metal, _dark, Compass.Vector(door.Into(stairs)));
                Follow(stairs, at, Tree(stairs, level), [], there);
                continue;
            }
            // Without stairs it comes through the concrete beside the ladder.
            var ladder = _plan.Climbs.First(c => block.Rooms.Contains(c.From) && (c.From.Level == level || c.To.Level == level));
            var room = ladder.From.Level == level ? ladder.From : ladder.To;
            var edge = room.Edges.MinBy(e => Vector2.Dot(new Vector2(ladder.Bottom.X, ladder.Bottom.Z) - e.From, e.Inward));
            var foot = edge.From + edge.Along * (edge.Length * 0.5f);
            bool up = room == ladder.From;
            On(room).Mesh.Beam(Geo.Flat(foot + edge.Inward * TrayInset, up ? there : room.Floor), Geo.Flat(foot + edge.Inward * TrayInset, up ? room.Ceiling : there), 0.26f, 0.05f, Material.Metal, _dark, Geo.Flat(edge.Inward, 0));
            Follow(room, foot, Tree(room, level), [], there);
        }
    }

    /// <summary>Two pipes along a corridor or a passage, from above its first door to above its last.</summary>
    private void Pipes(Room r)
    {
        var doors = _plan.WaysOf(r).Where(w => w.Walkable && w.Kind != WayKind.Vent).ToList();
        if (doors.Count < 2) return;
        float y = r.Floor + LowTray;
        foreach (var (inset, radius, color) in new[] { (0.50f, 0.075f, _style["pipe"]), (0.68f, 0.045f, _steel) })
        {
            var line = Around(r, Along(r, doors[0].Face(r)), Along(r, doors[^1].Face(r)), inset);
            line.Insert(0, doors[0].Face(r));
            line.Add(doors[^1].Face(r));
            // Two points in the same place would make a pipe without a direction.
            var points = new List<Vector3>();
            foreach (var p in line) if (points.Count == 0 || Vector2.Distance(new(points[^1].X, points[^1].Z), p) > 0.15f) points.Add(Geo.Flat(p, y));
            if (points.Count > 1) On(r).Mesh.Pipe(points, radius, Material.Metal, color, 8);
        }
    }

    /// <summary>Pipes that come out of the floor and go into the ceiling along the walls of rooms where machines work.</summary>
    private void Risers(Room r)
    {
        var rng = Rng.For(_seed, "risers " + r.Id);
        var b = On(r).Mesh;
        for (int i = rng.Whole(2, 5); i > 0; i--)
        {
            var e = rng.Pick(r.Edges);
            float s = rng.Between(0.5f, e.Length - 0.5f), radius = rng.Between(0.05f, 0.11f), y = rng.Between(0.9f, 1.5f);
            int many = rng.Whole(1, 3);
            bool valve = rng.Chance(0.6f);
            if (!RibFits(r, e, s, HolesIn(r, e))) continue;
            for (int k = 0; k < many; k++)
            {
                float at = s + (k - (many - 1) / 2f) * 0.26f;
                Vector3 foot = Geo.Flat(e.From + e.Along * at + e.Inward * 0.19f, r.Floor), up = Vector3.UnitY;
                b.Round(foot, foot + up * r.Height, radius, radius, 9, Material.Metal, k % 2 == 0 ? _style["pipe"] : _steel, false);
                foreach (float h in new[] { 0.03f, r.Height - 0.09f }) b.Round(foot + up * h, foot + up * (h + 0.06f), radius * 1.5f, radius * 1.5f, 10, Material.Metal, _dark);
                if (!valve || k > 0 || _level > 0) continue;
                Vector3 hub = foot + up * y + Geo.Flat(e.Inward, 0) * (radius + 0.09f);
                b.Round(foot + up * (y - 0.1f), foot + up * (y + 0.1f), radius * 1.4f, radius * 1.4f, 10, Material.Metal, _dark);
                b.Round(foot + up * y, hub, 0.02f, 0.02f, 7, Material.Metal, _steel);
                b.Round(hub, hub + Geo.Flat(e.Inward, 0) * 0.025f, 0.11f, 0.11f, 12, Material.Paint, new(0.5f, 0.05f, 0.03f));
            }
        }
    }

    /// <summary>Lamps make way for hatches, screens, pillars and the tank. One that finds no place is left out, unless it is the only one.</summary>
    private IEnumerable<(Vector2 At, float Y, float From)> ClearSpots(Room r, List<(Vector2 At, float Y, float From)> spots)
    {
        var full = HolesOf(r).Ceiling.Select(a => a.Grow(0.3f)).Concat(_plan.Fixtures.Where(f => f.Room == r && f.Kind is "screen" or "pillar" or "slab" && f.Room == r && f.Room.Floor + f.Above + f.Height > r.Ceiling - 1).Select(f => f.Foot.Grow(0.3f))).ToList();
        bool x = r.Bounds.Width >= r.Bounds.Length;
        // In a room with beams each lamp stays in its own gap, so it only moves along that.
        var tries = new[] { 0f, 1, -1, 1.8f, -1.8f, 2.6f, -2.6f }.Select(d => Beamed(r) == x ? new Vector2(0, d) : new(d, 0)).ToList();
        bool Free(Vector2 p) { var box = Area.Around(p, 1.3f, 1.3f); return r.HoldsAll(box) && !full.Any(f => f.Touches(box)); }
        int kept = 0;
        foreach (var (s, i) in spots.Select((s, i) => (s, i)))
        {
            var to = tries.Select(t => s.At + t).Where(Free).ToList();
            if (to.Count == 0 && (kept > 0 || i < spots.Count - 1)) continue;
            kept++;
            yield return s with { At = to.Count > 0 ? to[0] : s.At };
        }
    }
}
