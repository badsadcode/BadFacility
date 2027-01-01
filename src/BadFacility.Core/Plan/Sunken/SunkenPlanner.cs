using System.Numerics;

namespace BadFacility.Core;

/// <summary>
/// Plans a station on the sea bed: a complex of concrete buildings joined by passages, reached by submarine. See section 14 of docs/design.md.
/// The order is: which buildings there are and how they hang together, which of them are under water, their rooms, the passages, stairs and
/// ladders, doors, names, and at last pumps, windows and hiding places. When a step finds no space, the next layout is tried.
/// </summary>
public sealed partial class SunkenPlanner
{
    private const int MostLayouts = 600;
    /// <summary>The smallest side of a room, in squares of 0.5 m, and the width of corridors and passages.</summary>
    private const int Least = 9, Lane = 7, LockWidth = Least + 2;
    private const float DoorWidth = 1.8f, DoorHeight = 2.5f, Pocket = 0.9f, HeavyPocket = 0.5f;

    private sealed class Stuck(string why) : Exception(why);

    private readonly Recipe _recipe;
    private readonly Purpose _purpose;
    private readonly Plan _plan;
    private readonly Sea _sea;
    private readonly Rng _rng;
    private readonly int _main;
    private readonly HashSet<(int X, int Z)>[] _taken;
    /// <summary>What no door may open into: ladders, stairs, the pool.</summary>
    private readonly List<(Room Room, Area Foot)> _things = [];
    private int _doors, _bulkheads, _crawls, _windows, _corridors, _passages;

    public static Plan Make(Recipe recipe)
    {
        recipe.Check();
        var rejected = new SortedDictionary<string, int>(StringComparer.Ordinal);
        for (int from = 0; from < MostLayouts; from += 16)
        {
            // Several at once, but always the first good one in order, so the number of processors changes nothing.
            var results = new (Plan? Plan, string Why)[16];
            Parallel.For(0, results.Length, i => results[i] = Try(recipe, from + i));
            foreach (var (plan, why) in results)
            {
                if (plan is null) { rejected[why] = rejected.GetValueOrDefault(why) + 1; continue; }
                foreach (var (k, n) in rejected) plan.Rejected[k] = n;
                Furnisher.Fill(plan);
                Sight.Fill(plan);
                return plan;
            }
        }
        throw new NoLayoutException(recipe.Seed, rejected);
    }

    private static (Plan?, string) Try(Recipe recipe, int layout)
    {
        try
        {
            var plan = new SunkenPlanner(recipe, layout)._plan;
            plan.Checks = SunkenProof.Run(plan);
            return plan.Checks.FirstOrDefault(c => !c.Passed) is { } bad ? (null, "proof: " + bad.Id) : (plan, "");
        }
        catch (Stuck e) { return (null, "no room for " + e.Message); }
    }

    private SunkenPlanner(Recipe recipe, int layout)
    {
        (_recipe, _purpose) = (recipe, Purpose.Get(recipe.Purpose));
        _rng = Rng.For(recipe.Seed, $"sunken {layout}");
        // With three floors the passages lie on the middle one, otherwise on the upper one.
        _main = recipe.Depth == 3 ? 2 : 1;
        _sea = new Sea { Main = _main };
        _plan = new Plan(recipe) { Sea = _sea };
        _taken = [.. Enumerable.Range(0, recipe.Depth + 1).Select(_ => new HashSet<(int, int)>())];

        var sites = Lot();
        Wet(sites);
        Raise(sites);
        foreach (var (a, b) in _links) Passage(a, b);
        foreach (var s in sites) Floors(s);
        ChoosePrize(sites);
        foreach (var s in sites) Doors(s);
        Name(sites);
        Divide(sites);
        Equip(sites);
        Wire();
    }

    private float FloorOf(int level)
    {
        // High enough for the boat under the dock, and for what lies below the passages.
        float main = MathF.Max(_recipe.Boat.Height + 1.5f, (_recipe.Depth - _main) * Sea.FloorToFloor + 1);
        return main + (_main - level) * Sea.FloorToFloor;
    }

    // ---------------------------------------------------------------- which buildings, and how they hang together

    /// <summary>A building that is being planned.</summary>
    private sealed class Site(Block block, (int C, int R) cell, string shape)
    {
        public Block Block { get; } = block;
        public (int C, int R) Cell { get; } = cell;
        /// <summary>dock, escape, hall, wing (rooms along a bent corridor) or cluster (rooms that open into each other).</summary>
        public string Shape { get; } = shape;
        /// <summary>Its main floor without overhangs, in squares.</summary>
        public Rect Foot;
        public (int Width, int Length) Size;
        public SortedSet<int> Levels { get; } = [];
        /// <summary>Towards the rest of the station, for the dock and the escape.</summary>
        public int Inwards;
        /// <summary>none, wade, lower or all.</summary>
        public string Water = "none";
        public Room? Stairs, Prize;
        /// <summary>Turns a rectangle of the drawing of a wing into squares.</summary>
        public Func<Rect, Rect>? Place;
        public (int Along, int Across, int Bend, int Near, int Far) Wing;
    }

    private readonly List<(Site A, Site B)> _links = [];

