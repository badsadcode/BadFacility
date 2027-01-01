using System.Numerics;

namespace BadFacility.Core;

/// <summary>The second half: what the rooms are for, which parts fill with water as one, and what stands in them.</summary>
public sealed partial class SunkenPlanner
{
    private static readonly Dictionary<string, string[]> Jobs = new()
    {
        ["energy"] = ["pump_room", "ballast_control", "battery_room", "reactor_room", "filter_room", "workshop", "switch_room", "parts_store"],
        ["living"] = ["crew_quarters", "mess_hall", "infirmary", "galley", "washroom", "recreation_room", "laundry"],
        ["command"] = ["control_room", "sonar_room", "server_room", "radio_room", "office", "archive"],
        ["landmark"] = ["observation_room", "wet_lab", "specimen_room"],
    };
    private static readonly Dictionary<string, string> Departments = new()
    {
        ["energy"] = "energy", ["living"] = "living", ["command"] = "command", ["landmark"] = "research", ["purpose"] = "research", ["dock"] = "entrance", ["escape"] = "technical",
    };

    /// <summary>Gives every room its job and its id. The generator gets the largest room on the main floor of its building, which never floods.</summary>
    private void Name(List<Site> sites)
    {
        var used = new Dictionary<string, int>();
        bool generator = false;
        foreach (var s in sites)
        {
            string theme = s.Block.Theme;
            string[] jobs = Jobs.GetValueOrDefault(theme) ?? ["observation_room", .. _purpose.Extras.Concat(_purpose.Sides).Select(w => w.Job).Distinct()];
            var rooms = s.Block.Rooms.Where(r => r.Job == "").OrderBy(r => r.Level == _main ? 0 : 1).ThenBy(r => r.Index).ToList();
            if (s.Prize is { } prize) { prize.Job = _purpose.Prize.Job; rooms.Remove(prize); }
            if (theme == "energy" && !generator)
            {
                generator = true;
                var hall = rooms.Where(r => r.Level == _main && GeneratorSpots(r).Count > 0).MaxBy(r => r.Size) ?? throw new Stuck("the generator");
                hall.Job = "generator_hall";
                rooms.Remove(hall);
            }
            foreach (var r in rooms) { int n = used[theme] = used.GetValueOrDefault(theme) + 1; r.Job = jobs[(n - 1) % jobs.Length]; }
            foreach (var r in s.Block.Rooms) r.Department = r.Kind == RoomKind.Corridor || r.Job == "stairwell" ? "technical" : Departments[theme];
        }
        // Corridors and passages have their ids already. Of everything else the second one is called _2.
        foreach (var same in _plan.Rooms.Where(r => r.Id == "").GroupBy(r => r.Job)) { int n = 0; foreach (var r in same) r.Id = ++n == 1 ? r.Job : $"{r.Job}_{n}"; }
        foreach (var r in _plan.Rooms) r.Dice = (uint)Rng.Key(_recipe.Seed, r.Id);
    }

    private static IEnumerable<Area> Fronts(Plan plan, Room r) => plan.WaysOf(r).Where(w => w.Walkable).Select(w => Area.Before(w.Face(r), w.Into(r), w.Width + 0.4f, 1.3f));

    private List<(Area Foot, int Facing)> GeneratorSpots(Room r)
    {
        var spots = new List<(Area, int)>();
        var keep = Fronts(_plan, r).Concat(_things.Where(t => t.Room == r).Select(t => t.Foot)).ToList();
        for (int facing = 0; facing < 2; facing++) for (int x = r.Bounds.X0; x < r.Bounds.X1; x++) for (int z = r.Bounds.Z0; z < r.Bounds.Z1; z++)
        {
            var foot = Area.Around(new Vector2(x, z) * Compass.Square, facing == 0 ? 1.4f : 3, facing == 0 ? 3 : 1.4f);
            // Whoever starts it needs room in front of the switch.
            var before = Area.Before(foot.Middle + Compass.Flat(facing) * 0.7f, facing, 1.4f, 1.6f);
            if (r.HoldsAll(foot.Grow(1)) && r.HoldsAll(before) && !keep.Any(k => k.Touches(before)) && !keep.Any(k => k.Touches(foot.Grow(0.2f)))) spots.Add((foot, facing));
        }
        return spots;
    }

