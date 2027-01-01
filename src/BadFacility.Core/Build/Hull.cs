using System.Numerics;

namespace BadFacility.Core;

/// <summary>
/// The concrete of a sunken station seen from the sea: which squares it fills, from which height to which. It is made from the rooms, which are
/// wrapped in walls of half a metre, and gets ledges, parapets, towers and legs on top. Builder.Hull.cs draws its faces.
/// Everything here lies on the squares of the plan, so two buildings that touch simply become one piece without walls in between.
/// </summary>
public sealed class Hull
{
    /// <summary>Concrete below the floor of a room, and above its ceiling. What lies between two floors of a building is 0.9 m thick, so they meet.</summary>
    public const float Below = 0.5f, Above = 0.4f;
    /// <summary>The floor of the dock is thicker, because the walls of the pool go through it.</summary>
    public const float BelowPool = 1.2f;
    /// <summary>How far legs and fins go into the sea bed, which is never as flat as the plan.</summary>
    public const float Foundation = -2.5f;
    private const float Parapet = 0.7f;

    /// <summary>What a piece of concrete belongs to: a building, or the passage between two.</summary>
    public sealed record Mass(string Id, Block? Block, Room? Passage);

    /// <summary>A flat rectangle of the surface. Way is 0 to 3 as on the compass, 4 up and 5 down. For a wall, Span runs along Z or X and then up; for the others it is the plan.</summary>
    public readonly record struct Face(int Mass, int Way, float At, Area Span);

    /// <summary>What has to stay open: in front of a window, a hatch, or where the boat comes along.</summary>
    private sealed record Open(Area Area, float Low, float High);

    private sealed record Layer(int Mass, HashSet<(int X, int Z)> Squares, int Low, int High);

    public List<Mass> Masses { get; } = [];
    /// <summary>The highest roof of each building, without what stands on it.</summary>
    public Dictionary<Block, float> Roofs { get; } = [];
    /// <summary>The middle of the top of the tower that marks the station.</summary>
    public Vector3? Tower { get; private set; }
    /// <summary>In front of the diver's hatch.</summary>
    public Area Platform { get; private set; }
    /// <summary>The stair from there to the sea bed: which way it leads down, where its upper end is, how far its steps run and how long the landing halfway is.</summary>
    public sealed record Stair(int Way, Vector2 From, float High, float Run, float Landing)
    {
        public const float Half = 0.9f;
        /// <summary>Where somebody walks down, each time the slope changes.</summary>
        public List<Vector3> Line
        {
            get
            {
                Vector3 P(float s, float y) => Geo.Flat(From + Compass.Flat(Way) * s, y);
                return Landing > 0 ? [P(0, High), P(Run / 2, High / 2), P(Run / 2 + Landing, High / 2), P(Run + Landing, 0)] : [P(0, High), P(Run, 0)];
            }
        }
    }
    /// <summary>Null if there is no space for one.</summary>
    public Stair? Stairs { get; private set; }
    /// <summary>Buildings that stand on legs or on a plinth, and how many pieces that are.</summary>
    public Dictionary<Mass, int> Legs { get; } = [];

    private readonly Plan _plan;
    private readonly Sea _sea;
    private readonly List<Layer> _layers = [];
    private readonly List<Open> _open = [];
    private int _x0, _z0, _nx, _nz;
    private int[] _heights = [];
    private short[][] _filled = [];

    public Hull(Plan plan)
    {
        (_plan, _sea) = (plan, plan.Sea!);
        foreach (var b in _sea.Blocks) Masses.Add(new(b.Id, b, null));
        foreach (var r in plan.Rooms.Where(r => r.Job == "passage")) Masses.Add(new(r.Id, null, r));
        KeepOpen();
        for (int i = 0; i < Masses.Count; i++) Wrap(i);
        Bake();
        for (int i = 0; i < Masses.Count; i++) if (Masses[i].Block is { } b) Roof(i, b);
        Landing();
        Bake();
        for (int i = 0; i < Masses.Count; i++) Stand(i);
        Bake();
        Stairs = Descent();
    }

    // ---------------------------------------------------------------- asking

    private static int Mm(float metres) => (int)MathF.Round(metres * 1000);

    /// <summary>The mass at a point, or -1 in the water.</summary>
    public int At(Vector3 p) => At(Compass.SquareAt(p.X), Compass.SquareAt(p.Z), LayerAt(Mm(p.Y)));
    private int LayerAt(int y)
    {
        int i = Array.BinarySearch(_heights, y);
        return i >= 0 ? i : ~i - 1;
    }
    private int At(int x, int z, int layer) => layer < 0 || layer >= _filled.Length || x < _x0 || z < _z0 || x >= _x0 + _nx || z >= _z0 + _nz ? -1 : _filled[layer][(z - _z0) * _nx + x - _x0] - 1;