    /// <summary>
    /// Puts the buildings on a coarse chequerboard, where neighbours can be joined. Four or eight of them stand in a ring, so that one can
    /// always walk around. The dock and the escape hang on the outside, each on one passage.
    /// </summary>
    private List<Site> Lot()
    {
        var (least, most, wings) = _recipe.Size switch { "small" => (4, 4, 1), "medium" => (5, 6, 2), _ => (8, 9, 3) };
        int core = _rng.Whole(least, most);
        (int, int)[] ring = core >= 8 && _rng.Chance(0.5f) ? [(0, 0), (1, 0), (2, 0), (2, 1), (2, 2), (1, 2), (0, 2), (0, 1)] : [(0, 0), (1, 0), (1, 1), (0, 1)];
        var cells = ring.ToList();
        static IEnumerable<(int C, int R)> Beside((int C, int R) c) => Compass.Ways.Select(w => (c.C + w.X, c.R + w.Z));
        while (cells.Count < core) cells.Add(_rng.Pick(cells.SelectMany(Beside).Distinct().Where(c => !cells.Contains(c)).OrderBy(c => c).ToList()));

        // The dock and the way out lie far from each other, on different buildings.
        var ends = (from inner in cells from outer in Beside(inner) where !cells.Contains(outer) select (inner, outer)).ToList();
        var pairs = (from a in ends from b in ends where a.inner != b.inner && Math.Abs(a.outer.C - b.outer.C) + Math.Abs(a.outer.R - b.outer.R) >= 3 select (a, b)).ToList();
        if (pairs.Count == 0) throw new Stuck("dock and escape");
        var (dock, escape) = _rng.Pick(pairs);

        string[] themes = ["landmark", "energy", "living", "command", "purpose", "living", "energy", "purpose", "command"];
        var order = themes.Take(core).ToList();
        _rng.Shuffle(order);
        // Each building of the core is a hall, a wing or a cluster.
        var shapes = Enumerable.Range(0, core).Where(i => order[i] != "landmark").ToList();
        _rng.Shuffle(shapes);
        var wide = shapes.Take(wings).ToHashSet();
        var sites = cells.Select((c, i) => new Site(new(i, order[i]), c, order[i] == "landmark" ? "hall" : wide.Contains(i) ? "wing" : "cluster")).ToList();
        int Way((int C, int R) from, (int C, int R) to) => Array.IndexOf(Compass.Ways, (to.C - from.C, to.R - from.R));
        var byCell = sites.ToDictionary(s => s.Cell);

        void Link(Site a, Site b) { if (!_links.Any(l => l == (a, b) || l == (b, a))) _links.Add((a, b)); }
        for (int i = 0; i < ring.Length; i++) Link(byCell[ring[i]], byCell[ring[(i + 1) % ring.Length]]);
        foreach (var s in sites.Skip(ring.Length))
        {
            var near = Beside(s.Cell).Where(byCell.ContainsKey).Select(c => byCell[c]).Where(n => sites.IndexOf(n) < sites.IndexOf(s)).ToList();
            var first = _rng.Pick(near);
            Link(first, s);
            foreach (var n in near) if (n != first && _rng.Chance(_recipe.Loops)) Link(n, s);
        }
        foreach (var (inner, outer, kind) in new[] { (dock.inner, dock.outer, "dock"), (escape.inner, escape.outer, "escape") })
        {
            var s = new Site(new(sites.Count, kind), outer, kind) { Inwards = Way(outer, inner) };
            sites.Add(s);
            Link(byCell[inner], s);
        }

        // Floors besides the main one. Every depth that was ordered has to exist somewhere.
        foreach (var s in sites) s.Levels.Add(_main);
        var tall = sites.Where(s => s.Shape is "wing" or "cluster").ToList();
        for (int level = 1; level <= _recipe.Depth; level++)
        {
            if (level == _main) continue;
            foreach (var s in tall) if (_rng.Chance(s.Shape == "wing" ? 0.75f : 0.4f)) s.Levels.Add(level);
            if (!tall.Any(s => s.Levels.Contains(level))) _rng.Pick(tall).Levels.Add(level);
        }
        foreach (var s in sites) _sea.Blocks.Add(s.Block);
        return sites;
    }

    /// <summary>
    /// Decides which buildings are under water. Those that are full may not cut the others off from each other: the dock, the generator and
    /// the escape can be reached dry from the beginning.
    /// </summary>
    private void Wet(List<Site> sites)
    {
        if (_recipe.Water <= 0) return;
        var core = sites.Where(s => s.Shape is not ("dock" or "escape")).ToList();
        int wanted = Math.Max(1, (int)MathF.Round(_recipe.Water * core.Count)), really = 0;
        _rng.Shuffle(core);
        foreach (var s in core)
        {
            if (wanted == 0) break;
            bool below = s.Levels.Max > _main, full = s.Block.Theme != "energy" && StaysWhole(s);
            s.Water = below && (!full || _rng.Chance(0.6f)) ? "lower" : full && (really == 0 || _rng.Chance(0.75f)) ? "all" : s.Block.Theme != "energy" && !below ? "wade" : "none";
            // The last one that gets water has to shut something off, if none before it did.
            if (wanted == 1 && really == 0 && s.Water == "wade") s.Water = "none";
            if (s.Water == "none") continue;
            wanted--;
            if (s.Water != "wade") really++;
        }
        if (really == 0) throw new Stuck("water");

        bool StaysWhole(Site without)
        {
            var dry = sites.Where(s => s != without && s.Water != "all").ToHashSet();
            var found = new List<Site> { sites.First(s => s.Shape == "dock") };
            for (int i = 0; i < found.Count; i++) foreach (var (a, b) in _links) foreach (var (p, q) in new[] { (a, b), (b, a) }) if (p == found[i] && dry.Contains(q) && !found.Contains(q)) found.Add(q);
            return found.Count == dry.Count;
        }
    }

    // ---------------------------------------------------------------- the main floor of each building

    /// <summary>Whether the boat lies across the way in, and on which side of the dock the airlock is.</summary>
    private bool _swapped, _lockLeft;

