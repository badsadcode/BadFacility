using System.Numerics;
using BadFacility.Core;
using Silk.NET.OpenGL;
using CoreImage = BadFacility.Core.Image;
using Shape = BadFacility.Core.Shape;
using Vertex = BadFacility.Core.Vertex;

namespace BadFacility.Rendering;

/// <summary>Draws a facility with plain lamps and 4x MSAA. Works on GL 3.3 and GLES 3.0. How it talks to OpenGL comes from BadCaves.</summary>
public sealed unsafe class FacilityRenderer : IDisposable
{
    private const int MostLamps = 16, TextureSize = 512;
    /// <summary>From candela to the brightness of the picture.</summary>
    private const float Exposure = 0.05f;
    /// <summary>Eyes get used to the dark, so an emergency lamp looks this much brighter than it is.</summary>
    private const float DarkEyes = 12;
    private static float Bright(Lamp l) => l.Candela * Exposure * (l.Circuit == "emergency" ? DarkEyes : 1);

    private sealed record Gpu(uint Vao, uint Lines, uint[] Buffers, int Count);
    private sealed record Pictures(uint Color, uint Normal, uint Orm);
    /// <param name="Between">What lies lower or higher than this is cut off.</param>
    private sealed record Draw(Gpu Mesh, Vector3 Move, Vector3 Shift, Vector2 Between, int Mode, Material? Material, Room? Room, float Turn = 0);

    private readonly GL _gl;
    private readonly bool _es;
    private readonly uint _look;
    private readonly Dictionary<string, int> _uniforms = [];
    private readonly Dictionary<Shape, Gpu> _meshes = [];
    private readonly Dictionary<Material, Pictures> _textures = [];
    private readonly Dictionary<Room, MeshBuilder> _standIns = [];
    private readonly Dictionary<(int, float), Gpu> _rock = [];
    private readonly Dictionary<Part, Gpu> _solids = [];
    private readonly Dictionary<Room, Gpu> _water = [];
    private Gpu? _ground;
    private (MeshBuilder Mesh, Room Room)? _boat;
    private Facility? _facility;
    private uint _msaa, _msaaColor, _msaaDepth;
    private (int, int) _size;

    public FacilityRenderer(Func<string, nint> getProcAddress, bool es)
    {
        _gl = GL.GetApi(getProcAddress);
        _es = es;
        _look = Program(Shaders.Vertex, Shaders.Fragment);
    }

    /// <summary>What to draw from now on.</summary>
    public void Show(Facility f)
    {
        if (f == _facility) return;
        Forget();
        _facility = f;
        foreach (var r in f.Plan.Rooms) if (StandIns.Of(f.Plan, r) is { } b) _standIns[r] = b;
        // On the sea bed there is no ground to see, and a boat lies in the dock.
        if (f.Plan.Sea is { } sea) { _boat = (StandIns.Boat(f.Plan), sea.Dock.Room); _ground = SeaBed(f.Plan); return; }
        var ground = Facility.GroundOf(f.Plan, 90);
        uint grass = Vertex.Pack(Geo.Linear(0x6C7358));
        _ground = Create([.. ground.Points.Select(p => new Vertex(p, Vector3.UnitY, default, grass))], [.. Enumerable.Range(0, ground.Points.Count)]);
    }

