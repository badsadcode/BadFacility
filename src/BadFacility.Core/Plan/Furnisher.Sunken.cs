using System.Numerics;

namespace BadFacility.Core;

/// <summary>
/// Furniture for a sunken station. Here tables stand in the middle with chairs around them, people slept in bunks of concrete, and along the
/// way round nothing is left where the stalker would not get past.
/// </summary>
internal sealed partial class Furnisher
{
    /// <summary>What only these stations have, or have differently. Everything else comes from the list for stations in the ground.</summary>
    private static readonly Dictionary<string, Want[]> Sunken = new()
    {
        ["generator_hall"] = [new("electrical_cabinet", 1.2f, 1.9f, 0.5f, 3), new("oil_drum", 0.6f, 0.9f, 0.6f, 3), new("modern_workbench", 1.8f, 0.95f, 0.7f, 1), new("jerry_can", 0.35f, 0.47f, 0.17f, 2)],
        ["control_room"] = [new("electrical_cabinet", 0.9f, 1.8f, 0.5f, 3), new("modern_shelf", 1.2f, 1.9f, 0.4f, 1), new("rubbish_bin", 0.5f, 0.9f, 0.5f, 1)],
        ["sonar_room"] = [new("electrical_cabinet", 0.9f, 1.8f, 0.5f, 3), new("modern_drawer_chest", 1.2f, 0.95f, 0.5f, 1)],
        ["ballast_control"] = [new("electrical_cabinet", 1.2f, 1.9f, 0.5f, 2), new("toolbox", 0.6f, 0.3f, 0.3f, 1), new("modern_workbench", 1.8f, 0.95f, 0.7f, 1)],
        ["pump_room"] = [new("electrical_cabinet", 0.9f, 1.8f, 0.5f, 2), new("toolbox", 0.6f, 0.3f, 0.3f, 1), new("plastic_drum", 0.6f, 0.95f, 0.6f, 2)],
        ["filter_room"] = [new("plastic_drum", 0.6f, 0.95f, 0.6f, 4), new("modern_shelf", 1.6f, 1.9f, 0.5f, 2)],
        ["reactor_room"] = [new("electrical_cabinet", 1.2f, 1.9f, 0.5f, 4), new("modern_warning_sign", 0.6f, 1.4f, 0.1f, 1)],
        ["crew_quarters"] = [new("trooper_locker", 0.6f, 1.95f, 0.5f, 4), new("modern_cupboard", 1.1f, 1.9f, 0.55f, 1), new("modern_stool", 0.36f, 0.45f, 0.36f, 2)],
        ["mess_hall"] = [new("vending_machine", 1.0f, 1.9f, 0.8f, 1), new("drinks_cooler", 0.6f, 1.9f, 0.6f, 1), new("rubbish_bin", 0.6f, 1.1f, 0.7f, 1), new("modern_bar_counter", 2.4f, 1.1f, 0.7f, 1)],
        ["galley"] = [new("gas_cooker", 0.8f, 0.9f, 0.6f, 2), new("sink_unit", 1.6f, 0.9f, 0.6f, 1), new("fridge", 0.9f, 2.0f, 0.8f, 2), new("modern_kitchen_table", 1.8f, 0.9f, 0.7f, 2), new("modern_shelf", 1.4f, 1.9f, 0.4f, 1)],
        ["recreation_room"] = [new("sofa", 2.0f, 0.85f, 0.9f, 2), new("television", 1.0f, 0.75f, 0.45f, 1), new("modern_shelf", 1.4f, 1.9f, 0.4f, 2), new("vending_machine", 1.0f, 1.9f, 0.8f, 1)],
        ["laundry"] = [new("washing_machine", 0.6f, 0.85f, 0.6f, 5), new("sink_unit", 1.4f, 0.9f, 0.6f, 1), new("modern_shelf", 1.4f, 1.9f, 0.4f, 2)],
        ["observation_room"] = [new("sofa", 2.0f, 0.85f, 0.9f, 2), new("modern_bench", 1.8f, 0.45f, 0.4f, 2), new("modern_drawer_chest", 1.0f, 0.9f, 0.45f, 1)],
        ["wet_lab"] = [new("sink_unit", 1.6f, 0.9f, 0.6f, 2), new("modern_shelf", 1.2f, 2.0f, 0.4f, 2), new("fridge", 0.9f, 2.0f, 0.8f, 1), new("modern_stool", 0.36f, 0.6f, 0.36f, 3)],
        ["specimen_room"] = [new("fridge", 0.9f, 2.0f, 0.8f, 3), new("modern_shelf", 1.6f, 2.0f, 0.5f, 3), new("modern_stool", 0.36f, 0.6f, 0.36f, 1)],
        ["moon_pool"] = [new("modern_workbench", 1.8f, 0.95f, 0.7f, 1), new("modern_rope_coil", 0.5f, 0.2f, 0.5f, 2), new("gas_bottle", 0.3f, 1.4f, 0.3f, 4), new("plastic_crate", 0.8f, 0.4f, 0.5f, 2), new("shipping_crate", 1.0f, 1.0f, 1.0f, 2, "cover")],
        ["docking_bay"] = [new("shipping_crate", 1.2f, 1.2f, 1.2f, 2, "cover"), new("gas_bottle", 0.3f, 1.4f, 0.3f, 3), new("plastic_crate", 0.8f, 0.4f, 0.5f, 2), new("modern_bench", 1.6f, 0.45f, 0.4f, 1)],
        ["wet_room"] = [new("trooper_locker", 0.6f, 1.95f, 0.5f, 5), new("modern_bench", 1.8f, 0.45f, 0.4f, 2), new("gas_bottle", 0.3f, 1.4f, 0.3f, 3)],
        ["suit_room"] = [new("trooper_locker", 0.6f, 1.95f, 0.5f, 5), new("gas_bottle", 0.3f, 1.4f, 0.3f, 4), new("modern_bench", 1.6f, 0.45f, 0.4f, 1)],
        ["escape_room"] = [new("modern_bench", 1.8f, 0.45f, 0.4f, 3), new("supply_case", 1.0f, 0.5f, 0.55f, 3), new("trooper_locker", 0.6f, 1.95f, 0.5f, 2)],
        ["great_hall"] = [new("modern_bench", 1.8f, 0.45f, 0.4f, 5), new("vending_machine", 1.0f, 1.9f, 0.8f, 2), new("sofa", 2.2f, 0.85f, 0.9f, 2), new("rubbish_bin", 0.6f, 1.1f, 0.7f, 2)],
        ["stairwell"] = [], ["corridor"] = [new("supply_case", 0.9f, 0.5f, 0.5f, 1), new("plastic_crate", 0.6f, 0.3f, 0.4f, 1)], ["passage"] = [],
        ["airlock"] = [], ["divers_lock"] = [],
    };