    private void Raise(List<Site> sites)
    {
        foreach (var s in sites) s.Size = Measure(s);
        int c0 = sites.Min(s => s.Cell.C), c1 = sites.Max(s => s.Cell.C), r0 = sites.Min(s => s.Cell.R), r1 = sites.Max(s => s.Cell.R);
        // Columns and rows are as wide as their largest building. In between lie the passages.
        int[] Starts(int from, int to, Func<Site, int> cell, Func<Site, int> size)
        {
            var starts = new int[to - from + 1];
            int at = 0;
            for (int i = from; i <= to; i++) { starts[i - from] = at; at += sites.Where(s => cell(s) == i).Select(size).DefaultIfEmpty(0).Max() + _rng.Whole(13, 21); }
            return starts;
        }
        int[] xs = Starts(c0, c1, s => s.Cell.C, s => s.Size.Width), zs = Starts(r0, r1, s => s.Cell.R, s => s.Size.Length);
        var spots = new Dictionary<Site, (int X, int Z)>();
        foreach (var s in sites)
        {
            int freeX = sites.Where(o => o.Cell.C == s.Cell.C).Max(o => o.Size.Width) - s.Size.Width, freeZ = sites.Where(o => o.Cell.R == s.Cell.R).Max(o => o.Size.Length) - s.Size.Length;
            int Spot(int free) => Math.Clamp(free / 2 + _rng.Whole(-6, 6), 0, free);
            spots[s] = (xs[s.Cell.C - c0] + Spot(freeX), zs[s.Cell.R - r0] + Spot(freeZ));
        }
        // The airlock of the dock and the room behind the diver's lock lie opposite the building they belong to.
        foreach (var (a, b) in _links.Where(l => l.B.Shape is "dock" or "escape"))
        {
            var (near, at) = (spots[a], spots[b]);
            int To(int start, int size, int own) => start + size / 2 - (b.Shape == "escape" ? own / 2 : _lockLeft ? LockWidth / 2 : own - LockWidth / 2) + _rng.Whole(-5, 5);
            spots[b] = b.Inwards % 2 == 0 ? (at.X, To(near.Z, a.Size.Length, b.Size.Length)) : (To(near.X, a.Size.Width, b.Size.Width), at.Z);
        }
        // The dock is the origin of everything, as the lift is in a buried station.
        var dock = sites.First(s => s.Shape == "dock");
        var (ox, oz) = (spots[dock].X + dock.Size.Width / 2, spots[dock].Z + dock.Size.Length / 2);
        foreach (var s in sites)
        {
            var (x, z) = (spots[s].X - ox, spots[s].Z - oz);
            s.Foot = new(x, z, x + s.Size.Width, z + s.Size.Length);
            switch (s.Shape)
            {
                case "dock": Dock(s); break;
                case "escape": Escape(s); break;
                case "hall": Hall(s); break;
                case "wing": LayWing(s, _main); break;
                default: foreach (var r in Split(s.Foot, 200, 320)) Cabin(s, r, _main); break;
            }
        }
    }

    private (int, int) Measure(Site s)
    {
        switch (s.Shape)
        {
            case "dock":
            {
                // The long side of the boat may lie along the way in or across it.
                var (w, l) = Pool();
                _swapped = _rng.Chance(0.5f);
                _lockLeft = _rng.Chance(0.5f);
                int along = (_swapped ? w : l) + 10 + 1 + Least + 1, across = Math.Max((_swapped ? l : w) + 10, 2 * Least + 5);
                return s.Inwards % 2 == 0 ? (along, across) : (across, along);
            }
            case "escape": { int along = _rng.Whole(24, 28), across = _rng.Whole(21, 27); return s.Inwards % 2 == 0 ? (along, across) : (across, along); }
            case "hall": { int a = _rng.Whole(44, 54), b = _rng.Whole(36, 42); return _rng.Chance(0.5f) ? (a, b) : (b, a); }
            case "wing":
            {
                int near = _rng.Whole(Least, 13), far = _rng.Whole(Least, 13), along = _rng.Whole(54, 64);
                s.Wing = (along, near + far + 2 + 2 * Lane, along / 2 + _rng.Whole(-8, -1), near, far);
                return _rng.Chance(0.5f) ? (along, s.Wing.Across) : (s.Wing.Across, along);
            }
            default: return (_rng.Whole(24, 34), _rng.Whole(24, 34));
        }
    }

    /// <summary>The opening of the pool in squares: half a metre more than the boat on each side. A collar needs none, only a room to arrive in.</summary>
    private (int Width, int Length) Pool() => _recipe.Dock == "collar" ? (8, 10) : ((int)MathF.Ceiling((_recipe.Boat.Width + 1) / Compass.Square), (int)MathF.Ceiling((_recipe.Boat.Length + 1) / Compass.Square));

    private Room Cabin(Site s, Rect r, int level, string job = "", float height = Sea.RoomHeight, int span = 1) => Take(s, new Room("", job, "technical", RoomKind.Room, FloorOf(level), height) { Level = level, Span = span }.Fill(r));

    private Room Take(Site? s, Room r)
    {
        for (int level = r.Level; level > r.Level - r.Span; level--) foreach (var c in r.Cells.Keys) if (!_taken[level].Add(c)) throw new Stuck("a building");
        s?.Block.Rooms.Add(r);
        return _plan.Add(r);
    }

    /// <summary>Cuts a rectangle into rooms, always the largest one first and across its longer side.</summary>
    private List<Rect> Split(Rect all, int small, int large)
    {
        var rooms = new List<Rect> { all };
        int wanted = Math.Clamp(all.Width * all.Length / _rng.Whole(small, large), 2, 6);
        while (rooms.Count < wanted)
        {
            var r = rooms.Where(r => Math.Max(r.Width, r.Length) > 2 * Least).OrderByDescending(r => r.Width * r.Length).FirstOrDefault();
            if (r == default) break;
            rooms.Remove(r);
            bool x = r.Width >= r.Length;
            int long_ = x ? r.Width : r.Length, at = _rng.Whole(Least, long_ - 1 - Least);
            rooms.Add(x ? r with { X1 = r.X0 + at } : r with { Z1 = r.Z0 + at });
            rooms.Add(x ? r with { X0 = r.X0 + at + 1 } : r with { Z0 = r.Z0 + at + 1 });
        }
        return rooms;
    }

