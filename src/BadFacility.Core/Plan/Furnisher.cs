using System.Numerics;

namespace BadFacility.Core;

/// <summary>
/// Leaves places for props, and stands what no other tool makes yet along the walls: laboratory benches, the control desk, server racks, cells.
/// Openings stay free, and what stands in the middle of a room leaves a way around it.
/// </summary>
internal sealed class Furnisher
{
    /// <param name="Tag">cover: something to hide behind.</param>
    private sealed record Want(string Type, float Width, float Height, float Depth, int Most, string? Tag = null);

    // Sizes lie inside the limits that BadProps gives for each type.
    private static readonly Dictionary<string, Want[]> ByJob = new()
    {
        ["lift_lobby"] = [new("cargo_pallet", 1.2f, 1.5f, 1.0f, 2, "cover"), new("modern_bench", 1.6f, 0.45f, 0.4f, 2), new("rubbish_bin", 0.6f, 1.1f, 0.7f, 1), new("shipping_crate", 1.4f, 1.4f, 1.4f, 1, "cover")],
        ["guard_post"] = [new("weapon_locker", 1.0f, 1.9f, 0.5f, 3), new("modern_table", 1.4f, 0.75f, 0.8f, 1), new("ammo_crate", 0.9f, 0.4f, 0.4f, 2), new("modern_chair", 0.45f, 0.85f, 0.5f, 1)],
        ["generator_hall"] = [new("electrical_cabinet", 1.2f, 1.9f, 0.5f, 4), new("oil_drum", 0.6f, 0.9f, 0.6f, 4), new("modern_workbench", 1.8f, 0.95f, 0.7f, 1), new("cargo_pallet", 1.2f, 1.5f, 1.0f, 2, "cover")],
        ["control_room"] = [new("electrical_cabinet", 0.9f, 1.8f, 0.5f, 3), new("modern_table", 1.6f, 0.75f, 0.8f, 1), new("modern_chair", 0.45f, 0.85f, 0.5f, 2)],
        ["store"] = [new("modern_shelf", 2.0f, 2.2f, 0.6f, 5), new("cargo_pallet", 1.2f, 1.6f, 1.0f, 3, "cover"), new("jerry_can", 0.35f, 0.47f, 0.17f, 3), new("plastic_drum", 0.6f, 0.95f, 0.6f, 3)],
        ["laboratory"] = [new("modern_shelf", 1.2f, 2.0f, 0.4f, 2), new("sink_unit", 1.4f, 0.9f, 0.6f, 1), new("modern_stool", 0.36f, 0.6f, 0.36f, 3), new("electrical_cabinet", 0.9f, 1.8f, 0.5f, 1)],
        ["shaft_room"] = [new("water_tank", 1.2f, 1.6f, 1.2f, 1, "cover"), new("toolbox", 0.62f, 0.32f, 0.28f, 1), new("oil_drum", 0.6f, 0.9f, 0.6f, 2)],
        ["great_hall"] = [new("modern_bench", 1.6f, 0.45f, 0.4f, 5), new("vending_machine", 1.0f, 1.9f, 0.8f, 2), new("rubbish_bin", 0.6f, 1.1f, 0.7f, 2), new("modern_table", 1.6f, 0.75f, 0.8f, 3)],
        ["warehouse"] = [new("cargo_pallet", 1.2f, 1.6f, 1.0f, 6, "cover"), new("shipping_crate", 1.4f, 1.4f, 1.4f, 4, "cover"), new("oil_drum", 0.6f, 0.9f, 0.6f, 4), new("plastic_drum", 0.6f, 0.95f, 0.6f, 3)],
        ["barracks"] = [new("modern_bed", 1.0f, 0.8f, 2.0f, 5), new("modern_shelf", 1.2f, 2.0f, 0.4f, 3), new("weapon_locker", 1.0f, 1.9f, 0.5f, 3), new("modern_table", 1.4f, 0.75f, 0.8f, 1), new("modern_bench", 1.6f, 0.45f, 0.4f, 3)],
        ["workshop"] = [new("modern_workbench", 1.8f, 0.95f, 0.7f, 3), new("toolbox", 0.62f, 0.32f, 0.28f, 2), new("modern_shelf", 2.0f, 2.2f, 0.6f, 2), new("oil_drum", 0.6f, 0.9f, 0.6f, 2)],
        ["archive"] = [new("modern_shelf", 2.0f, 2.2f, 0.4f, 6), new("modern_table", 1.4f, 0.75f, 0.8f, 1), new("modern_chair", 0.45f, 0.85f, 0.5f, 1)],
        ["pump_room"] = [new("water_tank", 1.2f, 1.6f, 1.2f, 3, "cover"), new("electrical_cabinet", 0.9f, 1.8f, 0.5f, 2), new("plastic_drum", 0.6f, 0.95f, 0.6f, 2)],
        ["office"] = [new("modern_table", 1.4f, 0.75f, 0.8f, 3), new("modern_chair", 0.45f, 0.85f, 0.5f, 3), new("modern_drawer_chest", 0.8f, 1.2f, 0.45f, 2), new("modern_cupboard", 1.1f, 1.9f, 0.55f, 1), new("rubbish_bin", 0.6f, 1.1f, 0.7f, 1)],
        ["server_room"] = [new("electrical_cabinet", 0.9f, 1.8f, 0.5f, 2), new("modern_table", 1.4f, 0.75f, 0.8f, 1), new("modern_chair", 0.45f, 0.85f, 0.5f, 1)],
        ["cold_store"] = [new("fridge", 0.9f, 2.0f, 0.8f, 4), new("modern_shelf", 1.6f, 2.2f, 0.5f, 3), new("gas_bottle", 0.4f, 1.6f, 0.4f, 2)],
        ["containment_hall"] = [new("electrical_cabinet", 0.9f, 1.8f, 0.5f, 2), new("gas_bottle", 0.4f, 1.6f, 0.4f, 2)],
        ["infirmary"] = [new("modern_bed", 1.0f, 0.8f, 2.0f, 4), new("modern_cupboard", 1.1f, 1.9f, 0.55f, 2), new("sink_unit", 1.4f, 0.9f, 0.6f, 1), new("modern_stool", 0.36f, 0.6f, 0.36f, 2)],
        ["mess_hall"] = [new("modern_table", 2.0f, 0.75f, 0.9f, 4), new("modern_bench", 1.8f, 0.45f, 0.4f, 5), new("vending_machine", 1.0f, 1.9f, 0.8f, 1), new("rubbish_bin", 0.6f, 1.1f, 0.7f, 1)],
        ["kitchen"] = [new("gas_cooker", 0.8f, 0.9f, 0.7f, 2), new("sink_unit", 1.4f, 0.9f, 0.6f, 2), new("fridge", 0.7f, 1.8f, 0.7f, 2), new("modern_kitchen_table", 1.6f, 0.9f, 0.7f, 2), new("modern_shelf", 1.4f, 2.0f, 0.5f, 1)],
        ["washroom"] = [new("toilet", 0.4f, 0.8f, 0.65f, 5), new("sink_unit", 1.4f, 0.9f, 0.6f, 3), new("washing_machine", 0.6f, 0.85f, 0.6f, 2)],
        ["radio_room"] = [new("modern_table", 1.6f, 0.75f, 0.8f, 2), new("electrical_cabinet", 0.9f, 1.8f, 0.5f, 3), new("modern_chair", 0.45f, 0.85f, 0.5f, 2)],
        ["briefing_room"] = [new("modern_bench", 1.8f, 0.45f, 0.4f, 5), new("modern_table", 1.6f, 0.75f, 0.8f, 1), new("television", 0.9f, 0.7f, 0.5f, 1)],
        ["cell_block"] = [new("modern_table", 1.4f, 0.75f, 0.8f, 1), new("modern_chair", 0.45f, 0.85f, 0.5f, 1), new("weapon_locker", 1.0f, 1.9f, 0.5f, 1)],
        ["armoury"] = [new("weapon_locker", 1.0f, 1.9f, 0.5f, 6), new("ammo_crate", 0.9f, 0.4f, 0.4f, 5), new("modern_shelf", 2.0f, 2.2f, 0.6f, 2), new("modern_workbench", 1.8f, 0.95f, 0.7f, 1)],
        ["vehicle_hall"] = [new("tyre_stack", 0.8f, 1.1f, 0.8f, 5, "cover"), new("oil_drum", 0.6f, 0.9f, 0.6f, 5), new("modern_workbench", 1.8f, 0.95f, 0.7f, 2), new("jerry_can", 0.35f, 0.47f, 0.17f, 4)],
        ["munitions_store"] = [new("ammo_crate", 0.9f, 0.4f, 0.4f, 8), new("shipping_crate", 1.4f, 1.4f, 1.4f, 4, "cover"), new("cargo_pallet", 1.2f, 1.6f, 1.0f, 4, "cover")],
        ["missile_silo"] = [new("electrical_cabinet", 0.9f, 1.8f, 0.5f, 2), new("gas_bottle", 0.4f, 1.6f, 0.4f, 3)],
        ["seed_vault"] = [new("modern_shelf", 2.0f, 2.2f, 0.5f, 7), new("fridge", 0.9f, 2.0f, 0.8f, 2), new("modern_table", 1.4f, 0.75f, 0.8f, 1)],
        ["assembly_hall"] = [new("modern_bench", 1.8f, 0.45f, 0.4f, 7), new("vending_machine", 1.0f, 1.9f, 0.8f, 2), new("modern_table", 2.0f, 0.75f, 0.9f, 4), new("rubbish_bin", 0.6f, 1.1f, 0.7f, 2)],
        ["food_store"] = [new("cargo_pallet", 1.2f, 1.6f, 1.0f, 7, "cover"), new("plastic_drum", 0.6f, 0.95f, 0.6f, 5), new("plastic_crate", 0.6f, 0.3f, 0.4f, 5)],
        ["water_hall"] = [new("water_tank", 1.2f, 1.6f, 1.2f, 2, "cover"), new("electrical_cabinet", 0.9f, 1.8f, 0.5f, 1)],
        ["dormitory"] = [new("modern_bed", 1.0f, 0.8f, 2.0f, 9), new("modern_cupboard", 1.1f, 1.9f, 0.55f, 3), new("modern_stool", 0.36f, 0.6f, 0.36f, 2)],
        ["school_room"] = [new("modern_table", 1.2f, 0.7f, 0.7f, 5), new("modern_chair", 0.4f, 0.75f, 0.45f, 6), new("modern_shelf", 1.6f, 1.8f, 0.4f, 2)],
        ["switch_room"] = [new("electrical_cabinet", 1.2f, 1.9f, 0.5f, 8), new("modern_workbench", 1.8f, 0.95f, 0.7f, 1)],
        ["turbine_hall"] = [new("electrical_cabinet", 1.2f, 1.9f, 0.5f, 5), new("oil_drum", 0.6f, 0.9f, 0.6f, 5), new("modern_workbench", 1.8f, 0.95f, 0.7f, 2)],
        ["parts_store"] = [new("cargo_pallet", 1.2f, 1.6f, 1.0f, 5, "cover"), new("shipping_crate", 1.4f, 1.4f, 1.4f, 4, "cover"), new("oil_drum", 0.6f, 0.9f, 0.6f, 4)],
        ["reactor_hall"] = [new("electrical_cabinet", 0.9f, 1.8f, 0.5f, 3)],
        ["battery_room"] = [new("electrical_cabinet", 1.2f, 1.9f, 0.5f, 5), new("plastic_drum", 0.6f, 0.95f, 0.6f, 2)],
        ["stairwell"] = [new("rubbish_bin", 0.6f, 1.1f, 0.7f, 1), new("modern_bench", 1.6f, 0.45f, 0.4f, 1)],
        ["corridor"] = [new("oil_drum", 0.6f, 0.9f, 0.6f, 1), new("plastic_crate", 0.6f, 0.3f, 0.4f, 1)],
        ["lift_house"] = [new("shipping_crate", 1.2f, 1.2f, 1.2f, 2, "cover"), new("electrical_cabinet", 0.9f, 1.6f, 0.45f, 1), new("jerry_can", 0.35f, 0.47f, 0.17f, 2)],
    };