    /// <summary>
    /// Each building is one watertight section, each passage and each airlock another. Then the water comes in, and every pressure door that
    /// holds it back is shut.
    /// </summary>
    private void Divide(List<Site> sites)
    {
        foreach (var s in sites)
        {
            var section = new Section(s.Block.Id, [.. s.Block.Rooms.Where(r => r != _dockLock && r != _escapeLock)]);
            float main = FloorOf(_main);
            section.Water = s.Water switch
            {
                "wade" => main + _rng.Between(0.3f, 0.9f),
                // Up to just below the main floor, or so low that one wonders what lies under the surface.
                "lower" => main - (_rng.Chance(0.5f) ? _rng.Between(0.3f, 1.0f) : _rng.Between(1.5f, 2.6f)),
                "all" => _rng.Chance(0.6f) ? section.Top : main + _rng.Between(2.2f, 3.0f),
                _ => null,
            };
            _sea.Sections.Add(section);
        }
        foreach (var r in _plan.Rooms.Where(r => r.Job == "passage")) _sea.Sections.Add(new(r.Id, [r]));
        foreach (var (name, room) in new[] { ("airlock_dock", _dockLock), ("airlock_escape", _escapeLock) }) _sea.Sections.Add(new(name, [room]));

        var owner = _sea.Sections.SelectMany(s => s.Rooms.Select(r => (r, s))).ToDictionary(p => p.r, p => p.s);
        for (int i = 0; i < _plan.Ways.Count; i++)
        {
            var w = _plan.Ways[i];
            if (w.Kind != WayKind.Bulkhead) continue;
            bool wet = new[] { w.A, w.B! }.Any(r => owner[r].Water > w.Bottom), locks = w.A == _dockLock || w.B == _dockLock || w.A == _escapeLock || w.B == _escapeLock;
            if (wet || locks) _plan.Ways[i] = w with { State = "shut" };
        }
        foreach (var (name, room) in new[] { ("airlock_dock", _dockLock), ("airlock_escape", _escapeLock) })
        {
            var doors = _plan.WaysOf(room).Where(w => w.Walkable).ToList();
            if (doors.Count != 2) throw new Stuck("an airlock");
            // The outer one is that towards the boat or the sea.
            var outer = doors.FirstOrDefault(w => w.B is null || w.Other(room) == _pool) ?? throw new Stuck("an airlock");
            _sea.Airlocks.Add(new(name, room, doors.First(w => w != outer), outer));
        }
    }

    private void Equip(List<Site> sites)
    {
        var hall = _plan.Room("generator_hall");
        var (foot, facing) = _rng.Pick(GeneratorSpots(hall));
        _plan.Fixtures.Add(new("generator_1", "generator", hall, foot, 2.4f, facing));
        _things.Add((hall, foot.Grow(0.3f)));
        _things.Add((hall, Area.Before(foot.Middle + Compass.Flat(facing) * 0.7f, facing, 1.2f, 1.3f)));
        _plan.Controls.Add(new("start_generator_1", "switch", "generator_1", Geo.Flat(foot.Middle + Compass.Flat(facing) * 0.75f, hall.Floor + 1.3f), facing));
        Screens();
        Pumps();
        foreach (var s in sites) Windows(s);
        Hang();
        Hides(sites);
        Buttresses(sites);
    }