    /// <summary>A rectangle of a building, counted from its outer end inwards and across.</summary>
    private static Rect Inward(Rect foot, int way, int from, int to, int left, int right) => way switch
    {
        0 => new(foot.X0 + from, foot.Z0 + left, foot.X0 + to, foot.Z0 + right),
        1 => new(foot.X0 + left, foot.Z0 + from, foot.X0 + right, foot.Z0 + to),
        2 => new(foot.X1 - to, foot.Z0 + left, foot.X1 - from, foot.Z0 + right),
        _ => new(foot.X0 + left, foot.Z1 - to, foot.X0 + right, foot.Z1 - from),
    };

    private Room _pool = null!, _dockLock = null!, _escapeLock = null!;

    /// <summary>The hall with the boat on the outside, then the airlock that everybody has to go through, and beside it the wet room.</summary>
    private void Dock(Site s)
    {
        int deep = s.Inwards % 2 == 0 ? s.Foot.Width : s.Foot.Length, across = s.Inwards % 2 == 0 ? s.Foot.Length : s.Foot.Width, wall = deep - Least - 1;
        _pool = Cabin(s, Inward(s.Foot, s.Inwards, 0, wall, 0, across), _main, _recipe.Dock == "pool" ? "moon_pool" : "docking_bay", 5.5f);
        const int wide = LockWidth;
        bool left = _lockLeft;
        _dockLock = Cabin(s, Inward(s.Foot, s.Inwards, wall + 1, deep, left ? 0 : across - wide, left ? wide : across), _main, "airlock");
        Cabin(s, Inward(s.Foot, s.Inwards, wall + 1, deep, left ? wide + 1 : 0, left ? across : across - wide - 1), _main, "wet_room");
        int outwards = s.Inwards + 2 & 3;
        var boat = _recipe.Boat;
        var middle = _pool.Middle;
        float y = _pool.Floor;
        if (_recipe.Dock == "pool")
        {
            var (w, l) = Pool();
            bool alongX = s.Inwards % 2 == 0 != _swapped;
            var hole = Area.Around(middle, (alongX ? l : w) * Compass.Square, (alongX ? w : l) * Compass.Square);
            _things.Add((_pool, hole.Grow(0.6f)));
            _plan.Fixtures.Add(new("pool_1", "pool", _pool, hole, 0, alongX ? 0 : 1));
            _sea.Dock = new("pool", _pool, hole, hole.Grow(1), Geo.Flat(middle, y - boat.Height / 2), alongX ? 0 : 1);
            return;
        }
        // The boat lies along the outer wall, a hand's breadth away.
        var face = middle + Compass.Flat(outwards) * ((outwards % 2 == 0 ? _pool.Bounds.Metres.Width : _pool.Bounds.Metres.Length) / 2);
        var lies = Area.Before(face + Compass.Flat(outwards) * 0.8f, outwards, boat.Length, boat.Width);
        _sea.Dock = new("collar", _pool, Area.Before(face, outwards, DoorWidth, 0.5f), Area.Before(face + Compass.Flat(outwards) * 0.5f, outwards, boat.Length + 2, boat.Width + 1.3f), Geo.Flat(lies.Middle, y + 1), outwards + 1 & 3);
    }

    /// <summary>A room to gather in, a store, and a diver's lock into the sea.</summary>
    private void Escape(Site s)
    {
        int deep = s.Inwards % 2 == 0 ? s.Foot.Width : s.Foot.Length, across = s.Inwards % 2 == 0 ? s.Foot.Length : s.Foot.Width, wide = _rng.Whole(Least, Least + 2);
        bool left = _rng.Chance(0.5f);
        _escapeLock = Cabin(s, Inward(s.Foot, s.Inwards, 0, Least, left ? 0 : across - wide, left ? wide : across), _main, "divers_lock");
        Cabin(s, Inward(s.Foot, s.Inwards, 0, Least, left ? wide + 1 : 0, left ? across : across - wide - 1), _main, "suit_room");
        Cabin(s, Inward(s.Foot, s.Inwards, Least + 1, deep, 0, across), _main, "escape_room");
    }

    /// <summary>The one great space: two storeys high, with rows of pillars, a tank in its middle and two or three rooms along one side.</summary>
    private void Hall(Site s)
    {
        bool x = s.Foot.Width >= s.Foot.Length, first = _rng.Chance(0.5f);
        int across = x ? s.Foot.Length : s.Foot.Width, along = x ? s.Foot.Width : s.Foot.Length, strip = _rng.Whole(Least, 11);
        Rect Part(int from, int to, int left, int right) => x ? new(s.Foot.X0 + from, s.Foot.Z0 + left, s.Foot.X0 + to, s.Foot.Z0 + right) : new(s.Foot.X0 + left, s.Foot.Z0 + from, s.Foot.X0 + right, s.Foot.Z0 + to);
        var hall = Cabin(s, Part(0, along, first ? strip + 1 : 0, first ? across : across - strip - 1), _main, "great_hall", 2 * Sea.FloorToFloor - 0.9f);
        int rooms = _rng.Whole(2, 3), each = (along - rooms + 1) / rooms;
        for (int i = 0; i < rooms; i++) Cabin(s, Part(i * (each + 1), i == rooms - 1 ? along : i * (each + 1) + each, first ? 0 : across - strip, first ? strip : across), _main);

        var tank = Area.Around(hall.Middle, 4.5f, 4.5f);
        _plan.Fixtures.Add(new("specimen_tank", "tank", hall, tank, 6.4f, 0));
        _things.Add((hall, tank));
        var b = hall.Bounds.Metres;
        int nx = Math.Max(2, (int)MathF.Round(b.Width / 5.5f)), nz = Math.Max(2, (int)MathF.Round(b.Length / 5.5f)), n = 0;
        for (int i = 1; i < nx; i++) for (int j = 1; j < nz; j++)
        {
            // Slabs rather than posts: one can stand behind them.
            var foot = Area.Around(new(b.X0 + b.Width * i / nx, b.Z0 + b.Length * j / nz), x ? 1.4f : 0.6f, x ? 0.6f : 1.4f);
            if (foot.Grow(1).Touches(tank)) continue;
            _plan.Fixtures.Add(new($"great_hall_pillar_{++n}", "pillar", hall, foot, hall.Height, 0));
            _things.Add((hall, foot));
        }
    }