    /// <summary>A table for the middle of a room, with what stands on both of its long sides.</summary>
    private sealed record Group(Want Table, Want Seat, int SeatsEachSide, int Most);
    private static readonly Dictionary<string, Group> Groups = new()
    {
        ["mess_hall"] = new(new("modern_table", 2.0f, 0.75f, 0.9f, 1), new("modern_bench", 1.8f, 0.45f, 0.4f, 1), 1, 4),
        ["great_hall"] = new(new("modern_table", 1.8f, 0.75f, 0.9f, 1), new("modern_chair", 0.45f, 0.85f, 0.5f, 1), 2, 3),
        ["crew_quarters"] = new(new("modern_table", 1.4f, 0.75f, 0.8f, 1), new("modern_chair", 0.45f, 0.85f, 0.5f, 1), 2, 1),
        ["control_room"] = new(new("modern_table", 2.0f, 0.8f, 1.0f, 1), new("modern_chair", 0.45f, 0.85f, 0.5f, 1), 2, 1),
        ["sonar_room"] = new(new("modern_table", 1.4f, 0.75f, 0.9f, 1), new("modern_chair", 0.45f, 0.85f, 0.5f, 1), 1, 1),
        ["recreation_room"] = new(new("modern_table", 1.4f, 0.75f, 0.9f, 1), new("modern_chair", 0.45f, 0.85f, 0.5f, 1), 2, 2),
        ["observation_room"] = new(new("modern_table", 1.2f, 0.5f, 0.7f, 1), new("modern_chair", 0.45f, 0.85f, 0.5f, 1), 1, 1),
        ["office"] = new(new("modern_table", 1.6f, 0.75f, 0.8f, 1), new("modern_chair", 0.45f, 0.85f, 0.5f, 1), 1, 2),
        ["radio_room"] = new(new("modern_table", 1.4f, 0.75f, 0.8f, 1), new("modern_chair", 0.45f, 0.85f, 0.5f, 1), 1, 1),
        ["escape_room"] = new(new("modern_table", 1.6f, 0.75f, 0.8f, 1), new("modern_chair", 0.45f, 0.85f, 0.5f, 1), 2, 1),
    };