    /// <summary>Whether there is only water in a box.</summary>
    public bool Free(Area a, float low, float high)
    {
        for (int l = Math.Max(0, LayerAt(Mm(low))); l < _filled.Length && _heights[l] < Mm(high); l++)
            foreach (var (x, z) in Squares(a)) if (At(x, z, l) >= 0) return false;
        return true;
    }

    /// <summary>Whether a box keeps clear of windows, hatches and the way of the boat.</summary>
    public bool Clear(Area a, float low, float high) => !_open.Any(o => low < o.High && high > o.Low && o.Area.Touches(a));

    private static IEnumerable<(int X, int Z)> Squares(Area a)
    {
        for (int x = Compass.SquareAt(a.X0 + 1e-3f); x <= Compass.SquareAt(a.X1 - 1e-3f); x++) for (int z = Compass.SquareAt(a.Z0 + 1e-3f); z <= Compass.SquareAt(a.Z1 - 1e-3f); z++) yield return (x, z);
    }

    /// <summary>The whole surface in as few rectangles as a simple search finds.</summary>
    public List<Face> Faces()
    {
        var faces = new List<Face>();
        int layers = _filled.Length;
        var (x1, z1) = (_x0 + _nx, _z0 + _nz);
        for (int way = 0; way < 4; way++)
        {
            bool x = way % 2 == 0;
            var (dx, dz) = Compass.Ways[way];
            var (lines, along) = x ? (_nx, _nz) : (_nz, _nx);
            for (int line = 0; line < lines; line++)
            {
                int first = (x ? _x0 : _z0) + line, from = x ? _z0 : _x0;
                Merge(along, layers, (s, l) => { var (px, pz) = x ? (first, from + s) : (from + s, first); int m = At(px, pz, l); return m >= 0 && At(px + dx, pz + dz, l) < 0 ? m : -1; },
                    (m, s0, l0, s1, l1) => faces.Add(new(m, way, Compass.Line(first + (way < 2 ? 1 : 0)), new(Compass.Line(from + s0), _heights[l0] / 1000f, Compass.Line(from + s1), _heights[l1] / 1000f))));
            }
        }
        for (int l = 0; l <= layers; l++) foreach (int way in new[] { 4, 5 })
        {
            var (inside, outside) = way == 4 ? (l - 1, l) : (l, l - 1);
            if (l == 0 && way == 5) continue; // deep in the sea bed
            Merge(_nx, _nz, (i, j) => { int m = At(_x0 + i, _z0 + j, inside); return m >= 0 && At(_x0 + i, _z0 + j, outside) < 0 ? m : -1; },
                (m, i0, j0, i1, j1) => faces.Add(new(m, way, _heights[l] / 1000f, new(Compass.Line(_x0 + i0), Compass.Line(_z0 + j0), Compass.Line(_x0 + i1), Compass.Line(_z0 + j1)))));
        }
        return faces;
    }

    /// <summary>Joins equal squares of a grid into rectangles. Squares with -1 are left out.</summary>
    private static void Merge(int nu, int nv, Func<int, int, int> what, Action<int, int, int, int, int> found)
    {
        var grid = new int[nu * nv];
        bool any = false;
        for (int v = 0; v < nv; v++) for (int u = 0; u < nu; u++) any |= (grid[v * nu + u] = what(u, v)) >= 0;
        if (!any) return;
        for (int v = 0; v < nv; v++) for (int u = 0; u < nu; u++)
        {
            int m = grid[v * nu + u];
            if (m < 0) continue;
            int u1 = u + 1, v1 = v + 1;
            while (u1 < nu && grid[v * nu + u1] == m) u1++;
            while (v1 < nv && Row(v1)) v1++;
            for (int j = v; j < v1; j++) for (int i = u; i < u1; i++) grid[j * nu + i] = -1;
            found(m, u, v, u1, v1);
            bool Row(int j) { for (int i = u; i < u1; i++) if (grid[j * nu + i] != m) return false; return true; }
        }
    }

    // ---------------------------------------------------------------- making

    private void Fill(int mass, IEnumerable<(int, int)> squares, float low, float high) => _layers.Add(new(mass, [.. squares], Mm(low), Mm(high)));