    /// <summary>
    /// A floor of a wing. Its corridor is bent in the middle, so nobody sees from one end to the other, and the rooms on its sides are deep on
    /// one half and shallow on the other. In a deep part lie the stairs. Floors above and below reach out or stand back at the long sides.
    /// </summary>
    private void LayWing(Site s, int level)
    {
        var (along, across, bend, near, far) = s.Wing;
        if (s.Place is null)
        {
            bool x = s.Foot.Width == along && s.Foot.Length == across, turn = _rng.Chance(0.5f), mirror = _rng.Chance(0.5f);
            s.Place = r =>
            {
                if (turn) r = new(along - r.X1, r.Z0, along - r.X0, r.Z1);
                if (mirror) r = new(r.X0, across - r.Z1, r.X1, across - r.Z0);
                return x ? new(s.Foot.X0 + r.X0, s.Foot.Z0 + r.Z0, s.Foot.X0 + r.X1, s.Foot.Z0 + r.Z1) : new(s.Foot.X0 + r.Z0, s.Foot.Z0 + r.X0, s.Foot.X0 + r.Z1, s.Foot.Z0 + r.X1);
            };
        }
        int out1 = level == _main ? 0 : level < _main ? _rng.Whole(0, 4) : -_rng.Whole(0, near - Least), out2 = level == _main ? 0 : level < _main ? _rng.Whole(0, 4) : -_rng.Whole(0, far - Least);
        int a = near + 1, b = a + Lane, c = b + Lane;
        var squares = new List<(int, int)>();
        foreach (var r in new[] { s.Place(new(0, a, bend + Lane, b)), s.Place(new(bend, b, along, c)) }) for (int x = r.X0; x < r.X1; x++) for (int z = r.Z0; z < r.Z1; z++) squares.Add((x, z));
        Take(s, new Room($"corridor_{++_corridors}", "corridor", "technical", RoomKind.Corridor, FloorOf(level), 3.2f) { Level = level }.Fill(squares));

        // The stairs stand at the far end of the deep part. They belong to the lower of their two floors and are planned with the first of them.
        const int wide = 10;
        var well = new Rect(along - wide, 0, along, b - 1);
        int next = s.Levels.Where(l => l != _main).DefaultIfEmpty(0).Max();
        bool stairs = next > 0 && (level == _main || level == next);
        if (stairs && s.Stairs is null)
        {
            int low = Math.Max(next, _main);
            s.Stairs = Cabin(s, s.Place(well), low, "stairwell", Sea.FloorToFloor + Sea.RoomHeight, 2);
            Flights(s.Stairs, s.Place(new(along - wide, b - 1, along, b)));
        }
        Row(0, bend + Lane, -out1, a - 1);
        Row(bend + Lane + 1, stairs ? along - wide - 1 : along, -out1, b - 1);
        Row(0, bend - 1, b + 1, across + out2);
        Row(bend, along, c + 1, across + out2);

        void Row(int from, int to, int z0, int z1)
        {
            int count = Math.Clamp((to - from) / _rng.Whole(11, 20), 1, 3);
            while (count > 1 && (to - from - count + 1) / count < Least) count--;
            if (to - from < Least) throw new Stuck("rooms in a wing");
            int at = from;
            for (int i = count; i > 0; i--)
            {
                int spare = to - at - i * Least - (i - 1), size = i == 1 ? to - at : Least + _rng.Whole(0, spare);
                Cabin(s, s.Place!(new(at, z0, at + size, z1)), level);
                at += size + 1;
            }
        }
    }

    /// <summary>
    /// Stairs with two flights. One comes in on a landing, climbs along one wall to a platform, turns, and comes back above the first landing.
    /// </summary>
    /// <param name="door">The wall on the side of the corridor, as a rectangle.</param>
    private void Flights(Room well, Rect door)
    {
        var m = well.Bounds.Metres;
        var to = well.Middle - door.Metres.Middle;
        int ahead = MathF.Abs(to.X) > MathF.Abs(to.Y) ? to.X > 0 ? 0 : 2 : to.Y > 0 ? 1 : 3, side = ahead + 1 & 3;
        float length = ahead % 2 == 0 ? m.Width : m.Length, width = ahead % 2 == 0 ? m.Length : m.Width;
        const float run = 4, platform = 2, flight = 2;
        Vector2 S = Compass.Flat(ahead), C = Compass.Flat(side), corner = m.Middle - S * (length / 2) - C * (width / 2);
        Area Part(float s0, float s1, float c0, float c1) { Vector2 a = corner + S * s0 + C * c0, b = corner + S * s1 + C * c1; return new(MathF.Min(a.X, b.X), MathF.Min(a.Y, b.Y), MathF.Max(a.X, b.X), MathF.Max(a.Y, b.Y)); }
        float end = length - platform, start = end - run, half = Sea.FloorToFloor / 2;
        string id = "stairs_" + (_plan.Fixtures.Count(f => f.Kind == "stairs") / 2 + 1);
        _plan.Fixtures.Add(new(id + "_lower", "stairs", well, Part(start, end, 0, flight), half, ahead));
        _plan.Fixtures.Add(new(id + "_platform", "slab", well, Part(end, length, 0, width), 0.35f, ahead) { Above = half });
        _plan.Fixtures.Add(new(id + "_upper", "stairs", well, Part(start, end, width - flight, width), half, ahead + 2 & 3) { Above = half });
        _plan.Fixtures.Add(new(id + "_landing", "slab", well, Part(0, start, 0, width), 0.35f, ahead) { Above = Sea.FloorToFloor });
        _things.Add((well, Part(start, length, 0, width)));
    }