    private readonly Plan _plan;
    private readonly Rng _rng;
    private readonly Dictionary<Room, List<Area>> _full = [];

    public static void Fill(Plan plan, Rng rng) => _ = new Furnisher(plan, rng);

    private Furnisher(Plan plan, Rng rng)
    {
        (_plan, _rng) = (plan, rng);
        foreach (var r in plan.Rooms)
        {
            // In front of doors and vents nothing may stand, and nothing on the way to a button.
            var full = _full[r] = [.. plan.WaysOf(r).Where(w => w.Walkable).Select(w => Area.Before(w.Face(r), w.Into(r), w.Width + 0.6f, r.Kind == RoomKind.Corridor ? 1.4f : 2.4f))];
            full.AddRange(plan.Fixtures.Where(f => f.Room == r && f.Kind is not ("deck" or "ring") && (f.Kind != "slab" || f.Above < 5)).Select(f => f.Foot.Grow(f.Kind switch { "generator" => 1.2f, "rack" or "pillar" or "turbine" => 1.0f, _ => f.Machine ? 1.0f : 0.3f })));
            full.AddRange(plan.Controls.Where(c => r.Holds(new Vector2(c.At.X, c.At.Z) + Compass.Flat(c.Facing) * 0.4f)).Select(c => Area.Before(new Vector2(c.At.X, c.At.Z) - Compass.Flat(c.Facing) * 0.1f, c.Facing, 0.9f, 1)));
            foreach (var c in plan.Climbs.Where(c => !c.Lift && c.From == r)) full.Add(Area.Before(new Vector2(c.Bottom.X, c.Bottom.Z), c.Facing + 2 & 3, 1.6f, 1.6f));
        }
        Desk();
        foreach (var r in plan.Rooms.Where(r => r.Job == "laboratory")) Benches(r);
        // Rows of server racks, and cells of steel bars.
        foreach (var r in plan.Rooms.Where(r => r.Job is "server_room" or "battery_room")) Along(r, "server", 5, 1.8f, 0.9f, 2.1f);
        foreach (var r in plan.Rooms.Where(r => r.Job == "cell_block")) Along(r, "cell", 5, 2.4f, 2.4f, 2.6f);
        // The floor around the hole of a ladder is small enough without furniture.
        foreach (var r in plan.Rooms.Where(r => r.Kind is not RoomKind.Shaft and not RoomKind.Vent && r.Hole is null)) Furnish(r);
        foreach (var r in plan.Rooms.Where(r => r.Job == "generator_hall" || r.Roles.Contains("arena") || r.Circular)) Cover(r);
    }