    /// <summary>Rooms on the way round. Each thing in them is taken away again if the stalker then no longer fits through.</summary>
    private HashSet<Room> _round = [];

    private void FillSunken(Sea sea)
    {
        _round = SunkenProof.Round(_plan);
        foreach (var r in _plan.Rooms)
        {
            var ways = _ways[r] = [.. _plan.WaysOf(r).Where(w => w.Walkable).Select(w => Area.Before(w.Face(r), w.Into(r), w.Width + 0.5f, r.Kind == RoomKind.Corridor ? 1.4f : 2))];
            // Nothing stands in front of a window, so that it stays one.
            ways.AddRange(_plan.WaysOf(r).Where(w => w.Kind == WayKind.Window).Select(w => Area.Before(w.Face(r), w.Into(r), w.Width, 0.9f)));
            ways.AddRange(_plan.Controls.Where(c => r.Holds(new Vector2(c.At.X, c.At.Z) + Compass.Flat(c.Facing) * 0.4f)).Select(c => Area.Before(new Vector2(c.At.X, c.At.Z) - Compass.Flat(c.Facing) * 0.1f, c.Facing, 1.1f, 1.2f)));
            ways.AddRange(StairFeet(r));
            ways.AddRange(sea.Hides.Where(h => h.Room == r).Select(h => Area.Before(h.At, h.Facing, h.Foot.Width > h.Foot.Length ? h.Foot.Width + 0.3f : h.Foot.Length + 0.3f, 1.9f)));
            var built = _built[r] = [.. _plan.Fixtures.Where(f => f.Room == r && (f.Kind != "slab" || f.Above < 4)).Select(f => f.Foot.Grow(f.Kind switch { "generator" or "pool" => 0.9f, "hatch" => 0.2f, _ => 0.3f }))];
            built.AddRange(_plan.WaysOf(r).Where(w => w.Heavy && w.Swing == w.Into(r)).Select(w => Sea.OpenLeaf(w).Grow(0.05f)));
            foreach (var c in _plan.Climbs)
            {
                var at = new Vector2(c.Bottom.X, c.Bottom.Z);
                if (c.From == r) built.Add(Area.Before(at - Compass.Flat(c.Facing) * 1.5f, c.Facing, 1.6f, 1.7f));
                if (c.To == r) built.Add(Area.Before(at - Compass.Flat(c.Facing) * 1.1f, c.Facing, 1.8f, 2.9f));
            }
        }
        foreach (var r in _plan.Rooms.Where(r => r.Kind is RoomKind.Room or RoomKind.Corridor)) Arrange(r, [.. Fitted(r), .. Rows(r), .. Tables(r), .. Furniture(r)]);
    }

    /// <summary>What else stands in a room of a sunken station, although it is no fixture.</summary>
    private IEnumerable<Area> Solids(Room r) => _plan.Sea is not { } sea ? [] : sea.Hides.Where(h => h.Room == r).Select(h => h.Foot).Concat(_plan.WaysOf(r).Where(w => w.Heavy && w.Swing == w.Into(r)).Select(Sea.OpenLeaf));

