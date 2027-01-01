using System.Numerics;

namespace BadFacility.Core;

/// <summary>
/// Leaves places for props, and stands what no other tool makes yet along the walls: laboratory benches, the control desk, server racks, cells.
/// Openings stay free, and what stands in the middle of a room leaves a way around it.
/// </summary>
internal sealed partial class Furnisher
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

    /// <summary>One thing that needs a place in a room.</summary>
    /// <param name="Name">Its own name in the room. Together with the dice of the room it decides which place it likes best.</param>
    /// <param name="Spots">All places that the shape of the room allows.</param>
    /// <param name="Needs">What has to be free around it.</param>
    /// <param name="Takes">What nothing else may use afterwards.</param>
    /// <param name="Closes">Whether it is so big that two of them could wall a door off.</param>
    private sealed record Thing(string Name, List<(Area Foot, int Facing)> Spots, Func<Area, Area> Needs, Func<Area, int, Area> Takes, Action<Area, int> Make, bool Closes = false);

    private readonly Plan _plan;
    /// <summary>Built-in things of each room, with the space that people need around them.</summary>
    private readonly Dictionary<Room, List<Area>> _built = [];
    /// <summary>In front of doors and vents nothing may stand, and nothing on the way to a button.</summary>
    private readonly Dictionary<Room, List<Area>> _ways = [];

    public static void Fill(Plan plan) => _ = new Furnisher(plan, true);

    private Furnisher(Plan plan, bool fill)
    {
        _plan = plan;
        if (!fill) return;
        if (plan.Sea is { } sea) { FillSunken(sea); return; }
        foreach (var r in plan.Rooms)
        {
            var ways = _ways[r] = [.. plan.WaysOf(r).Where(w => w.Walkable).Select(w => Area.Before(w.Face(r), w.Into(r), w.Width + 0.6f, r.Kind == RoomKind.Corridor ? 1.4f : 2.4f))];
            ways.AddRange(plan.Controls.Where(c => r.Holds(new Vector2(c.At.X, c.At.Z) + Compass.Flat(c.Facing) * 0.4f)).Select(c => Area.Before(new Vector2(c.At.X, c.At.Z) - Compass.Flat(c.Facing) * 0.1f, c.Facing, 0.9f, 1)));
            foreach (var c in plan.Climbs.Where(c => !c.Lift && c.From == r)) ways.Add(Area.Before(new Vector2(c.Bottom.X, c.Bottom.Z), c.Facing + 2 & 3, 1.6f, 1.6f));
            ways.AddRange(StairFeet(r));
            _built[r] = [.. plan.Fixtures.Where(f => f.Room == r && f.Kind is not ("deck" or "ring" or "bridge" or "perch") && (f.Kind != "slab" || f.Above < 5)).Select(f => f.Foot.Grow(f.Kind switch { "generator" => 1.2f, "rack" or "pillar" or "turbine" => 1.0f, _ => f.Machine ? 1.0f : 0.3f }))];
        }
        Desk();
        // The floor around the hole of a ladder is small enough without furniture.
        foreach (var r in plan.Rooms.Where(r => r.Kind is not RoomKind.Shaft and not RoomKind.Vent && r.Hole is null))
        {
            Arrange(r, [.. Benches(r), .. Rows(r), .. Furniture(r)]);
            if (r.Job == "generator_hall" || r.Roles.Contains("arena") || r.Circular) Arrange(r, [.. Cover(r)]);
        }
    }

    /// <summary>
    /// Finds a place for each thing, in two rounds. First as if the room had no doors, so that a room with the same dice always gets the same
    /// answer. Then whatever stands in front of a door or a button looks for another place, and nothing else moves because of it. The room
    /// remembers these, so that they too stay when it is locked.
    /// </summary>
    private void Arrange(Room r, List<Thing> things)
    {
        List<Area> built = _built[r], ways = _ways[r], full = [.. built];
        (Area Foot, int Facing)? Find(Thing t, IEnumerable<Area> besides)
        {
            var free = t.Spots.Where(s => { var need = t.Needs(s.Foot); return !full.Any(f => f.Touches(need)) && !besides.Any(f => f.Touches(need)); }).ToList();
            return free.Count == 0 ? null : Rng.Steady(r.Dice, t.Name, free, Mark);
        }
        static (int, int, int) Mark((Area Foot, int Facing) s) => ((int)MathF.Round(s.Foot.Middle.X * 100), (int)MathF.Round(s.Foot.Middle.Y * 100), s.Facing);
        var wished = new List<(Thing Thing, Area Foot, int Facing)>();
        foreach (var t in things) if (Find(t, []) is { } spot) { wished.Add((t, spot.Foot, spot.Facing)); full.Add(t.Takes(spot.Foot, spot.Facing)); }

        bool Stays((Thing Thing, Area Foot, int Facing) w) { var need = w.Thing.Needs(w.Foot); return !ways.Any(f => f.Touches(need)); }
        // In a locked room some have moved before.
        var before = _plan.Recipe.Locks.FirstOrDefault(l => l.Room == r.Id && l.State != LockState.New)?.Moved.ToDictionary(m => m.Thing, m => (m.X, m.Z, m.Facing)) ?? [];
        for (int i = 0; i < wished.Count; i++)
        {
            var (t, _, _) = wished[i];
            if (before.TryGetValue(t.Name, out var mark) && t.Spots.FindIndex(s => Mark(s) == mark) is >= 0 and var at) (wished[i], r.Moved[t.Name]) = ((t, t.Spots[at].Foot, t.Spots[at].Facing), mark);
        }
        full = [.. built, .. wished.Where(Stays).Select(w => w.Thing.Takes(w.Foot, w.Facing))];
        foreach (var w in wished.OrderBy(w => Stays(w) ? 0 : 1))
        {
            var spot = Stays(w) ? (w.Foot, w.Facing) : Find(w.Thing, ways);
            // The leg of an L can be so narrow that two beds wall it off, and the foot of stairs lies between them and a wall.
            if (spot is not { } s || (w.Thing.Closes || r.Corners.Any(c => c.Notch) || StairFeet(r).Any() || _plan.Sea is not null) && !StaysOpen(r, s.Foot)) continue;
            if (!Stays(w)) r.Moved[w.Thing.Name] = Mark(s);
            var (places, fixtures) = (_plan.Places.Count, _plan.Fixtures.Count);
            w.Thing.Make(s.Foot, s.Facing);
            if (_round.Contains(r) && !SunkenProof.FitsThrough(_plan, r, SunkenProof.Stalker))
            {
                // What walks around in a sunken station no longer gets past, so this goes again.
                _plan.Places.RemoveRange(places, _plan.Places.Count - places);
                _plan.Fixtures.RemoveRange(fixtures, _plan.Fixtures.Count - fixtures);
                continue;
            }
            full.Add(w.Thing.Takes(s.Foot, s.Facing));
        }
        built.AddRange(full.Except(built).ToList());
    }

    private IEnumerable<Thing> Furniture(Room r)
    {
        var rng = Rng.For(r.Dice, "furniture");
        foreach (var want in (_plan.Sea is null ? null : Sunken.GetValueOrDefault(r.Job)) ?? ByJob.GetValueOrDefault(r.Job) ?? [])
            for (int i = rng.Whole(want.Most > 1 ? 1 : 0, want.Most); i > 0; i--)
            {
                string name = $"{want.Type} {i}";
                yield return AtWall(r, name, want.Width, want.Depth, 0.06f, (foot, facing) => Put(r, want, foot.Middle, facing, name));
            }
    }

    private void Put(Room r, Want want, Vector2 at, int facing, string name) =>
        _plan.Places.Add(new($"place_{_plan.Places.Count + 1}", r, want.Type, new(want.Width, want.Height, want.Depth), "floor", Geo.Flat(at, r.Floor), facing, want.Tag is null ? ["modern", "worn"] : ["modern", "worn", want.Tag], (uint)Rng.For(r.Dice, "prop " + name).Whole(1, 999_999)));

    /// <summary>Something that stands against a wall and looks into the room.</summary>
    /// <param name="front">How much floor before it belongs to it.</param>
    private static Thing AtWall(Room r, string name, float width, float depth, float gap, Action<Area, int> make, float front = 0, bool closes = false)
    {
        var spots = new List<(Area, int)>();
        foreach (var e in r.Edges)
        {
            if (e.Along.X != 0 && e.Along.Y != 0) continue; // not across a cut corner
            int facing = Enumerable.Range(0, 4).First(d => Compass.Flat(d) == e.Inward);
            for (float s = width / 2 + 0.1f; s <= e.Length - width / 2 - 0.1f; s += 0.25f)
            {
                var foot = Area.Before(e.From + e.Along * s + e.Inward * gap, facing, width, depth);
                if (Inside(r, foot)) spots.Add((foot, facing));
            }
        }
        return new(name, spots, foot => foot, (foot, facing) => front > 0 ? Area.Before(foot.Middle, facing, width, depth / 2 + front) : foot.Grow(0.05f), make, closes);
    }

    private static bool Inside(Room r, Area foot)
    {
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
        if (!Inside(r, foot) || _ways[r].Any(a => a.Touches(foot))) return;
        _plan.Fixtures.Add(new("desk_1", "desk", r, foot, 0.95f, w.Into(r)));
        _built[r].Add(foot.Grow(0.6f));
    }

    /// <summary>Rows of server racks along the walls, and cells of steel bars.</summary>
    private IEnumerable<Thing> Rows(Room r)
    {
        var (kind, width, depth, height) = r.Job switch { "server_room" or "battery_room" => ("server", 1.8f, 0.9f, 2.1f), "cell_block" => ("cell", 2.4f, 2.4f, 2.6f), _ => ("", 0f, 0f, 0f) };
        if (kind != "") for (int i = 1; i <= 5; i++)
        {
            string id = $"{r.Id}_{kind}_{i}";
            yield return AtWall(r, $"{kind} {i}", width, depth, 0.02f, (foot, facing) => _plan.Fixtures.Add(new(id, kind, r, foot, height, facing)), front: 1.2f, closes: true);
        }
    }

    /// <summary>The floor before the lowest step of all stairs in a room.</summary>
    private IEnumerable<Area> StairFeet(Room r)
    {
        foreach (var f in _plan.Fixtures.Where(f => f.Room == r && f.Kind == "stairs" && f.Above == 0))
        {
            var (run, width) = f.Facing % 2 == 0 ? (f.Foot.Width, f.Foot.Length) : (f.Foot.Length, f.Foot.Width);
            yield return Area.Before(f.Foot.Middle - Compass.Flat(f.Facing) * (run / 2), f.Facing + 2 & 3, width, Planner.StairFoot);
        }
    }

    /// <summary>Whether one still gets from every opening of a room, and from the foot of its stairs, to every other with one more thing in it. Two cells in a corner can close a door off, and two beds the leg of an L.</summary>
    private bool StaysOpen(Room r, Area more)
    {
        if (_plan.Sea is not null) return SunkenStaysOpen(r, more);
        const float body = 0.5f;
        var things = _plan.Fixtures.Where(f => f.Room == r && f.Above == 0).Select(f => f.Foot).Concat(_plan.Places.Where(p => p.Room == r && p.Mount == "floor").Select(p => p.Foot)).Concat(Solids(r)).Append(more).Select(a => a.Grow(body)).ToList();
        bool Free((int X, int Z) c)
        {
            Vector2 p = new(c.X * Compass.Square, c.Z * Compass.Square);
            return r.HoldsAll(Area.Around(p, 2 * body, 2 * body)) && !things.Any(t => t.Touches(Area.Around(p, 0.01f, 0.01f)));
        }
        var doors = _plan.WaysOf(r).Where(w => w.Walkable).Select(w => w.Face(r) + Compass.Flat(w.Into(r)) * 0.75f).Concat(StairFeet(r).Select(a => a.Middle)).Select(p => (X: Compass.SquareAt(p.X), Z: Compass.SquareAt(p.Y))).ToList();
        if (doors.Count == 0) return true;
        if (!doors.All(Free)) return false;
        var seen = new HashSet<(int X, int Z)> { doors[0] };
        var queue = new Queue<(int X, int Z)>(seen);
        while (queue.TryDequeue(out var at))
            foreach (var (dx, dz) in Compass.Ways) if (Free((at.X + dx, at.Z + dz)) && seen.Add((at.X + dx, at.Z + dz))) queue.Enqueue((at.X + dx, at.Z + dz));
        return doors.All(seen.Contains);
    }

    private IEnumerable<Thing> Benches(Room r)
    {
        if (r.Job != "laboratory") yield break;
        var rng = Rng.For(r.Dice, "benches");
        for (int i = 1; i <= 3; i++)
        {
            string id = $"bench_{i}";
            yield return AtWall(r, id, rng.Pick(new[] { 2.4f, 3.0f }), 0.8f, 0.06f, (foot, facing) => _plan.Fixtures.Add(new(id, "bench", r, foot, 0.92f, facing)));
        }
        // One in the middle, if there is room to walk around it.
        var b = r.Bounds.Metres;
        var spots = new List<(Area, int)>();
        for (float x = b.X0; x < b.X1; x += 0.5f) for (float z = b.Z0; z < b.Z1; z += 0.5f) foreach (int way in new[] { 0, 1 })
        {
            var foot = way == 1 ? Area.Around(new(x, z), 2.8f, 1.5f) : Area.Around(new(x, z), 1.5f, 2.8f);
            if (Inside(r, foot.Grow(1.3f))) spots.Add((foot, way));
        }
        yield return new("island", spots, foot => foot.Grow(1.3f), (foot, _) => foot.Grow(0.9f), (foot, facing) => _plan.Fixtures.Add(new("island_1", "bench", r, foot, 0.92f, facing)));
    }

    /// <summary>Things to hide behind, standing free between the machine and the doors.</summary>
    private IEnumerable<Thing> Cover(Room hall)
    {
        var kinds = new Want[] { new("sandbag_wall", 2.0f, 1.1f, 0.5f, 1, "cover"), new("shipping_crate", 1.4f, 1.4f, 1.4f, 1, "cover"), new("concrete_barrier", 2.0f, 1.0f, 0.6f, 1, "cover") };
        var b = hall.Bounds.Metres;
        var rng = Rng.For(hall.Dice, "cover");
        for (int i = hall.Roles.Contains("arena") ? 9 : 5; i > 0; i--)
        {
            var want = rng.Pick(kinds);
            string name = $"cover {i}";
            var spots = new List<(Area, int)>();
            for (float x = b.X0 + 1; x < b.X1 - 1; x += 0.5f) for (float z = b.Z0 + 1; z < b.Z1 - 1; z += 0.5f) for (int way = 0; way < 4; way++)
            {
                var foot = Area.Around(new(x, z), way % 2 == 0 ? want.Depth : want.Width, way % 2 == 0 ? want.Width : want.Depth);
                // Two metres and a bit on all sides, so that even the widest get past.
                if (Inside(hall, foot.Grow(1.05f))) spots.Add((foot, way));
            }
            yield return new(name, spots, foot => foot.Grow(1.05f), (foot, _) => foot.Grow(1.05f), (foot, facing) => Put(hall, want, foot.Middle, facing, name));
        }
    }
}