    private void Furnish(Room r)
    {
        foreach (var want in ByJob.GetValueOrDefault(r.Job) ?? [])
            for (int i = _rng.Whole(want.Most > 1 ? 1 : 0, want.Most); i > 0; i--)
                if (AlongWall(r, want.Width, want.Depth, 0.06f) is { } spot) Put(r, want, spot.Foot.Middle, spot.Facing);
    }

    private void Put(Room r, Want want, Vector2 at, int facing) =>
        _plan.Places.Add(new($"place_{_plan.Places.Count + 1}", r, want.Type, new(want.Width, want.Height, want.Depth), "floor", Geo.Flat(at, r.Floor), facing, want.Tag is null ? ["modern", "worn"] : ["modern", "worn", want.Tag], (uint)_rng.Whole(1, 999_999)));

    /// <summary>A free piece of floor against a wall, looking into the room.</summary>
    private (Area Foot, int Facing)? AlongWall(Room r, float width, float depth, float gap)
    {
        var spots = new List<(Area, int)>();
        foreach (var e in r.Edges)
        {
            if (e.Along.X != 0 && e.Along.Y != 0) continue; // not across a cut corner
            int facing = Enumerable.Range(0, 4).First(d => Compass.Flat(d) == e.Inward);
            for (float s = width / 2 + 0.1f; s <= e.Length - width / 2 - 0.1f; s += 0.25f)
            {
                var foot = Area.Before(e.From + e.Along * s + e.Inward * gap, facing, width, depth);
                if (Fits(r, foot)) spots.Add((foot, facing));
            }
        }
        if (spots.Count == 0) return null;
        var spot = _rng.Pick(spots);
        _full[r].Add(spot.Item1.Grow(0.05f));
        return spot;
    }