    /// <summary>
    /// Whether one still gets everywhere that matters: to doors, crawl ways, stairs, ladders, hiding places and whatever is worked by hand. Measured
    /// on the squares of the walking map. What could not be reached in the empty room does not count against a chair.
    /// </summary>
    private bool SunkenStaysOpen(Room r, Area more)
    {
        var built = Built(r);
        var placed = _plan.Places.Where(p => p.Room == r && p.Mount == "floor").Select(p => p.Foot);
        var goals = Goals(r).ToList();
        if (!_empty.TryGetValue(r, out var was)) _empty[r] = was = Patches(r, goals, built.Where(f => f != more));
        var now = Patches(r, goals, [.. built, .. placed, more]);
        for (int i = 0; i < goals.Count; i++) for (int j = i; j < goals.Count; j++) if (was[i] > 0 && was[i] == was[j] && (now[i] == 0 || now[i] != now[j])) return false;
        return true;
    }

    /// <summary>Everything one walks around in a room without furniture.</summary>
    private List<Area> Built(Room r) => [.. Solids(r), .. _plan.Fixtures.Where(f => f.Room == r && (f.Kind != "slab" && f.Kind != "stairs" || f.Above < 1.9f)).Select(f => f.Foot)];

    /// <summary>Each patch of floor that hangs together gets a number, and each goal the number of the patch it is on, or 0 if nobody can stand there.</summary>
    private static int[] Patches(Room r, List<Vector2> goals, IEnumerable<Area> things)
    {
        const float body = 0.42f;
        var full = things.Select(a => a.Grow(body)).ToList();
        var free = r.Cells.Keys.Where(c => { var p = new Vector2(c.X, c.Z) * Compass.Square; return r.HoldsAll(Area.Around(p, 2 * body, 2 * body)) && !full.Any(f => f.Holds(p)); }).ToHashSet();
        var patch = new Dictionary<(int X, int Z), int>();
        foreach (var start in free)
        {
            if (!patch.TryAdd(start, patch.Count + 1)) continue;
            int number = patch[start];
            var queue = new Queue<(int X, int Z)>([start]);
            while (queue.TryDequeue(out var at)) foreach (var (dx, dz) in Compass.Ways) { var n = (at.X + dx, at.Z + dz); if (free.Contains(n) && patch.TryAdd(n, number)) queue.Enqueue(n); }
        }
        return [.. goals.Select(g => patch.Where(p => Vector2.Distance(new Vector2(p.Key.X, p.Key.Z) * Compass.Square, g) < 0.62f).Select(p => p.Value).DefaultIfEmpty(0).Min())];
    }

    /// <summary>Rooms that a hatch, a screen or a hiding place cuts in two, so that one does not get from each door, ladder and switch to all others.</summary>
    public static List<Room> CutInTwo(Plan plan)
    {
        var look = new Furnisher(plan, false);
        return [.. plan.Rooms.Where(r => r.Kind is RoomKind.Room or RoomKind.Corridor && look.Patches(r).Distinct().Count() > 1)];
    }

    private int[] Patches(Room r) => Patches(r, [.. Goals(r)], Built(r));

    /// <summary>For each room, which of its goals hung together before there was furniture.</summary>
    private readonly Dictionary<Room, int[]> _empty = [];

    /// <summary>Where one has to be able to stand.</summary>
    private IEnumerable<Vector2> Goals(Room r)
    {
        foreach (var w in _plan.WaysOf(r).Where(w => w.Walkable)) yield return w.Face(r) + Compass.Flat(w.Into(r)) * 0.75f;
        foreach (var a in StairFeet(r)) yield return a.Middle;
        foreach (var c in _plan.Climbs)
        {
            var at = new Vector2(c.Bottom.X, c.Bottom.Z);
            if (c.From == r) yield return at - Compass.Flat(c.Facing) * 0.6f;
            if (c.To == r) yield return at + Compass.Flat(c.Facing) * 0.8f;
        }
        foreach (var h in _plan.Sea!.Hides.Where(h => h.Room == r)) yield return h.At + Compass.Flat(h.Facing) * 1.2f;
        foreach (var c in _plan.Controls) if (c.At.Y > r.Floor && c.At.Y < r.Ceiling && r.Holds(new Vector2(c.At.X, c.At.Z) + Compass.Flat(c.Facing) * 0.4f)) yield return new Vector2(c.At.X, c.At.Z) + Compass.Flat(c.Facing) * 0.5f;
        if (_plan.Sea.Dock.Room == r && Sea.Arrival(_plan).At is var start) yield return new(start.X, start.Z);
    }