    /// <summary>Turns everything added so far into a grid that can be asked. Where two meet, the first one keeps the square.</summary>
    private void Bake()
    {
        var all = _layers.Where(l => l.Squares.Count > 0).ToList();
        (_x0, _z0) = (all.Min(l => l.Squares.Min(s => s.X)) - 1, all.Min(l => l.Squares.Min(s => s.Z)) - 1);
        (_nx, _nz) = (all.Max(l => l.Squares.Max(s => s.X)) + 2 - _x0, all.Max(l => l.Squares.Max(s => s.Z)) + 2 - _z0);
        _heights = [.. all.SelectMany(l => new[] { l.Low, l.High }).Distinct().Order()];
        _filled = [.. Enumerable.Range(0, _heights.Length - 1).Select(_ => new short[_nx * _nz])];
        foreach (var l in all)
            for (int i = Array.BinarySearch(_heights, l.Low); _heights[i] < l.High; i++)
                foreach (var (x, z) in l.Squares) { ref short at = ref _filled[i][(z - _z0) * _nx + x - _x0]; if (at == 0) at = (short)(l.Mass + 1); }
    }

    private static HashSet<(int X, int Z)> Grown(HashSet<(int X, int Z)> squares, int by)
    {
        var all = new HashSet<(int, int)>();
        foreach (var (x, z) in squares) for (int i = -by; i <= by; i++) for (int j = -by; j <= by; j++) all.Add((x + i, z + j));
        return all;
    }
    private static HashSet<(int X, int Z)> Shrunk(HashSet<(int X, int Z)> squares, int by) =>
        [.. squares.Where(s => { for (int i = -by; i <= by; i++) for (int j = -by; j <= by; j++) if (!squares.Contains((s.X + i, s.Z + j))) return false; return true; })];

    private bool Clear((int X, int Z) s, float low, float high) => Clear(new Rect(s.X, s.Z, s.X + 1, s.Z + 1).Metres, low, high);

    private void KeepOpen()
    {
        foreach (var w in _plan.Ways.Where(w => w.B is null))
        {
            var face = w.At + Compass.Flat(w.Facing) * 0.25f;
            bool hatch = w.Kind == WayKind.Entrance;
            _open.Add(new(Area.Before(face, w.Facing, w.Width + (hatch ? 1.6f : 1), hatch ? 2.9f : 5), w.Bottom + (hatch ? 0.02f : -0.4f), w.Top + 0.45f));
        }
        var (dock, lane) = (_sea.Dock, _sea.Lane());
        // Under a pool the boat comes along below the floor. In front of a collar it lies beside the wall.
        if (dock.Kind == "pool") _open.Add(new(lane, Foundation, dock.Room.Floor - BelowPool));
        else _open.Add(new(lane, Foundation, dock.At.Y + _plan.Recipe.Boat.Height / 2 + 1));
    }

    /// <summary>Walls, floors and roofs around the rooms of a building, floor by floor, with ledges where the floors meet.</summary>
    private void Wrap(int mass)
    {
        var (_, block, passage) = Masses[mass];
        if (passage is not null) { Fill(mass, Grown([.. passage.Cells.Keys], 1), passage.Floor - Below, passage.Ceiling + Below); return; }
        float below = block!.Theme == "dock" && _sea.Dock.Kind == "pool" ? BelowPool : Below;
        var rng = Rng.For(_plan.Recipe.Seed, "hull " + block.Id);
        bool ledges = rng.Chance(0.6f);
        var floors = block.Rooms.GroupBy(r => r.Level).OrderByDescending(g => g.Key).Select(g => (Level: g.Key, g.First().Floor, Rooms: g.ToList())).ToList();
        HashSet<(int X, int Z)>? under = null;
        foreach (var (_, floor, rooms) in floors)
        {
            var around = Grown([.. rooms.SelectMany(r => r.Cells.Keys)], 1);
            float top = floor + Sea.RoomHeight + Above;
            // Corridors are lower than rooms, but the concrete above them is thicker, so that no gap is left under the next floor.
            foreach (var r in rooms) Fill(mass, Grown([.. r.Cells.Keys], 1), floor - below, MathF.Max(top, r.Ceiling + Above));
            // Narrow gaps between rooms are filled, so that the building is one big form. Not in front of a window, though.
            var closed = Shrunk(Grown(around, 3), 3);
            closed.ExceptWith(around);
            var gaps = closed.Where(s => Clear(s, floor - below, top)).ToList();
            Fill(mass, gaps, floor - below, top);
            around.UnionWith(gaps);
            if (ledges) Fill(mass, Grown(around, 1).Where(s => !around.Contains(s) && Clear(s, floor - below, floor - 0.1f)), floor - below, floor - 0.1f);
            // An upper floor that reaches out rests on a step of concrete.
            if (under is not null) foreach (var (out_, high) in new[] { (1, 1.0f), (2, 0.5f) })
                Fill(mass, Grown(under, out_).Where(s => around.Contains(s) && !under.Contains(s) && Clear(s, floor - below - high, floor - below)), floor - below - high, floor - below);
            under = around;
            Roofs[block] = MathF.Max(Roofs.GetValueOrDefault(block), rooms.Max(r => r.Ceiling) + Above);
        }
    }