    public FrameStats Render(View v)
    {
        if (_facility is not { } f) return default;
        // Everything a frame needs is uploaded first, because that changes the bindings.
        var draws = new List<Draw>();
        int triangles = 0, parts = 0;
        var everywhere = new Vector2(-1e6f, 1e6f);
        var here = v.Look == Look.Inside ? v.Visit?.RoomAt(v.Eye - Vector3.UnitY * 1.2f) : null;
        var sea = f.Plan.Sea;
        bool swims = sea is not null && (v.Look == Look.Outside || v.Look == Look.Inside && here is null);
        // Through the windows of a dry room one looks out into the sea.
        bool looksOut = sea is not null && !swims && v.Look == Look.Inside && here!.Sees.Any(i => Facing(f.Plan.Rooms[i]));
        bool open = swims || looksOut || sea is null && (v.Look == Look.Outside || v.Look == Look.Inside && (here is null || here.Level == 0));

        void AddPart(Part part, Vector3 shift, Vector2 between, int level)
        {
            var at = v.Visit?.Where(part) ?? part.At;
            float turn = v.Visit?.TurnOf(part) ?? 0;
            if (part.Lamp is { } lamp && v.Look == Look.Inside && !Burns(lamp, v)) return;
            foreach (var (material, shape) in part.Levels[level].Shapes)
                draws.Add(new(MeshOf(shape), at, shift, between, v.Mode == ViewMode.Clay ? 2 : material == Material.Glow ? 4 : material == Material.Glass ? 3 : 0, material, part.Room, turn));
            triangles += part.Triangles(level);
            parts++;
        }
        void AddStandIns(Room r, Vector3 shift, Vector2 between)
        {
            if (v.StandIns && _boat is { } boat && boat.Room == r) foreach (var (material, shape) in boat.Mesh.Shapes) draws.Add(new(MeshOf(shape), default, shift, between, v.Mode == ViewMode.Clay ? 2 : 0, material, r));
            if (v.StandIns && _standIns.TryGetValue(r, out var b)) foreach (var (material, shape) in b.Shapes) draws.Add(new(MeshOf(shape), default, shift, between, v.Mode == ViewMode.Clay ? 2 : 0, material, r));
        }

        if (v.Look is Look.Cutaway or Look.Storeys)
            for (int storey = 1; storey <= f.Plan.Lowest; storey++)
            {
                if (v.Look == Look.Cutaway && storey != v.Storey) continue;
                float floor = View.FloorOf(f.Plan, storey), cut = floor + v.Cut;
                var shift = v.Look == Look.Storeys ? View.Beside(f.Plan, storey) : default;
                // Side by side, each storey shows only its own part of a staircase or a shaft.
                var between = new Vector2(v.Look == Look.Storeys ? floor - 1 : -1e6f, cut);
                foreach (var part in f.Parts.Where(p => p.Room is { } r && r.Reaches(storey) || p.Other?.Reaches(storey) == true)) AddPart(part, shift, between, 0);
                foreach (var r in f.Plan.Rooms.Where(r => r.Reaches(storey))) AddStandIns(r, shift, between);
                draws.Add(new(RockOf(f, storey, v.Cut), default, shift, everywhere, 3, null, null));
            }
        else
        {
            foreach (var part in f.Parts)
            {
                // As a game does it: only what can be seen from here.
                if (part.Room is null ? !open : v.Look == Look.Outside ? part.Room.Level != 0 && !Shows(part) : here is not null && !here.Sees.Contains(part.Room.Index) && !(part.Other is { } o && here.Sees.Contains(o.Index))) continue;
                float far = part.Room is { } r ? Distance(v.Eye, r) : Vector3.Distance(v.Eye, part.At) * 0.5f;
                if (sea is not null && part.Room is null) far = v.Look == Look.Outside ? 0 : Distance(v.Eye, part) * 0.4f;
                AddPart(part, default, everywhere, v.Level >= 0 ? v.Level : far < 16 ? 0 : far < 34 ? 1 : 2);
            }
            foreach (var r in f.Plan.Rooms) if (here is null ? !swims || r == sea!.Dock.Room || Facing(r) : here.Sees.Contains(r.Index)) AddStandIns(r, default, everywhere);
            if (open) draws.Add(new(_ground!, default, default, everywhere, 3, null, null));
        }
        // Water is drawn last, because one sees through it. The exported model has none: a game makes its own.
        var water = new List<Draw>();
        void AddWater(Room r, Vector3 shift, float cut)
        {
            if (sea is null) return;
            if (sea.Dock.Kind == "pool" && sea.Dock.Room == r) water.Add(new(PoolOf(sea), new(0, r.Floor - 0.5f, 0), shift, everywhere, 3, null, r));
            var section = sea.Of(r);
            if ((v.Visit is { } visit ? visit.LevelOf(section) : section.Water) is not { } level || level <= r.Floor) return;
            level = MathF.Min(level, cut);
            if (level < r.Ceiling) water.Add(new(WaterOf(r), new(0, level, 0), shift, everywhere, 3, null, r));
        }
        if (v.Look is Look.Cutaway or Look.Storeys)
            for (int storey = 1; storey <= f.Plan.Lowest; storey++) { if (v.Look == Look.Storeys || storey == v.Storey) foreach (var r in f.Plan.Rooms.Where(r => r.Reaches(storey))) AddWater(r, v.Look == Look.Storeys ? View.Beside(f.Plan, storey) : default, View.FloorOf(f.Plan, storey) + v.Cut - 0.02f); }
        else if (!swims) foreach (var r in f.Plan.Rooms) if (here is null || here.Sees.Contains(r.Index)) AddWater(r, default, 1e6f);
        var solids = new List<(Gpu, Vector3, float)>();
        if (v.Collision) foreach (var part in f.Parts.Where(p => p.Solid.Count > 0 && (v.Look == Look.Outside ? p.Room is null : p.Room is { } r && (v.Look == Look.Inside ? here is null || here.Sees.Contains(r.Index) : r.Reaches(v.Storey))))) solids.Add((SolidOf(part), v.Visit?.Where(part) ?? part.At, v.Visit?.TurnOf(part) ?? 0));
        foreach (var d in draws) if (d.Material is { } m) Load(m);

        EnsureTarget(v.Width, v.Height);
        Reset();
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _msaa);
        _gl.Viewport(0, 0, (uint)v.Width, (uint)v.Height);
        var back = swims && v.Look == Look.Outside ? Deep : swims || looksOut ? Dark : v.Look == Look.Outside || open ? new Vector3(0.60f, 0.68f, 0.76f) : v.Look == Look.Inside ? sea is null ? default : new Vector3(0.008f, 0.035f, 0.05f) : new Vector3(0.085f, 0.10f, 0.115f);
        _gl.ClearColor(back.X, back.Y, back.Z, 1);
        _gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
        _gl.UseProgram(_look);
        Set("uViewProjection", v.Camera * v.Projection); Set("uEye", v.Eye); Set("uColor", 0); Set("uNormal", 1); Set("uOrm", 2);
        Set("uLook", (int)v.Look); Set("uTorch", v.Torch ? Vector3.Normalize(v.Target - v.Eye) : Vector3.Zero);
        Set("uTint", new Vector3(0.93f, 0.72f, 0.36f));
        // From above one wants to see the whole station, so there the water is much clearer than for somebody who swims.
        Set("uDeep", v.Look == Look.Outside ? new Vector3(0.0035f, 0.017f, 0.024f) : new Vector3(0.0014f, 0.0080f, 0.0125f)); _gl.Uniform2(At("uWater"), 0f, 0f);
        Room? lit = null;
        bool first = true;
        Material? bound = null;
        foreach (var d in draws.OrderBy(d => d.Room?.Index ?? -1).ThenBy(d => d.Material).Concat(water))
        {
            if ((v.Look == Look.Inside || swims) && (first || lit != d.Room)) { Lamps(f, v, d.Room); (lit, first) = (d.Room, false); }
            if (swims || looksOut) _gl.Uniform2(At("uWater"), d.Room is null ? v.Look == Look.Outside ? 0.9f : 0.30f : 0, v.Look == Look.Outside ? 0.006f : swims || d.Room is null ? 0.028f : 0);
            // Nothing outside waits for a lamp: there, the day is enough.
            Set("uLook", swims || looksOut ? 3 : v.Look == Look.Inside && d.Room is null ? 2 : (int)v.Look);
            if (d.Material is { } m && _textures.TryGetValue(m, out var pictures) && bound != m) { Bind(0, pictures.Color); Bind(1, pictures.Normal); Bind(2, pictures.Orm); bound = m; }
            Set("uMode", v.Mode == ViewMode.Wireframe && d.Material is not null ? 1 : d.Mode);
            Set("uMove", d.Move); Turn(d.Turn); Set("uShift", d.Shift); _gl.Uniform2(At("uBetween"), d.Between.X, d.Between.Y);
            // Gratings are seen from both sides, but they have a face for each. Glass is only a tint here.
            if (d.Material == Material.Glass) { _gl.Enable(EnableCap.Blend); _gl.BlendFunc(BlendingFactor.ConstantAlpha, BlendingFactor.OneMinusConstantAlpha); _gl.BlendColor(0, 0, 0, 0.18f); }
            bool wet = d.Mesh == _pool || d.Room is { } wetRoom && _water.GetValueOrDefault(wetRoom) == d.Mesh;
            if (wet) { _gl.Enable(EnableCap.Blend); _gl.BlendFunc(BlendingFactor.ConstantAlpha, BlendingFactor.OneMinusConstantAlpha); _gl.BlendColor(0, 0, 0, 0.7f); }
            if (v.Mode == ViewMode.Wireframe) Paint(d.Mesh.Lines, PrimitiveType.Lines, d.Mesh.Count * 2); else Paint(d.Mesh.Vao, PrimitiveType.Triangles, d.Mesh.Count);
            if (d.Material == Material.Glass || wet) _gl.Disable(EnableCap.Blend);
        }
        if (solids.Count > 0)
        {
            float cut = v.Look == Look.Cutaway ? View.FloorOf(f.Plan, v.Storey) + v.Cut : 1e6f;
            Set("uMode", 1); Set("uTint", new Vector3(0.35f, 0.95f, 0.55f)); Set("uShift", Vector3.Zero); _gl.Uniform2(At("uBetween"), -1e6f, cut);
            foreach (var (mesh, move, turn) in solids) { Set("uMove", move); Turn(turn); Paint(mesh.Lines, PrimitiveType.Lines, mesh.Count * 2); }
        }