    private bool Fits(Room r, Area foot)
    {
        if (_full[r].Any(f => f.Touches(foot))) return false;
        for (float x = foot.X0 + 0.02f; ; x = MathF.Min(x + 0.4f, foot.X1 - 0.02f))
        {
            for (float z = foot.Z0 + 0.02f; ; z = MathF.Min(z + 0.4f, foot.Z1 - 0.02f)) { if (r.At(Compass.SquareAt(x), Compass.SquareAt(z)) != Cell.Full) return false; if (z >= foot.Z1 - 0.03f) break; }
            if (x >= foot.X1 - 0.03f) return true;
        }
    }

    /// <summary>The desk under the window, from where one watches the machine.</summary>
    private void Desk()
    {
        var w = _plan.Ways.First(w => w.Kind == WayKind.Window);
        var r = _plan.Room("control_room");
        var foot = Area.Before(w.Face(r) + Compass.Flat(w.Into(r)) * 0.08f, w.Into(r), w.Width - 0.2f, 0.8f);
        if (!Fits(r, foot)) return;
        _plan.Fixtures.Add(new("desk_1", "desk", r, foot, 0.95f, w.Into(r)));
        _full[r].Add(foot.Grow(0.6f));
    }

    /// <summary>Built-in things of one kind side by side along the walls, as many as fit.</summary>
    private void Along(Room r, string kind, int most, float width, float depth, float height)
    {
        for (int i = 1; i <= most; i++) if (AlongWall(r, width, depth, 0.02f) is { } spot && StaysOpen(r, spot.Foot)) { _plan.Fixtures.Add(new($"{r.Id}_{kind}_{i}", kind, r, spot.Foot, height, spot.Facing)); _full[r].Add(Area.Before(spot.Foot.Middle, spot.Facing, width, depth / 2 + 1.2f)); }
    }