    /// <summary>Parapets around all roofs, and what stands on the highest: plain boxes of concrete, and on one building a tower that one sees from afar.</summary>
    private void Roof(int mass, Block block)
    {
        var rng = Rng.For(_plan.Recipe.Seed, "roof " + block.Id);
        bool heavy = rng.Chance(0.55f);
        var roofs = new Dictionary<int, HashSet<(int X, int Z)>>();
        foreach (var l in _layers.Where(l => l.Mass == mass).ToList()) foreach (var s in l.Squares)
            if (At(s.X, s.Z, LayerAt(l.High)) < 0 && l.High >= Mm(block.Rooms.Min(r => r.Floor) + 2)) { if (!roofs.TryGetValue(l.High, out var set)) roofs[l.High] = set = []; set.Add(s); }
        foreach (var (y, squares) in roofs.OrderBy(r => r.Key))
        {
            // Its highest layer may be a narrow ledge, which needs no parapet.
            var wide = Grown(Shrunk(squares, 1), 1);
            wide.IntersectWith(squares);
            if (wide.Count < 40) continue;
            float top = y / 1000f;
            bool Edge((int X, int Z) s) { for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) if (At(s.X + i, s.Z + j, LayerAt(y - 1)) < 0) return true; return false; }
            Fill(mass, wide.Where(s => Edge(s) && Clear(s, top, top + Parapet)), top, top + Parapet);
            if (heavy) Fill(mass, Grown(wide, 1).Where(s => At(s.X, s.Z, LayerAt(y - 1)) < 0 && Clear(s, top - 0.5f, top + Parapet)), top - 0.5f, top + Parapet);
            if (y != roofs.Keys.Max()) continue;

            var inner = Shrunk(wide, 3);
            if (block.Theme == "landmark" && Place(inner, 5, 13) is { } slab)
            {
                float high = rng.Whole(18, 24) * 0.5f;
                Fill(mass, slab.Squares, top, top + high);
                // A second, lower slab across it.
                var (x0, z0, x1, z1) = (slab.Rect.X0, slab.Rect.Z0, slab.Rect.X1, slab.Rect.Z1);
                var across = slab.Rect.Width > slab.Rect.Length ? new Rect(x0 + 4, z0 - 3, x0 + 8, z1 + 3) : new Rect(x0 - 3, z0 + 4, x1 + 3, z0 + 8);
                Fill(mass, Squares(across.Metres).Where(wide.Contains), top, top + high * 0.55f);
                Tower = Geo.Flat(slab.Rect.Metres.Middle, top + high);
                continue;
            }
            for (int i = 0, n = rng.Whole(1, 3); i < n; i++) if (Place(inner, rng.Whole(4, 7), rng.Whole(6, 12)) is { } box) { Fill(mass, box.Squares, top, top + rng.Whole(2, 5) * 0.5f); inner.ExceptWith(Grown([.. box.Squares], 2)); }
        }