        _gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer, _msaa);
        _gl.BindFramebuffer(FramebufferTarget.DrawFramebuffer, v.Framebuffer);
        _gl.BlitFramebuffer(0, 0, v.Width, v.Height, 0, 0, v.Width, v.Height, ClearBufferMask.ColorBufferBit, BlitFramebufferFilter.Nearest);
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, v.Framebuffer);
        _gl.BindVertexArray(0);
        _gl.UseProgram(0);
        var error = _gl.GetError();
        if (error != GLEnum.NoError) throw new InvalidOperationException($"OpenGL error {error} while drawing.");
        return new(triangles, parts, f.Parts.Count);
    }

    private static bool Burns(Lamp l, View v) => v.Visit is { } visit ? visit.Lit(l) : l.State is "on" or "emergency";

    /// <summary>What one sees from outside through windows and open hatches: rooms with such an opening, and what belongs to them.</summary>
    private bool Facing(Room r) => _facility!.Plan.WaysOf(r).Any(w => w.B is null);
    private bool Shows(Part p) => _facility!.Plan.Sea is not null && p.Room is { } r && Facing(r);

    private static float Distance(Vector3 p, Part part)
    {
        // Parts in the open begin at the origin, wherever they stand, so their points have to say how far they are.
        float best = float.MaxValue;
        foreach (var shape in part.Levels[2].Shapes.Values) for (int i = 0; i < shape.Vertices.Count; i += 3) best = MathF.Min(best, Vector3.DistanceSquared(p, shape.Vertices[i].Position + part.At));
        return best == float.MaxValue ? Vector3.Distance(p, part.At) : MathF.Sqrt(best);
    }

    /// <summary>What the far end of the water looks like, from above and for a diver. They match uDeep after the shader has finished with it.</summary>
    private static readonly Vector3 Deep = new(0.04f, 0.113f, 0.140f), Dark = new(0.025f, 0.065f, 0.087f);

    /// <summary>The sea bed for the picture: sand with low dunes. A game has its own; the exported model ends in the ground.</summary>
    private Gpu SeaBed(Plan plan)
    {
        const float step = 3, reach = 150;
        var all = plan.Rooms.Select(r => r.Bounds.Metres).ToList();
        float x0 = all.Min(a => a.X0) - reach, z0 = all.Min(a => a.Z0) - reach;
        int nx = (int)((all.Max(a => a.X1) + reach - x0) / step) + 1, nz = (int)((all.Max(a => a.Z1) + reach - z0) / step) + 1;
        float High(float x, float z)
        {
            // Flat where something stands, rough further out.
            float near = all.Min(a => MathF.Max(MathF.Max(MathF.Max(a.X0 - x, x - a.X1), MathF.Max(a.Z0 - z, z - a.Z1)), 0)), out_ = Math.Clamp(near / 60, 0, 1);
            return (Noise.At(new(x * 0.07f, 0, z * 0.07f), 5) - 0.5f) * 0.25f + (Noise.At(new(x * 0.025f, 0, z * 0.025f), 6) - 0.35f) * 14 * out_ * out_;
        }
        var b = new MeshBuilder(1);
        var high = new float[nx + 1, nz + 1];
        for (int i = 0; i <= nx; i++) for (int j = 0; j <= nz; j++) high[i, j] = High(x0 + i * step, z0 + j * step);
        Vector3 P(int i, int j) => new(x0 + i * step, high[i, j], z0 + j * step);
        for (int i = 0; i < nx; i++) for (int j = 0; j < nz; j++)
        {
            Vector3 C(int x, int z) => new Vector3(0.155f, 0.14f, 0.105f) * (0.6f + 0.8f * Noise.At(new(x * 0.31f, 0, z * 0.31f), 7));
            b.Quad(P(i, j), P(i + 1, j), P(i + 1, j + 1), P(i, j + 1), Vector3.UnitY, Material.Paint, C(i, j), C(i + 1, j), C(i + 1, j + 1), C(i, j + 1));
        }
        return MeshOf(b.Shapes[Material.Paint], false);
    }

    private static float Distance(Vector3 p, Room r) { var m = r.Bounds.Metres; return Vector3.Distance(p, Vector3.Clamp(p, new(m.X0, r.Floor, m.Z0), new(m.X1, r.Ceiling, m.Z1))); }

    /// <summary>
    /// The lamps that shine on one room: its own, and those right behind its open ways. There are no shadows, so lamps of other rooms stay out.
    /// </summary>
    private void Lamps(Facility f, View v, Room? room)
    {
        var all = f.Lamps.Where(l => Burns(l, v) && l.Candela > 0).ToList();
        var own = all.Where(l => l.Room == room).ToList();
        float sum = own.Sum(l => Bright(l) * (l.Circuit == "emergency" ? 0.6f : 1));
        // Light that has bounced around. In a big room the same lamps give less of it.
        var ambient = new Vector3(0.018f, 0.021f, 0.026f);
        if (room is not null && sum > 0) ambient += Geo.Linear(own[0].Color) * (sum / (room.Size + 25) * 0.22f);
        Set("uAmbient", ambient);
        var near = own.OrderBy(l => Vector3.DistanceSquared(l.At, v.Look == Look.Outside ? v.Target : v.Eye)).Take(MostLamps).ToList();
        Span<Vector4> at = stackalloc Vector4[MostLamps], way = stackalloc Vector4[MostLamps];
        Span<Vector3> color = stackalloc Vector3[MostLamps];
        for (int i = 0; i < near.Count; i++) { var l = near[i]; at[i] = new(l.At, l.Range); way[i] = new(l.Facing, l.Circuit == "emergency" ? 0.3f : 1); color[i] = Geo.Linear(l.Color) * Bright(l); }
        fixed (Vector4* a = at) _gl.Uniform4(At("uLampAt"), MostLamps, (float*)a);
        fixed (Vector4* w = way) _gl.Uniform4(At("uLampWay"), MostLamps, (float*)w);
        fixed (Vector3* c = color) _gl.Uniform3(At("uLampColor"), MostLamps, (float*)c);
        Set("uLampCount", near.Count);
    }

    /// <summary>
    /// The rock around the rooms of a storey, flat at the height of the cut, with the thickness of all walls. This is what makes the picture
    /// look like a model that somebody has sawn open.
    /// </summary>
    private Gpu RockOf(Facility f, int storey, float cut)
    {
        if (_rock.TryGetValue((storey, cut), out var known)) return known;
        var b = new MeshBuilder(1);
        float floor = View.FloorOf(f.Plan, storey), top = floor + cut;
        var rooms = f.Plan.Rooms.Where(r => r.Reaches(storey)).ToList();
        int x0 = rooms.Min(r => r.Bounds.X0) - 3, z0 = rooms.Min(r => r.Bounds.Z0) - 3, x1 = rooms.Max(r => r.Bounds.X1) + 3, z1 = rooms.Max(r => r.Bounds.Z1) + 3;
        var empty = new HashSet<(int, int)>();
        foreach (var r in rooms) { if (r.Circular) { for (int x = r.Bounds.X0; x < r.Bounds.X1; x++) for (int z = r.Bounds.Z0; z < r.Bounds.Z1; z++) empty.Add((x, z)); } else foreach (var c in r.Cells.Keys) empty.Add(c); }
        foreach (var w in f.Plan.Ways.Where(w => w.Level == storey && top < w.Top + w.Frame && top > w.Bottom))
        {
            var a = Area.Before(w.At - Compass.Flat(w.Facing) * 0.25f, w.Facing, w.Width + 0.2f, 0.5f);
            for (float x = a.X0 + 0.05f; x < a.X1; x += 0.1f) for (float z = a.Z0 + 0.05f; z < a.Z1; z += 0.1f) empty.Add((Compass.SquareAt(x), Compass.SquareAt(z)));
        }
        // One metre of rock around everything is enough, and shows the shape of the station.
        var rock = new HashSet<(int X, int Z)>();
        foreach (var (x, z) in empty) for (int i = -2; i <= 2; i++) for (int j = -2; j <= 2; j++) if (!empty.Contains((x + i, z + j))) rock.Add((x + i, z + j));
        Vector3 color = new(0.026f, 0.029f, 0.034f), side = color * 0.8f;
        for (int z = z0; z < z1; z++) for (int x = x0; x < x1; x++)
        {
            if (!rock.Contains((x, z))) continue;
            int from = x;
            while (rock.Contains((x, z))) x++;
            float a0 = Compass.Line(from), a1 = Compass.Line(x), b0 = Compass.Line(z), b1 = Compass.Line(z + 1);
            b.Quad(new(a0, top, b0), new(a1, top, b0), new(a1, top, b1), new(a0, top, b1), Vector3.UnitY, Material.Paint, color);
        }
        foreach (var (x, z) in rock.OrderBy(c => c.X).ThenBy(c => c.Z)) for (int way = 0; way < 4; way++)
        {
            var to = (x + Compass.Ways[way].X, z + Compass.Ways[way].Z);
            if (rock.Contains(to) || empty.Contains(to)) continue;
            Vector3 n = Compass.Vector(way) * 0.25f, t = Compass.Vector(way + 1) * 0.25f, m = new(x * Compass.Square, 0, z * Compass.Square);
            b.Quad(m + n - t + Vector3.UnitY * (floor - 0.6f), m + n + t + Vector3.UnitY * (floor - 0.6f), m + n + t + Vector3.UnitY * top, m + n - t + Vector3.UnitY * top, n, Material.Paint, side);
        }
        foreach (var r in rooms)
        {
            // Around a round hall, a fan in each corner of its square.
            if (r.Circular) foreach (var e in r.Edges.Where((_, i) => i % (Room.Arcs + 1) != 0))
            {
                var m = r.Bounds.Metres;
                Vector2 middle = (e.From + e.To) / 2, corner = new(middle.X > r.Middle.X ? m.X1 : m.X0, middle.Y > r.Middle.Y ? m.Z1 : m.Z0);
                b.Triangle(Geo.Flat(e.From, top), Geo.Flat(e.To, top), Geo.Flat(corner, top), Vector3.UnitY, Material.Paint, color);
            }
            // Half squares, where a corner is cut off.
            foreach (var ((x, z), cell) in r.Cells.Where(c => c.Value is not (Cell.Full or Cell.Part)))
            {
                float a0 = Compass.Line(x), a1 = Compass.Line(x + 1), b0 = Compass.Line(z), b1 = Compass.Line(z + 1);
                Vector3 wn = new(a0, top, b0), en = new(a1, top, b0), es = new(a1, top, b1), ws = new(a0, top, b1);
                var (p, q, s) = cell switch { Cell.NoWestNorth => (wn, en, ws), Cell.NoEastNorth => (wn, en, es), Cell.NoEastSouth => (en, es, ws), _ => (wn, es, ws) };
                b.Triangle(p, q, s, Vector3.UnitY, Material.Paint, color);
            }
            // Rooms lower than the cut: rock from their ceiling up.
            if (r.Ceiling < top) foreach (var e in r.Edges) b.Quad(Geo.Flat(e.From, r.Ceiling), Geo.Flat(e.To, r.Ceiling), Geo.Flat(e.To, top), Geo.Flat(e.From, top), Geo.Flat(e.Inward, 0), Material.Paint, side);
        }
        return _rock[(storey, cut)] = MeshOf(b.Shapes[Material.Paint], false);
    }

    private Gpu? _pool;
    private Gpu WaterOf(Room r)
    {
        if (_water.TryGetValue(r, out var known)) return known;
        // One strip for each run of squares. Nothing on the sea bed has a slanted wall.
        var strips = r.Cells.Keys.GroupBy(c => c.Z).SelectMany(row =>
        {
            var xs = row.Select(c => c.X).Order().ToList();
            return xs.Where(x => !xs.Contains(x - 1)).Select(x => { int to = x; while (xs.Contains(to)) to++; return new Area(Compass.Line(x), Compass.Line(row.Key), Compass.Line(to), Compass.Line(row.Key + 1)); });
        });
        return _water[r] = Surface(strips);
    }
    private Gpu PoolOf(Sea sea) => _pool ??= Surface([sea.Dock.Opening]);
    private Gpu Surface(IEnumerable<Area> areas)
    {
        var b = new MeshBuilder(1);
        foreach (var a in areas) b.Quad(new(a.X0, 0, a.Z0), new(a.X1, 0, a.Z0), new(a.X1, 0, a.Z1), new(a.X0, 0, a.Z1), Vector3.UnitY, Material.Paint, new(0.012f, 0.05f, 0.055f));
        return MeshOf(b.Shapes[Material.Paint], false);
    }

    // ---------------------------------------------------------------- what is on the graphics card

    private Gpu MeshOf(Shape s, bool keep = true)
    {
        if (_meshes.TryGetValue(s, out var known)) return known;
        var mesh = Create([.. s.Vertices], [.. s.Indices]);
        if (keep) _meshes[s] = mesh;
        return mesh;
    }

    private Gpu SolidOf(Part p) => _solids.TryGetValue(p, out var known) ? known : _solids[p] = Create([.. p.Solid.Points.Select(q => new Vertex(q, Vector3.UnitY, default, uint.MaxValue))], [.. Enumerable.Range(0, p.Solid.Points.Count)]);

    private void Load(Material m)
    {
        if (_textures.ContainsKey(m) || Core.TextureSet.For(m, TextureSize) is not { } t) return;
        _textures[m] = new(Texture(t.Color, true), Texture(t.Normal, false), Texture(t.Orm, false));
    }

    private void Forget()
    {
        foreach (var mesh in _meshes.Values.Concat(_rock.Values).Concat(_solids.Values).Concat(_water.Values)) Delete(mesh);
        if (_pool is { } pool) Delete(pool);
        if (_ground is { } g) Delete(g);
        _meshes.Clear(); _rock.Clear(); _solids.Clear(); _standIns.Clear(); _water.Clear();
        (_ground, _pool, _boat) = (null, null, null);
    }

    private void Paint(uint vao, PrimitiveType kind, int count) { _gl.BindVertexArray(vao); _gl.DrawElements(kind, (uint)count, DrawElementsType.UnsignedInt, null); }

    // Avalonia shares its context, so nothing about the state can be taken for granted.
    private void Reset()
    {
        foreach (var cap in new[] { EnableCap.ScissorTest, EnableCap.StencilTest, EnableCap.Blend }) _gl.Disable(cap);
        _gl.Enable(EnableCap.DepthTest); _gl.DepthFunc(DepthFunction.Lequal); _gl.DepthMask(true); _gl.ColorMask(true, true, true, true);
        _gl.Enable(EnableCap.CullFace); _gl.CullFace(TriangleFace.Back); _gl.FrontFace(FrontFaceDirection.Ccw);
        for (uint unit = 0; unit < 5; unit++) _gl.BindSampler(unit, 0);
    }

    private Gpu Create(Vertex[] vertices, int[] indices)
    {
        var lines = new int[indices.Length * 2];
        for (int i = 0; i < indices.Length; i++) { lines[i * 2] = indices[i]; lines[i * 2 + 1] = indices[i % 3 == 2 ? i - 2 : i + 1]; }
        uint v = Buffer(BufferTargetARB.ArrayBuffer, vertices), a = Buffer(BufferTargetARB.ElementArrayBuffer, indices), b = Buffer(BufferTargetARB.ElementArrayBuffer, lines);
        return new(Vao(v, a), Vao(v, b), [v, a, b], indices.Length);
    }

    private uint Vao(uint vertices, uint indices)
    {
        uint vao = _gl.GenVertexArray();
        _gl.BindVertexArray(vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, vertices);
        for (uint i = 0; i < 4; i++) _gl.EnableVertexAttribArray(i);
        uint stride = (uint)sizeof(Vertex);
        _gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, stride, (void*)0);
        _gl.VertexAttribPointer(1, 3, VertexAttribPointerType.Float, false, stride, (void*)12);
        _gl.VertexAttribPointer(2, 2, VertexAttribPointerType.Float, false, stride, (void*)24);
        _gl.VertexAttribPointer(3, 4, VertexAttribPointerType.UnsignedByte, true, stride, (void*)32);
        _gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, indices);
        _gl.BindVertexArray(0);
        return vao;
    }

    private uint Buffer<T>(BufferTargetARB target, T[] data) where T : unmanaged
    {
        _gl.BindVertexArray(0);
        uint buffer = _gl.GenBuffer();
        _gl.BindBuffer(target, buffer);
        fixed (T* p = data) _gl.BufferData(target, (nuint)(data.Length * sizeof(T)), p, BufferUsageARB.StaticDraw);
        return buffer;
    }

    private uint Texture(CoreImage image, bool color)
    {
        uint texture = _gl.GenTexture();
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindTexture(TextureTarget.Texture2D, texture);
        fixed (byte* p = image.Pixels) _gl.TexImage2D(TextureTarget.Texture2D, 0, color ? InternalFormat.Srgb8Alpha8 : InternalFormat.Rgba8, (uint)image.Width, (uint)image.Height, 0, PixelFormat.Rgba, PixelType.UnsignedByte, p);
        _gl.GenerateMipmap(TextureTarget.Texture2D);
        Parameter(TextureParameterName.TextureMinFilter, GLEnum.LinearMipmapLinear);
        Parameter(TextureParameterName.TextureMagFilter, GLEnum.Linear);
        Parameter(TextureParameterName.TextureWrapS, GLEnum.Repeat);
        Parameter(TextureParameterName.TextureWrapT, GLEnum.Repeat);
        _gl.TexParameter(TextureTarget.Texture2D, (TextureParameterName)0x84FE, 8f); // anisotropy, which not every GLES driver knows
        _gl.GetError();
        return texture;
    }

    private void Bind(int unit, uint texture) { _gl.ActiveTexture(TextureUnit.Texture0 + unit); _gl.BindTexture(TextureTarget.Texture2D, texture); }
    private void Parameter(TextureParameterName name, GLEnum value) => _gl.TexParameter(TextureTarget.Texture2D, name, (int)value);

    private void EnsureTarget(int width, int height)
    {
        if (_size == (width, height)) return;
        ReleaseTarget();
        _size = (width, height);
        _msaaColor = Storage(InternalFormat.Rgba8);
        _msaaDepth = Storage(InternalFormat.DepthComponent24);
        _msaa = _gl.GenFramebuffer();
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _msaa);
        _gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, RenderbufferTarget.Renderbuffer, _msaaColor);
        _gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, RenderbufferTarget.Renderbuffer, _msaaDepth);
        var status = _gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer);
        if (status != GLEnum.FramebufferComplete) throw new InvalidOperationException($"Framebuffer incomplete: {status}");

        uint Storage(InternalFormat format)
        {
            uint buffer = _gl.GenRenderbuffer();
            _gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, buffer);
            _gl.RenderbufferStorageMultisample(RenderbufferTarget.Renderbuffer, 4, format, (uint)width, (uint)height);
            return buffer;
        }
    }

    private uint Program(string vertex, string fragment)
    {
        string header = _es ? "#version 300 es\nprecision highp float;\nprecision highp int;\n" : "#version 330 core\n";
        uint program = _gl.CreateProgram();
        foreach (var (type, source) in new[] { (ShaderType.VertexShader, vertex), (ShaderType.FragmentShader, fragment) })
        {
            uint shader = _gl.CreateShader(type);
            _gl.ShaderSource(shader, header + source);
            _gl.CompileShader(shader);
            if (_gl.GetShader(shader, ShaderParameterName.CompileStatus) == 0) throw new InvalidOperationException($"{type}: {_gl.GetShaderInfoLog(shader)}");
            _gl.AttachShader(program, shader);
            _gl.DeleteShader(shader);
        }
        _gl.LinkProgram(program);
        if (_gl.GetProgram(program, ProgramPropertyARB.LinkStatus) == 0) throw new InvalidOperationException(_gl.GetProgramInfoLog(program));
        return program;
    }

    private int At(string name) => _uniforms.TryGetValue(name, out int at) ? at : _uniforms[name] = _gl.GetUniformLocation(_look, name);
    private void Set(string name, Matrix4x4 value) => _gl.UniformMatrix4(At(name), 1, false, (float*)&value);
    private void Set(string name, Vector3 value) => _gl.Uniform3(At(name), value.X, value.Y, value.Z);
    /// <summary>About the vertical through the origin of the part.</summary>
    private void Turn(float angle) => _gl.Uniform2(At("uTurn"), MathF.Cos(angle), MathF.Sin(angle));
    private void Set(string name, int value) => _gl.Uniform1(At(name), value);

    private void Delete(Gpu mesh)
    {
        _gl.DeleteVertexArray(mesh.Vao); _gl.DeleteVertexArray(mesh.Lines);
        foreach (uint buffer in mesh.Buffers) _gl.DeleteBuffer(buffer);
    }

    private void ReleaseTarget()
    {
        if (_msaa == 0) return;
        _gl.DeleteFramebuffer(_msaa); _gl.DeleteRenderbuffer(_msaaColor); _gl.DeleteRenderbuffer(_msaaDepth);
        _msaa = 0;
    }

    public void Dispose()
    {
        Forget();
        foreach (var t in _textures.Values) { _gl.DeleteTexture(t.Color); _gl.DeleteTexture(t.Normal); _gl.DeleteTexture(t.Orm); }
        ReleaseTarget();
        _gl.DeleteProgram(_look);
    }
}