    /// <summary>Whether one still gets from every opening of a room to every other with one more thing in it. Two cells in a corner can close a door off.</summary>
    private bool StaysOpen(Room r, Area more)
    {
        const float body = 0.5f;
        var things = _plan.Fixtures.Where(f => f.Room == r && f.Above == 0).Select(f => f.Foot).Append(more).Select(a => a.Grow(body)).ToList();
        bool Free((int X, int Z) c)
        {
            Vector2 p = new(c.X * Compass.Square, c.Z * Compass.Square);
            return r.HoldsAll(Area.Around(p, 2 * body, 2 * body)) && !things.Any(t => t.Touches(Area.Around(p, 0.01f, 0.01f)));
        }
        var doors = _plan.WaysOf(r).Where(w => w.Walkable).Select(w => w.Face(r) + Compass.Flat(w.Into(r)) * 0.75f).Select(p => (X: Compass.SquareAt(p.X), Z: Compass.SquareAt(p.Y))).ToList();
        if (doors.Count == 0) return true;
        if (!doors.All(Free)) return false;
        var seen = new HashSet<(int X, int Z)> { doors[0] };
        var queue = new Queue<(int X, int Z)>(seen);
        while (queue.TryDequeue(out var at))
            foreach (var (dx, dz) in Compass.Ways) if (Free((at.X + dx, at.Z + dz)) && seen.Add((at.X + dx, at.Z + dz))) queue.Enqueue((at.X + dx, at.Z + dz));
        return doors.All(seen.Contains);
    }

    private void Benches(Room r)
    {
        for (int i = 1; i <= 3; i++) if (AlongWall(r, _rng.Pick(new[] { 2.4f, 3.0f }), 0.8f, 0.06f) is { } spot) _plan.Fixtures.Add(new($"bench_{i}", "bench", r, spot.Foot, 0.92f, spot.Facing));
        // One in the middle, if there is room to walk around it.
        var b = r.Bounds.Metres;
        var spots = new List<(Area, int)>();
        for (float x = b.X0; x < b.X1; x += 0.5f) for (float z = b.Z0; z < b.Z1; z += 0.5f) foreach (int way in new[] { 0, 1 })
        {
            var foot = way == 1 ? Area.Around(new(x, z), 2.8f, 1.5f) : Area.Around(new(x, z), 1.5f, 2.8f);
            if (Fits(r, foot.Grow(1.3f))) spots.Add((foot, way));
        }
        if (spots.Count == 0) return;
        var (area, facing) = _rng.Pick(spots);
        _plan.Fixtures.Add(new("island_1", "bench", r, area, 0.92f, facing));
        _full[r].Add(area.Grow(0.9f));
    }

    /// <summary>Things to hide behind, standing free between the machine and the doors.</summary>
    private void Cover(Room hall)
    {
        var kinds = new Want[] { new("sandbag_wall", 2.0f, 1.1f, 0.5f, 1, "cover"), new("shipping_crate", 1.4f, 1.4f, 1.4f, 1, "cover"), new("concrete_barrier", 2.0f, 1.0f, 0.6f, 1, "cover") };
        var b = hall.Bounds.Metres;
        for (int i = hall.Roles.Contains("arena") ? 9 : 5; i > 0; i--)
        {
            var want = _rng.Pick(kinds);
            var spots = new List<(Vector2, int)>();
            for (float x = b.X0 + 1; x < b.X1 - 1; x += 0.5f) for (float z = b.Z0 + 1; z < b.Z1 - 1; z += 0.5f) for (int way = 0; way < 4; way++)
            {
                var foot = Area.Around(new(x, z), way % 2 == 0 ? want.Depth : want.Width, way % 2 == 0 ? want.Width : want.Depth);
                // Two metres and a bit on all sides, so that even the widest get past.
                if (Fits(hall, foot.Grow(1.05f))) spots.Add((new(x, z), way));
            }
            if (spots.Count == 0) continue;
            var (at, facing) = _rng.Pick(spots);
            Put(hall, want, at, facing);
            _full[hall].Add(_plan.Places[^1].Foot.Grow(1.05f));
        }
    }
}