    // ---------------------------------------------------------------- passages, other floors, doors

    /// <summary>
    /// A passage between two buildings with a pressure door at each end. It is bent twice, like a Z, so nobody sees from one building through it
    /// into the next. Only the airlock of the dock and the room before the diver's lock get one at the ends of the station.
    /// </summary>
    private void Passage(Site a, Site b)
    {
        int way = Array.IndexOf(Compass.Ways, (Math.Sign(b.Cell.C - a.Cell.C), Math.Sign(b.Cell.R - a.Cell.R))), step = way is 0 or 1 ? 1 : -1;
        bool x = way % 2 == 0;
        // Where a pressure door fits: the room, the row or column, and the line where the room ends.
        List<(Room Room, int At, int Line)> Ends(Site s, int towards) =>
        [
            .. from r in s.Shape == "dock" ? [_dockLock] : s.Block.On(_main).Where(r => r.Job is not ("stairwell" or "divers_lock" or "suit_room"))
               from c in x ? Enumerable.Range(r.Bounds.Z0, r.Bounds.Length) : Enumerable.Range(r.Bounds.X0, r.Bounds.Width)
               let line = Border(r, towards, c)
               where line is not null && Fits(r, towards, c, line.Value, pocket: HeavyPocket)
               select (r, c, line.Value),
        ];
        var pairs = (from p in Ends(a, way) from q in Ends(b, way + 2 & 3)
                     where Math.Abs(p.At - q.At) is >= Lane and <= 22 && (q.Line - p.Line) * step >= Lane + 2
                     select (P: p, Q: q)).ToList();
        _rng.Shuffle(pairs);
        foreach (var (p, q) in pairs.Take(60))
        {
            var squares = Bent(p.Line, p.At, q.Line, q.At).ToHashSet();
            if (squares.Any(s => { for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) if (_taken[_main].Contains((s.X + i, s.Z + j))) return true; return false; })) continue;
            var room = Take(null, new Room($"passage_{++_passages}", "passage", "technical", RoomKind.Corridor, FloorOf(_main), 3.0f) { Level = _main }.Fill(squares));
            Open(p.Room, room, way, p.At, p.Line, WayKind.Bulkhead);
            Open(room, q.Room, way, q.At, q.Line - step, WayKind.Bulkhead);
            return;
        }
        throw new Stuck("a passage");