        (Rect Rect, List<(int X, int Z)> Squares)? Place(HashSet<(int X, int Z)> on, int width, int length)
        {
            var spots = on.OrderBy(s => s.X).ThenBy(s => s.Z).ToList();
            for (int go = 0; go < 80 && spots.Count > 0; go++)
            {
                var (x, z) = rng.Pick(spots);
                var r = go % 2 == 0 ? new Rect(x, z, x + width, z + length) : new Rect(x, z, x + length, z + width);
                var all = Squares(r.Metres).ToList();
                if (all.All(on.Contains)) return (r, all);
            }
            return null;
        }
    }

    /// <summary>A platform in front of the diver's hatch. Builder.Hull.cs leads a stair from it to the sea bed.</summary>
    private void Landing()
    {
        var hatch = _plan.WaysOf(_sea.Escape).First(w => w.B is null && w.Kind == WayKind.Entrance);
        var squares = Squares(Area.Before(hatch.At + Compass.Flat(hatch.Facing) * 0.25f, hatch.Facing, 3.5f, 3)).ToList();
        var r = new Rect(squares.Min(s => s.X), squares.Min(s => s.Z), squares.Max(s => s.X) + 1, squares.Max(s => s.Z) + 1);
        Platform = r.Metres;
        int mass = Masses.FindIndex(m => m.Block?.Rooms.Contains(_sea.Escape) == true);
        Fill(mass, squares, hatch.Bottom - Below, hatch.Bottom);
        // Two posts at its outer corners.
        bool x = hatch.Facing % 2 == 0;
        foreach (var (px, pz) in squares.Where(s => (x ? s.X == (hatch.Facing == 0 ? r.X1 - 1 : r.X0) : s.Z == (hatch.Facing == 1 ? r.Z1 - 1 : r.Z0)) && (x ? s.Z == r.Z0 || s.Z == r.Z1 - 1 : s.X == r.X0 || s.X == r.X1 - 1)))
            Fill(mass, [(px, pz)], Foundation, hatch.Bottom - Below);
    }

    private Stair? Descent()
    {
        var hatch = _plan.WaysOf(_sea.Escape).First(w => w.B is null && w.Kind == WayKind.Entrance);
        var a = Platform;
        float high = hatch.Bottom, landing = high > 5 ? 1.6f : 0, run = high * 1.55f;
        foreach (int way in new[] { hatch.Facing, hatch.Facing + 1 & 3, hatch.Facing + 3 & 3 })
        {
            var from = a.Middle + Compass.Flat(way) * ((way % 2 == 0 ? a.Width : a.Length) / 2);
            // Beside the wall it has to keep off the ledges.
            if (way != hatch.Facing) from += Compass.Flat(hatch.Facing) * 0.5f;
            var all = Area.Before(from, way, 2 * Stair.Half + 0.3f, run + landing + 1);
            if (Free(all, 0.1f, high + 2) && Clear(all, 0.1f, high + 1) && !_sea.Buttresses.Any(b => b.Foot.Touches(all))) return new(way, from, high, run, landing);
        }
        return null;
    }

    /// <summary>Close to the sea bed a building has a plinth. Higher up it stands on thick legs, but never where the boat comes along.</summary>
    private void Stand(int mass)
    {
        var (_, block, passage) = Masses[mass];
        var rng = Rng.For(_plan.Recipe.Seed, "legs " + Masses[mass].Id);
        // All squares with nothing below them but water, by the height of the concrete above.
        var hangs = new Dictionary<int, HashSet<(int X, int Z)>>();
        for (int x = _x0; x < _x0 + _nx; x++) for (int z = _z0; z < _z0 + _nz; z++) for (int l = 0; l < _filled.Length; l++)
        {
            if (At(x, z, l) is var m && m < 0) continue;
            if (m == mass && _heights[l] > 0) { if (!hangs.TryGetValue(_heights[l], out var set)) hangs[_heights[l]] = set = []; set.Add((x, z)); }
            break;
        }
        int count = 0;
        foreach (var (y, squares) in hangs.OrderBy(h => h.Key))
        {
            float high = y / 1000f;
            if (high < 2.2f && block is not null)
            {
                var plinth = Shrunk(squares, 3).Where(s => Clear(s, Foundation, high)).ToList();
                if (plinth.Count > 20) { Fill(mass, plinth, Foundation, high); count++; }
                continue;
            }
            var legs = new List<Rect>();
            bool slabs = rng.Chance(0.5f), turned = rng.Chance(0.5f);
            var (wide, long_) = passage is not null ? (3, 3) : slabs ? turned ? (2, 7) : (7, 2) : (3, 3);
            int apart = passage is not null ? 13 : 11;
            // The corners first, then whatever lies far enough from all others.
            var (x0, z0, x1, z1) = (squares.Min(s => s.X), squares.Min(s => s.Z), squares.Max(s => s.X) + 1, squares.Max(s => s.Z) + 1);
            foreach (var (x, z) in squares.OrderBy(s => Math.Min(s.X - x0, x1 - wide - s.X) + Math.Min(s.Z - z0, z1 - long_ - s.Z)).ThenBy(s => s.X).ThenBy(s => s.Z))
            {
                var r = new Rect(x, z, x + wide, z + long_);
                // A little inwards, so that the edge of the floor throws a shadow on them.
                if (legs.Any(o => Math.Max(Math.Max(o.X0 - r.X1, r.X0 - o.X1), Math.Max(o.Z0 - r.Z1, r.Z0 - o.Z1)) < apart - 3) || !Squares(r.Grow(passage is null ? 2 : 0).Metres).All(squares.Contains) || !Clear(r.Metres, Foundation, high)) continue;
                legs.Add(r);
                Fill(mass, Squares(r.Metres), Foundation, high);
            }
            count += legs.Count;
        }
        Legs[Masses[mass]] = count;
    }
}