    /// <summary>What belongs to the building itself: bunks, tanks, consoles and laboratory benches.</summary>
    private IEnumerable<Thing> Fitted(Room r)
    {
        var (kind, width, depth, height, most) = r.Job switch
        {
            "crew_quarters" => ("bunk", 2.3f, 1.0f, 1.95f, 4),
            "ballast_control" => ("vessel", 1.3f, 1.3f, 2.5f, 3), "filter_room" => ("vessel", 1.1f, 1.1f, 2.2f, 4), "pump_room" => ("vessel", 1.0f, 1.0f, 1.9f, 3), "reactor_room" => ("vessel", 2.2f, 2.2f, 2.9f, 1),
            "control_room" => ("desk", 2.8f, 0.8f, 0.95f, 2), "sonar_room" => ("desk", 2.2f, 0.8f, 0.95f, 2), "radio_room" => ("desk", 2.0f, 0.8f, 0.95f, 1),
            "wet_lab" or "specimen_room" or "laboratory" => ("bench", 2.4f, 0.8f, 0.92f, 3),
            _ => ("", 0f, 0f, 0f, 0),
        };
        for (int i = 1; i <= most; i++)
        {
            string id = $"{r.Id}_{kind}_{i}";
            yield return AtWall(r, $"{kind} {i}", width, depth, kind == "vessel" ? 0.3f : 0.03f, (foot, facing) => _plan.Fixtures.Add(new(id, kind, r, foot, height, facing)), front: 0.9f, closes: true);
        }
    }

    private IEnumerable<Thing> Tables(Room r)
    {
        if (!Groups.TryGetValue(r.Job, out var g)) yield break;
        var b = r.Bounds.Metres;
        // The table, a hand's breadth, and the seats: as one rectangle.
        float across = g.Table.Depth + 2 * (g.Seat.Depth + 0.08f), along = MathF.Max(g.Table.Width, g.Seat.Width);
        var spots = new List<(Area, int)>();
        for (float x = b.X0 + 1; x < b.X1; x += 0.5f) for (float z = b.Z0 + 1; z < b.Z1; z += 0.5f) for (int way = 0; way < 2; way++)
        {
            var foot = way == 1 ? Area.Around(new(x, z), along, across) : Area.Around(new(x, z), across, along);
            if (Inside(r, foot.Grow(0.9f))) spots.Add((foot, way));
        }
        for (int i = 1; i <= g.Most; i++)
        {
            string name = $"table {i}";
            yield return new(name, spots, foot => foot.Grow(0.7f), (foot, _) => foot.Grow(0.7f), (foot, facing) =>
            {
                Put(r, g.Table, foot.Middle, facing, name);
                var rng = Rng.For(r.Dice, "seats " + name);
                foreach (int side in new[] { -1, 1 }) for (int k = 0; k < g.SeatsEachSide; k++)
                {
                    // Somebody left in a hurry, so here and there a chair is missing.
                    if (rng.Chance(0.2f)) continue;
                    float s = g.SeatsEachSide == 1 ? 0 : (k / (g.SeatsEachSide - 1f) - 0.5f) * (along - g.Seat.Width - 0.2f);
                    Put(r, g.Seat, foot.Middle + Compass.Flat(facing) * (side * (across - g.Seat.Depth) / 2) + Compass.Flat(facing + 1) * s, side > 0 ? facing + 2 & 3 : facing, $"{name} seat {side} {k}");
                }
            }, true);
        }
    }
}