        // Both lines lie between squares. The passage leaves half a metre of wall at each end, and crosses over in the middle.
        IEnumerable<(int X, int Z)> Bent(int from, int c, int to, int d)
        {
            var (first, last) = step > 0 ? (from + 1, to - 2) : (from - 2, to + 1);
            int cross = (first + last) / 2;
            for (int u = Math.Min(first, last); u <= Math.Max(first, last); u++) for (int v = Math.Min(c, d) - Lane / 2; v <= Math.Max(c, d) + Lane / 2; v++)
            {
                bool start = (cross - u) * step >= -(Lane / 2) && Math.Abs(v - c) <= Lane / 2, end = (u - cross) * step >= -(Lane / 2) && Math.Abs(v - d) <= Lane / 2;
                if (start || end || Math.Abs(u - cross) <= Lane / 2) yield return x ? (u, v) : (v, u);
            }
        }
    }

    /// <summary>The line between squares where a room ends on one side, on the row or column c. Null if it has none there.</summary>
    private static int? Border(Room r, int way, int c)
    {
        var b = r.Bounds;
        switch (way)
        {
            case 0: for (int i = b.X1 - 1; i >= b.X0; i--) if (r.At(i, c) != Cell.None) return i + 1; return null;
            case 1: for (int i = b.Z1 - 1; i >= b.Z0; i--) if (r.At(c, i) != Cell.None) return i + 1; return null;
            case 2: for (int i = b.X0; i < b.X1; i++) if (r.At(i, c) != Cell.None) return i; return null;
            default: for (int i = b.Z0; i < b.Z1; i++) if (r.At(c, i) != Cell.None) return i; return null;
        }
    }

    /// <summary>Whether a wall has space for an opening: floor in front of it, nothing in the way, and no other opening beside it.</summary>
    private bool Fits(Room r, int way, int square, int line, float width = DoorWidth, float pocket = Pocket)
    {
        float along = square * Compass.Square, wall = Compass.Line(line);
        Vector2 face = way % 2 == 0 ? new(wall, along) : new(along, wall);
        var front = Area.Before(face, way + 2 & 3, width + 2 * pocket + 0.2f, 1.2f);
        if (!r.HoldsAll(front) || _things.Any(t => t.Room == r && t.Foot.Touches(front))) return false;
        // Only openings in the same wall can be too close to each other. Of the two doors of a stairwell one lies above the other.
        return r.Job == "stairwell" || !_plan.WaysOf(r).Any(w => w.Into(r) == (way + 2 & 3) && Vector2.Distance(w.Face(r), face) < (w.Width + width) / 2 + 2 * pocket);
    }

    /// <param name="line">The line between squares where room <paramref name="a"/> ends.</param>
    private Way Open(Room a, Room? b, int way, int square, int line, WayKind kind, string? circuit = null)
    {
        float wall = Compass.Line(line) + (way is 0 or 1 ? 0.25f : -0.25f), along = square * Compass.Square;
        var (width, height, sill) = kind switch { WayKind.Vent => (1.0f, 1.3f, 0), WayKind.Window => (1.2f, 1.9f, 0.9f), _ => (DoorWidth, DoorHeight, 0f) };
        string id = kind switch { WayKind.Bulkhead => $"bulkhead_{++_bulkheads}", WayKind.Vent => $"crawl_{++_crawls}", WayKind.Window => $"window_{++_windows}", WayKind.Entrance => "hatch_" + (a == _escapeLock ? "escape" : "dock"), _ => $"door_{++_doors}" };
        // A pressure door is shut because somebody was afraid, or because there is water behind it. The latter is settled in Divide.
        string state = circuit is not null ? "locked" : kind switch { WayKind.Bulkhead => _rng.Chance(0.5f) ? "shut" : "open", WayKind.Door => _rng.Chance(0.5f) ? "shut" : _rng.Chance(0.7f) || _recipe.Works ? "open" : "broken", WayKind.Entrance => "shut", _ => "open" };
        return _plan.Add(new Way(id, kind, a, b, way % 2 == 0 ? new(wall, along) : new(along, wall), way, width, height) { Heavy = kind is WayKind.Bulkhead or WayKind.Entrance, Sill = sill, State = state, Circuit = circuit, Release = circuit is null ? null : b });
    }

    /// <summary>The floors above and below the main one, and the ladders to them. A wing has stairs as well.</summary>
    private void Floors(Site s)
    {
        foreach (int level in s.Levels.Where(l => l != _main).OrderByDescending(l => l))
        {
            if (s.Shape == "wing") LayWing(s, level);
            else
            {
                // Above, floors reach out over the walls below; the lowest ones stand back.
                int Out() => level < _main ? _rng.Whole(0, 4) : -_rng.Whole(0, 3);
                var f = s.Foot;
                foreach (var r in Split(new(f.X0 - Out(), f.Z0 - Out(), f.X1 + Out(), f.Z1 + Out()), 220, 360)) Cabin(s, r, level);
            }
            Ladder(s, Math.Max(level, _main));
        }
    }

    private int _ladders;

    /// <summary>A ladder through a hatch in the floor.</summary>
    private void Ladder(Site s, int low)
    {
        var below = s.Block.On(low).Where(r => r.Job != "stairwell").ToList();
        var above = s.Block.On(low - 1).Where(r => r.Job != "stairwell").ToList();
        for (int go = 0; go < 300; go++)
        {
            var (a, b) = (_rng.Pick(below), _rng.Pick(above));
            var both = new Rect(Math.Max(a.Bounds.X0, b.Bounds.X0), Math.Max(a.Bounds.Z0, b.Bounds.Z0), Math.Min(a.Bounds.X1, b.Bounds.X1), Math.Min(a.Bounds.Z1, b.Bounds.Z1));
            if (both.Width < 4 || both.Length < 4) continue;
            int facing = _rng.Whole(0, 3);
            var at = new Vector2(_rng.Whole(both.X0, both.X1 - 1), _rng.Whole(both.Z0, both.Z1 - 1)) * Compass.Square;
            // One climbs on the side one comes from, and steps off forwards at the top.
            var foot = Area.Before(at - Compass.Flat(facing) * 1.4f, facing, 1.6f, 1.6f);
            var hatch = Area.Before(at - Compass.Flat(facing) * 1.0f, facing, 1.2f, 1.1f);
            var top = Area.Before(at - Compass.Flat(facing) * 1.1f, facing, 1.8f, 2.9f);
            if (!a.HoldsAll(foot) || !b.HoldsAll(top.Grow(0.3f)) || _things.Any(t => t.Room == a && t.Foot.Touches(foot) || t.Room == b && t.Foot.Touches(top))) continue;
            if (_plan.WaysOf(a).Any(w => Area.Before(w.Face(a), w.Into(a), w.Width + 0.4f, 1.6f).Touches(foot)) || _plan.WaysOf(b).Any(w => Area.Before(w.Face(b), w.Into(b), w.Width + 0.4f, 1.6f).Touches(top))) continue;
            _things.Add((a, foot)); _things.Add((b, top));
            string id = $"ladder_{++_ladders}";
            _plan.Fixtures.Add(new(id + "_hatch", "hatch", b, hatch, 0.1f, facing));
            _plan.Climbs.Add(new(id, false, a, b, Geo.Flat(at, a.Floor), Geo.Flat(at, b.Floor), facing));
            return;
        }
        throw new Stuck("a ladder");
    }

    /// <summary>
    /// The room with the prize lies in the building that is pumped out last, on its wet floor if only that is under water. Nothing leads through
    /// it, so it has to be one without a passage, a ladder or the stairs.
    /// </summary>
    private void ChoosePrize(List<Site> sites)
    {
        var wet = sites.Where(s => s.Water is "lower" or "all").ToList();
        _rng.Shuffle(wet);
        var dock = sites.First(s => s.Shape == "dock");
        int Far(Site s) => Math.Abs(s.Cell.C - dock.Cell.C) + Math.Abs(s.Cell.R - dock.Cell.R);
        var order = wet.Count > 0 ? wet : [.. sites.Where(s => s.Shape is "wing" or "cluster").OrderByDescending(Far)];
        foreach (var s in order)
        {
            var free = s.Block.Rooms.Where(r => r.Kind == RoomKind.Room && r.Job == "" && (s.Water != "lower" || r.Level > _main) && !_plan.WaysOf(r).Any() && !_plan.Climbs.Any(c => c.From == r || c.To == r)).ToList();
            if (free.Count == 0) continue;
            s.Prize = _rng.Pick(free);
            s.Prize.Roles.Add("prize");
            _last = s;
            return;
        }
        throw new Stuck("the prize");
    }

    private Site? _last;

    /// <summary>
    /// Joins the rooms of a building. First whatever lies on a corridor, then whatever is still missing, then a few more doors for other ways
    /// round, and low crawl ways between rooms that have no door to each other.
    /// </summary>
    private void Doors(Site s)
    {
        foreach (int level in s.Levels)
        {
            var rooms = s.Block.On(level).ToList();
            var pairs = new List<(Room A, Room B)>();
            for (int i = 0; i < rooms.Count; i++) for (int j = i + 1; j < rooms.Count; j++) if (Spots(rooms[i], rooms[j]).Count > 0) pairs.Add((rooms[i], rooms[j]));
            _rng.Shuffle(pairs);
            bool Lane((Room A, Room B) p) => p.A.Kind == RoomKind.Corridor || p.B.Kind == RoomKind.Corridor;
            bool Has((Room A, Room B) p, Room? r) => r is not null && (p.A == r || p.B == r);
            // The stairs have one door on each floor, to the corridor.
            pairs.RemoveAll(p => Has(p, s.Stairs) && !Lane(p));
            bool Locks((Room A, Room B) p) => Has(p, _dockLock) || Has(p, _escapeLock);
            var group = rooms.ToDictionary(r => r, r => r);
            Room Root(Room r) { while (group[r] != r) r = group[r]; return r; }
            bool Join((Room A, Room B) p, string? circuit = null)
            {
                var spots = Spots(p.A, p.B);
                if (spots.Count == 0) return false;
                var (way, square, line) = _rng.Pick(spots);
                // An airlock is watertight on both sides.
                var kind = Locks(p) ? WayKind.Bulkhead : WayKind.Door;
                // The first room is the one whose floor the door lies on, which for upper doors of stairs is not the stairwell.
                bool turned = p.A.Level != level || circuit is not null && p.A == s.Prize;
                if (turned) Open(p.B, p.A, way + 2 & 3, square, Border(p.B, way + 2 & 3, square)!.Value, kind, circuit); else Open(p.A, p.B, way, square, line, kind, circuit);
                group[Root(p.A)] = Root(p.B);
                return true;
            }
            foreach (var p in pairs.Where(p => !Has(p, s.Prize)).OrderBy(p => Has(p, s.Stairs) ? 0 : Lane(p) ? 1 : 2).ToList()) if (Root(p.A) != Root(p.B) && !(Locks(p) && Has(p, rooms.FirstOrDefault(r => r.Job is "wet_room" or "suit_room")))) Join(p);
            if (rooms.Contains(s.Prize!)) foreach (var p in pairs.Where(p => Has(p, s.Prize)).OrderBy(p => Lane(p) ? 1 : 0)) if (Join(p, "main")) break;
            if (rooms.Select(Root).Distinct().Count() > 1) throw new Stuck("doors");
            bool Joined((Room A, Room B) p) => _plan.WaysOf(p.A).Any(w => w.Other(p.A) == p.B);
            foreach (var p in pairs.Where(p => !Has(p, s.Prize) && !Locks(p) && !Has(p, s.Stairs)))
            {
                if (Joined(p)) continue;
                if (_rng.Chance(_recipe.Loops * 0.5f)) Join(p);
                else if (_rng.Chance(0.8f) && Spots(p.A, p.B, 1.0f, 0.3f) is { Count: > 0 } low) { var (way, square, line) = _rng.Pick(low); Open(p.A, p.B, way, square, line, WayKind.Vent); }
            }
        }
        // The ways into the sea.
        if (s.Shape is not ("dock" or "escape") || s.Shape == "dock" && _recipe.Dock == "pool") return;
        var from = s.Shape == "dock" ? _pool : _escapeLock;
        int outwards = s.Inwards + 2 & 3, c = outwards % 2 == 0 ? (from.Bounds.Z0 + from.Bounds.Z1) / 2 : (from.Bounds.X0 + from.Bounds.X1) / 2;
        int edge = Border(from, outwards, c)!.Value;
        if (!Fits(from, outwards, c, edge, pocket: 0.5f)) throw new Stuck("a hatch");
        Open(from, null, outwards, c, edge, WayKind.Entrance);
    }

    /// <summary>Where a wall of half a metre lies between two rooms and has space for an opening.</summary>
    private List<(int Way, int Square, int Line)> Spots(Room a, Room b, float width = DoorWidth, float pocket = Pocket)
    {
        var spots = new List<(int, int, int)>();
        for (int way = 0; way < 4; way++)
        {
            var (low, high) = way % 2 == 0 ? (Math.Max(a.Bounds.Z0, b.Bounds.Z0), Math.Min(a.Bounds.Z1, b.Bounds.Z1)) : (Math.Max(a.Bounds.X0, b.Bounds.X0), Math.Min(a.Bounds.X1, b.Bounds.X1));
            for (int c = low; c < high; c++)
                if (Border(a, way, c) is { } p && Border(b, way + 2 & 3, c) is { } q && q - p == (way is 0 or 1 ? 1 : -1) && Fits(a, way, c, p, width, pocket) && Fits(b, way + 2 & 3, c, q, width, pocket)) spots.Add((way, c, p));
        }
        return spots;
    }
}