    /// <summary>
    /// Wherever one could see too far, a screen of concrete stands in the line: free in a room, or as a spur on the wall of a corridor. The
    /// stalker still gets past each of them.
    /// </summary>
    private void Screens()
    {
        const float wide = 2, thick = 0.6f, pass = 1.35f;
        int n = 0;
        for (int level = 1; level <= _recipe.Depth; level++)
            while (Sight.TooFar(_plan, level, SunkenProof.SightLimit) is { Count: > 0 } lines)
            {
                // A screen for the worst line often ends others too. Those wait for the next look.
                var fresh = new List<Area>();
                foreach (var (from, to) in lines)
                {
                    if (fresh.Any(f => Enumerable.Range(0, 200).Any(i => f.Holds(Vector2.Lerp(from, to, i / 199f))))) continue;
                    if (++n > 90 || Screen(level, from, to) is not { } foot) throw new Stuck("a screen");
                    fresh.Add(foot);
                }
            }

        Area? Screen(int level, Vector2 from, Vector2 to)
        {
            // As near to the middle of the line as possible, so that both halves are short.
            foreach (float t in Enumerable.Range(0, 31).Select(i => 0.5f + (i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * 0.025f))
            {
                var p = Vector2.Lerp(from, to, t);
                var room = _plan.Rooms.FirstOrDefault(r => r.Level == level && r.Holds(p));
                if (room is null || room.Job is "stairwell" or "airlock" or "divers_lock") continue;
                var along = to - from;
                int side = MathF.Abs(along.X) > MathF.Abs(along.Y) ? 1 : 0;
                // How far it is to the walls on both sides. Where nobody fits between, the screen grows onto the wall.
                float Free(int way) { float d = 0; while (d < 20 && room.Holds(p + Compass.Flat(way) * (d + 0.05f))) d += 0.05f; return d; }
                float right = Free(side), left = Free(side + 2), a = wide / 2, b = wide / 2;
                if (right - a < pass) a = right;
                if (left - b < pass) b = left;
                if (a == right && b == left)
                {
                    // A spur from the nearer wall, across the line and a little further.
                    if (right < left) b = MathF.Min(0.6f, left - pass); else a = MathF.Min(0.6f, right - pass);
                    if (a < 0.4f || b < 0.4f) continue;
                }
                Vector2 s = Compass.Flat(side), u = Compass.Flat(side + 1), c0 = p - s * b - u * (thick / 2), c1 = p + s * a + u * (thick / 2);
                var foot = new Area(MathF.Min(c0.X, c1.X), MathF.Min(c0.Y, c1.Y), MathF.Max(c0.X, c1.X), MathF.Max(c0.Y, c1.Y));
                // Across it is as long as it is; along the line of sight one has to get past it as well.
                var around = Area.Around(foot.Middle, foot.Width + 2 * pass, foot.Length + 2 * pass);
                var middle = new Area(foot.X0 + 0.1f, foot.Z0 + 0.1f, foot.X1 - 0.1f, foot.Z1 - 0.1f);
                if (!room.HoldsAll(middle) || Fronts(_plan, room).Any(f => f.Touches(foot)) || _things.Any(x => x.Room == room && x.Foot.Touches(around))) continue;
                // No pocket between it and the wall behind.
                if (!room.HoldsAll(Area.Around(foot.Middle, side == 1 ? thick + 2 * pass : 0.4f, side == 1 ? 0.4f : thick + 2 * pass))) continue;
                _plan.Fixtures.Add(new($"screen_{n}", "screen", room, foot, MathF.Min(room.Height, 3.2f), side));
                _things.Add((room, foot.Grow(0.5f)));
                return foot;
            }
            return null;
        }
    }

    /// <summary>
    /// Decides for each pressure door on which side its hinge is and where it swings, so that the open leaf stands in nobody's way. It is as
    /// wide as the door itself, and stands out from the wall by that much.
    /// </summary>
    private void Hang()
    {
        for (int i = 0; i < _plan.Ways.Count; i++)
        {
            var w = _plan.Ways[i];
            if (!w.Heavy) continue;
            var good = new List<(Way Way, float Cost)>();
            foreach (int hinge in new[] { -1, 1 }) foreach (var room in new[] { w.A, w.B })
            {
                // A hatch swings into the station, where one can see it.
                if (room is null) continue;
                var hung = w with { Hinge = hinge, Swing = w.Into(room) };
                var leaf = Sea.OpenLeaf(hung);
                if (!room.HoldsAll(leaf) || _things.Any(t => t.Room == room && t.Foot.Touches(leaf)) || Fronts(_plan, room).Any(f => f != Area.Before(w.Face(room), w.Into(room), w.Width + 0.4f, 1.3f) && f.Touches(leaf))) continue;
                _plan.Ways[i] = hung;
                if (w.B is null || SunkenProof.FitsThrough(_plan, room, SunkenProof.Stalker)) good.Add((hung, room.Kind == RoomKind.Corridor ? 1 : 0));
            }
            if (good.Count == 0) throw new Stuck("a pressure door");
            var (best, _) = good.OrderBy(g => g.Cost).First();
            _plan.Ways[i] = best;
            _things.Add((best.Swing == w.Into(w.A) ? w.A : w.B!, Sea.OpenLeaf(best)));
        }
    }

    /// <summary>
    /// Every section with water gets a pump, and its panel hangs where one comes before. If the last pump made new rooms free, the next
    /// panel is in one of them, so the order is a way through the station.
    /// </summary>
    private void Pumps()
    {
        var wet = _sea.Sections.Where(s => s.Water is not null).ToList();
        _rng.Shuffle(wet);
        // The section with the prize comes last.
        if (_last is not null) wet = [.. wet.OrderBy(s => s.Id == _last.Block.Id ? 1 : 0)];
        var free = SunkenProof.Reach(_plan, [_pool], [], _recipe.Person, power: false);
        var fresh = free;
        foreach (var s in wet)
        {
            bool Good(Room r) => r.Kind == RoomKind.Room && !r.Roles.Contains("prize") && r.Job is not ("airlock" or "stairwell" or "divers_lock") && !s.Rooms.Contains(r);
            var order = fresh.Where(Good).OrderBy(r => r.Index).ToList();
            _rng.Shuffle(order);
            order = [.. order.OrderBy(r => r.Job is "pump_room" or "ballast_control" ? 0 : 1)];
            var others = free.Where(Good).OrderBy(r => r.Index).ToList();
            _rng.Shuffle(others);
            foreach (var r in order.Concat(others))
            {
                if (Wall(r, 1.0f, 0.5f) is not { } at) continue;
                s.Pump = new("pump_" + s.Id, "pump", s.Id, Geo.Flat(at.At, r.Floor + 1.3f), at.Facing);
                _plan.Controls.Add(s.Pump);
                _things.Add((r, Area.Before(at.At, at.Facing, 1.0f, 1.0f)));
                break;
            }
            if (s.Pump is null) throw new Stuck("a pump");
            _sea.Order.Add(s);
            var now = SunkenProof.Reach(_plan, [_pool], [.. _sea.Order], _recipe.Person, power: false);
            fresh = [.. now.Except(free)];
            free = now;
        }
    }

    /// <summary>A free piece of wall, as the middle of its foot and the way into the room. Null if there is none.</summary>
    private (Vector2 At, int Facing)? Wall(Room r, float wide, float deep)
    {
        var fronts = Fronts(_plan, r).ToList();
        for (int go = 0; go < 60; go++)
        {
            int way = _rng.Whole(0, 3), c = way % 2 == 0 ? _rng.Whole(r.Bounds.Z0, r.Bounds.Z1 - 1) : _rng.Whole(r.Bounds.X0, r.Bounds.X1 - 1);
            if (Border(r, way, c) is not { } line) continue;
            float wall = Compass.Line(line), along = c * Compass.Square;
            Vector2 face = way % 2 == 0 ? new(wall, along) : new(along, wall);
            int into = way + 2 & 3;
            var foot = Area.Before(face, into, wide, deep);
            if (!r.HoldsAll(Area.Before(face, into, wide + 0.2f, deep + 0.9f)) || fronts.Any(f => f.Touches(foot)) || _things.Any(t => t.Room == r && t.Foot.Touches(foot))) continue;
            // The stalker still has to get past both, the thing here and the screen or pillar.
            if (_plan.Fixtures.Any(f => f.Room == r && (f.Kind is "screen" or "pillar") && f.Foot.Grow(1.35f).Touches(foot))) continue;
            // Not in front of a window either.
            if (_plan.WaysOf(r).Any(w => w.Kind == WayKind.Window && Vector2.Distance(w.Face(r), face) < (w.Width + wide) / 2 + 0.2f)) continue;
            return (face, into);
        }
        return null;
    }

    /// <summary>Windows look into the sea, never at a wall close by. They sit deep in the concrete.</summary>
    private void Windows(Site s)
    {
        foreach (var r in s.Block.Rooms.Where(r => r.Kind == RoomKind.Room && r.Job is not ("stairwell" or "airlock" or "divers_lock" or "generator_hall")).ToList())
        {
            bool great = r.Job == "great_hall", seen = r.Job == "observation_room";
            int wanted = great ? 4 : seen ? 3 : _rng.Chance(0.35f) ? 1 : 0;
            float width = great ? 4 : seen ? 2.4f : 1.2f;
            for (int go = 0; go < 60 && wanted > 0; go++)
            {
                int way = _rng.Whole(0, 3), c = way % 2 == 0 ? _rng.Whole(r.Bounds.Z0, r.Bounds.Z1 - 1) : _rng.Whole(r.Bounds.X0, r.Bounds.X1 - 1);
                if (Border(r, way, c) is not { } line || !Fits(r, way, c, line, width, 0.4f) || !Sees(way, c, line, (int)(width / 2 / Compass.Square) + 1)) continue;
                var w = Open(r, null, way, c, line, WayKind.Window);
                _plan.Ways[w.Index] = w with { Width = width, Height = great ? 5.5f : 1.9f, Sill = great ? 0.6f : 0.9f };
                wanted--;
            }

            bool Sees(int way, int c, int line, int half)
            {
                int step = way is 0 or 1 ? 1 : -1, first = way is 0 or 1 ? line : line - 1;
                for (int i = 0; i < 12; i++) for (int j = -half; j <= half; j++) if (_taken[r.Level].Contains(way % 2 == 0 ? (first + i * step, c + j) : (c + j, first + i * step))) return false;
                // The roof of a high room on a lower floor, such as the dock, may reach up to the glass.
                foreach (var high in _plan.Rooms.Where(o => o.Floor < r.Floor - 1 && o.Ceiling + 0.4f > r.Floor + 0.6f))
                    for (int i = 0; i < 6; i++) for (int j = -half - 1; j <= half + 1; j++) if (high.Cells.ContainsKey(way % 2 == 0 ? (first + i * step, c + j) : (c + j, first + i * step))) return false;
                return true;
            }
        }
    }

    /// <summary>Lockers in rooms, niches in corridors and in the great hall. Each building has at least one on its main floor.</summary>
    private void Hides(List<Site> sites)
    {
        int n = 0;
        bool Put(Room r)
        {
            bool niche = r.Kind == RoomKind.Corridor || r.Job == "great_hall";
            // Not side by side: the second one in a room is for somebody at its other end.
            (Vector2 At, int Facing)? spot = null;
            for (int go = 0; go < 14 && spot is null; go++) if (Wall(r, niche ? 1.8f : 1.0f, 0.7f) is { } s && !_things.Any(t => t.Room == r && t.Foot.Touches(Area.Before(s.At, s.Facing, 0.9f, 1.75f))) && !_sea.Hides.Any(h => h.Room == r && Vector2.Distance(h.At, s.At) < 7)) spot = s;
            if (spot is not { } at) return false;
            var hide = new Hide($"hide_{++n}", niche ? "niche" : "locker", r, at.At, at.Facing, niche ? 2 : 1);
            _sea.Hides.Add(hide);
            _things.Add((r, hide.Foot));
            return true;
        }
        static bool Good(Room r) => r.Job is not ("airlock" or "divers_lock" or "stairwell") && !r.Roles.Contains("prize");
        foreach (var s in sites)
        {
            var main = s.Block.On(_main).Where(Good).ToList();
            _rng.Shuffle(main);
            if (!main.Any(Put)) throw new Stuck("a hiding place");
            foreach (var r in s.Block.Rooms.Where(Good)) if (!_sea.Hides.Any(h => h.Room == r) && _rng.Chance(r.Kind == RoomKind.Corridor || r.Job == "great_hall" ? 0.9f : 0.4f)) Put(r);
        }
        // Then wherever one would have to run too far.
        for (int go = 0; go < 30 && SunkenProof.FarthestFromHide(_plan) is var (far, room) && far > SunkenProof.HideWithin; go++) if (!Put(room!) && !_plan.WaysOf(room!).Any(w => w.Other(room!) is { } next && next.Level == _main && Good(next) && Put(next))) break;
    }

    /// <summary>Fins of concrete along the outer walls of the main floor, and on up the floors above as long as their walls stand in the same line.</summary>
    private void Buttresses(List<Site> sites)
    {
        foreach (var s in sites) for (int way = 0; way < 4; way++)
        {
            bool x = way % 2 == 0;
            var f = s.Foot;
            var (from, to) = x ? (f.Z0, f.Z1) : (f.X0, f.X1);
            int every = _rng.Whole(7, 10), line = way switch { 0 => f.X1, 1 => f.Z1, 2 => f.X0, _ => f.Z0 }, step = way is 0 or 1 ? 1 : -1, first = way is 0 or 1 ? line : line - 1;
            for (int c = from + 2; c < to - 1; c += every)
            {
                // The wall is half a metre thick, and the fin reaches 1.5 m beyond it.
                bool Free(int level, int reach) { for (int i = 0; i < reach; i++) for (int j = -1; j <= 1; j++) if (_taken[level].Contains(x ? (first + i * step, c + j) : (c + j, first + i * step))) return false; return true; }
                if (!Enumerable.Range(_main, _recipe.Depth - _main + 1).All(l => Free(l, 5))) continue;
                Vector2 face = x ? new(Compass.Line(line) + step * 0.5f, c * Compass.Square) : new(c * Compass.Square, Compass.Line(line) + step * 0.5f);
                var foot = Area.Before(face, way, 0.6f, 1.5f);
                if (_plan.Ways.Any(w => (w.B is null || w.Kind == WayKind.Bulkhead) && w.Level >= _main && (Vector2.Distance(w.At, face) < w.Width / 2 + 1 || Before(w)))) continue;
                // A lower floor may stand back, and then the fin would stand alone in the view from its windows.
                bool Before(Way w) => w.Kind == WayKind.Window && w.Facing == way && MathF.Abs(Vector2.Dot(face - w.At, Compass.Flat(way + 1))) < w.Width / 2 + 0.8f && Vector2.Dot(face - w.At, Compass.Flat(way)) is > -0.5f and < 7;
                if (_sea.Lane().Touches(foot)) continue; // the boat comes along here
                int top = _main;
                while (top > 1 && s.Levels.Contains(top - 1) && Free(top - 1, 4) && Flush(top - 1) && !_plan.Ways.Any(w => w.B is null && w.Level == top - 1 && Vector2.Distance(w.At, face) < w.Width / 2 + 1)) top--;
                bool Flush(int level) { for (int j = -1; j <= 1; j++) if (!_taken[level].Contains(x ? (first - step, c + j) : (c + j, first - step))) return false; return true; }
                _sea.Buttresses.Add((s.Block, foot, top));
            }
        }
    }

    private void Wire()
    {
        var lit = _plan.Rooms;
        _plan.Circuits.Add(new("emergency", "batteries", [.. lit.Select(r => "emergency_lamps_" + r.Id), "outside_emergency_lamps"], !_recipe.Works));
        _plan.Circuits.Add(new("main", "generator_1", [.. _plan.Ways.Where(w => w.Circuit == "main").Select(w => w.Id), .. _sea.Order.Select(s => s.Pump!.Id), .. lit.Select(r => "lamps_" + r.Id), "outside_lamps"], _recipe.Works));
        foreach (var w in _plan.Ways.Where(w => w.Release is not null).ToList())
        {
            var at = w.Face(w.Release!) + Compass.Flat(w.Facing + 1) * (w.Width / 2 + 0.45f);
            _plan.Controls.Add(new("release_" + w.Id, "handle", w.Id, Geo.Flat(at, w.Release!.Floor + 1.25f), w.Into(w.Release!)));
        }
    }
}
