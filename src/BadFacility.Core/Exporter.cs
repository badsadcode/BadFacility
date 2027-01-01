using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BadFacility.Core;

/// <summary>
/// Writes all files of one place. They follow Noor Interchange 0.4; docs/format.md describes what BadFacility adds.
/// Nothing in here may depend on the clock or on chance, because the same recipe has to give the same bytes.
/// </summary>
public static class Exporter
{
    /// <summary>The namespace for the ids of places, fixed for ever. The id itself comes from the recipe.</summary>
    private static readonly Guid Tool = new("6b1d3c52-0f7e-4c1a-9a55-badfac111710");
    /// <summary>
    /// When this version of the tool was made. The manifest wants a date, and the time of the export would change the file each time.
    /// </summary>
    private const string Made = "2027-01-01T00:00:00Z";
    private static readonly int[] TextureSizes = [512, 256, 128];
    private static readonly JsonSerializerOptions Tidy = new() { WriteIndented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The files by name, in the order in which they are written.</summary>
    public static List<(string Name, byte[] Bytes)> Files(Facility f)
    {
        string name = f.Recipe.FileName;
        var files = new List<(string Name, byte[] Bytes)>();
        var markers = new SortedDictionary<string, int>(StringComparer.Ordinal);
        for (int level = 0; level < 3; level++) files.Add((level == 0 ? name + ".glb" : $"{name}.lod{level}.glb", Model(f, level, markers)));
        files.Add((name + ".recipe.json", Text(f.Recipe.ToJson())));
        files.Add((name + ".facility.json", Text(f.Plan.Sea is null ? About(f) : SunkenData.About(f.Plan, f))));
        files.Add((name + ".walk.bin", f.Map.ToBytes()));
        files.Add((name + ".plan.svg", Encoding.UTF8.GetBytes(Drawing.Of(f.Plan).ToSvg())));
        files.Add((name + ".noor.json", Text(Manifest(f, files, markers))));
        return files;
    }

    /// <summary>Writes everything into a folder and returns the paths. A place that fails its proof is not written.</summary>
    public static List<string> Save(Facility f, string folder)
    {
        if (f.Checks.FirstOrDefault(c => !c.Passed) is { } bad) throw new ArgumentException($"This place fails its proof and is not exported. {bad.Rule}: {bad.Detail}");
        var files = Files(f);
        Directory.CreateDirectory(folder);
        var paths = new List<string>();
        foreach (var (name, bytes) in files) { paths.Add(Path.Combine(folder, name)); File.WriteAllBytes(paths[^1], bytes); }
        return paths;
    }

    // ---------------------------------------------------------------- the model

    private static byte[] Model(Facility f, int level, SortedDictionary<string, int> markers)
    {
        var (plan, glb) = (f.Plan, new Glb());
        var materials = new Dictionary<(Material, uint), int>();
        int MaterialOf(Material m, Shape s)
        {
            // Lamps have a colour each; everything else shares one material.
            uint color = m == Material.Glow ? s.Vertices[0].Color : 0;
            if (materials.TryGetValue((m, color), out int known)) return known;
            string name = "badfacility_" + m.ToString().ToLowerInvariant();
            if (m == Material.Glass) return materials[(m, color)] = glb.GlassMaterial(name);
            if (m == Material.Glow) return materials[(m, color)] = glb.GlowMaterial($"{name}_{color & 0xFFFFFF:x6}", new Vector3(color & 255, color >> 8 & 255, color >> 16 & 255) / 255, 4);
            var png = Pictures(m, TextureSizes[level]);
            return materials[(m, color)] = glb.Material(name, glb.Texture(name + "_color", png[0]), glb.Texture(name + "_normal", png[1]), glb.Texture(name + "_orm", png[2]), m == Material.Grate);
        }

        int root = glb.Node(f.Recipe.FileName, null);
        foreach (var part in f.Parts)
        {
            var extras = new JsonObject();
            if (part.Move is { } move) { extras["noor"] = new JsonObject { ["v"] = 1, ["part"] = part.Name.EndsWith("_car") ? "detail" : "door" }; extras["moves"] = Moves(move); }
            if (part.Lamp is { } lamp) extras["glows"] = lamp.Id;
            int? mesh = part.Triangles(level) == 0 ? null : glb.Mesh(part.Name, [.. part.Levels[level].Shapes.Where(s => s.Value.Triangles > 0).OrderBy(s => s.Key).Select(s => (s.Value.Vertices.ToArray(), s.Value.Indices.ToArray(), (int?)MaterialOf(s.Key, s.Value)))]);
            int node = glb.Node(part.Name, root, mesh, part.At, extras: extras.Count > 0 ? extras : null);
            // A body belongs to the part, so that it moves along with a door or a lift.
            if (level == 0 && part.Solid.Count > 0)
            {
                var (points, triangles) = Weld(part.Solid);
                glb.Node(part.Name + "-colonly", node, glb.Mesh(part.Name + "-colonly", (points, triangles, null)), extras: Noor(new() { ["collision"] = "mesh" }));
            }
        }
        if (level > 0) return glb.Build();

        int lamps = glb.Node("lamps", root), places = glb.Node("places", root), marks = glb.Node("markers", root);
        foreach (var l in f.Lamps.Where(l => l.Candela > 0))
        {
            // Emergency lamps shine as soon as the file is open. The others wait for the generator, so they are only marked.
            if (l.State == "emergency") glb.Node("Light_" + l.Id, lamps, at: l.At + l.Facing * 0.08f, extras: Noor(new() { ["id"] = l.Id }), light: glb.Light(l.Id, Geo.Linear(l.Color), l.Candela, l.Range));
            else Mark("light", l.Id, l.At, 0, new() { ["kind"] = "point", ["color"] = Numbers(Geo.Linear(l.Color)), ["intensity"] = l.Candela }, new() { ["circuit"] = l.Circuit, ["state"] = l.State, ["range"] = l.Range }, lamps);
        }
        foreach (var p in plan.Places) glb.Node("Place_" + p.Id, places, at: p.At, turn: Turn(p.Facing), extras: new() { ["prop"] = Prop(p) });

        if (plan.Sea is not null)
        {
            SunkenMarks(plan, Mark);
            // Noor Interchange has no marker for these yet, so they are plain nodes, like the places of props.
            void Plain(string name, Vector3 at, int facing, JsonObject what) => glb.Node(name, marks, at: at, turn: Turn(facing), extras: new() { ["badfacility"] = what });
            var sea = plan.Sea;
            Plain("Dock", sea.Dock.At, sea.Dock.Facing, new() { ["kind"] = "dock", ["dock"] = sea.Dock.Kind, ["boat"] = Numbers(new(plan.Recipe.Boat.Width, plan.Recipe.Boat.Height, plan.Recipe.Boat.Length)) });
            foreach (var s in sea.Sections.Where(s => s.Water is not null)) Plain("Water_" + s.Id, Geo.Flat(s.Rooms[0].Middle, s.Water!.Value), 1, new() { ["kind"] = "water", ["section"] = s.Id, ["pump"] = s.Pump?.Id });
            foreach (var h in sea.Hides) Plain("Hide_" + h.Id, Geo.Flat(h.At, h.Room.Floor), h.Facing, new() { ["kind"] = h.Kind, ["id"] = h.Id, ["fits"] = h.Fits });
        }
        foreach (var b in plan.Buildings) Mark("entrance", b.Id + "_entrance", Geo.Flat(b.Door.At + Compass.Flat(b.Door.Facing) * 0.5f, Plan.Sill), b.Door.Facing, new() { ["kind"] = b.Id == "lift_house" ? "main" : "service" });
        if (plan.Buildings.FirstOrDefault(b => b.Id == "lift_house")?.Door is { } arrival) Mark("spawn.player", "start", Geo.Flat(arrival.At + Compass.Flat(arrival.Facing) * 3, 0), arrival.Facing + 2 & 3, []);
        foreach (var w in plan.Ways.Where(w => w.HasLeaves))
        {
            var door = new JsonObject { ["width"] = Short(w.Width), ["height"] = Short(w.Height), ["opens"] = w.Heavy ? "turn" : "slide" };
            if (w.Circuit is { } c) door["locked_by"] = c;
            Mark("door", w.Id, Geo.Flat(w.At, w.Bottom), w.Facing, door, new() { ["state"] = w.State });
        }
        foreach (var w in plan.Ways.Where(w => w.Kind is WayKind.Open or WayKind.Vent)) foreach (var (r, end, other) in new[] { (w.A, "a", "b"), (w.B!, "b", "a") })
            Mark("passage", $"{w.Id}_{end}", Geo.Flat(w.Face(r), w.Bottom), w.Into(r), new() { ["pair"] = $"{w.Id}_{other}", ["kind"] = w.Kind == WayKind.Vent ? "tunnel" : "corridor", ["width"] = Short(w.Width), ["height"] = Short(w.Height) });
        // A lift with more than two stops has a link for each pair of neighbours, counted from the top.
        foreach (var group in f.Map.Links.GroupBy(l => l.Climb.Id)) foreach (var (l, i) in group.Select((l, i) => (l, i))) foreach (var (spot, end, other) in new[] { (l.Bottom, "bottom", "top"), (l.Top, "top", "bottom") })
        {
            string id = group.Count() == 1 ? group.Key : $"{group.Key}_{i + 1}";
            Mark("nav.link", $"{id}_{end}", f.Map.Point(spot), l.Climb.Facing, new() { ["to"] = $"{id}_{other}", ["kind"] = l.Climb.Lift ? "lift" : "ladder" });
        }
        return glb.Build();

        void Mark(string marker, string id, Vector3 at, int facing, JsonObject more, JsonObject? props = null, int? parent = null)
        {
            var noor = new JsonObject { ["v"] = 1, ["marker"] = marker, ["id"] = id };
            foreach (var (k, v) in more.ToList()) { more.Remove(k); noor[k] = v; }
            if (props is not null) noor["props"] = props;
            markers[marker] = markers.GetValueOrDefault(marker) + 1;
            glb.Node($"Marker_{string.Concat(marker.Split('.').Select(s => char.ToUpperInvariant(s[0]) + s[1..]))}_{id}", parent ?? marks, at: at, turn: Turn(facing), extras: new() { ["noor"] = noor });
        }
    }

    /// <summary>What only a sunken station marks: where one steps out of the boat, and the two ways into the station.</summary>
    private static void SunkenMarks(Plan plan, Action<string, string, Vector3, int, JsonObject, JsonObject?, int?> mark)
    {
        var sea = plan.Sea!;
        var (at, facing) = Sea.Arrival(plan);
        mark("spawn.player", "start", at, facing, [], null, null);
        foreach (var (id, room, kind) in new[] { ("dock_entrance", sea.Dock.Room, "main"), ("escape_entrance", sea.Escape, "service") })
            if (plan.WaysOf(room).FirstOrDefault(w => w.B is null && w.Kind == WayKind.Entrance) is { } w) mark("entrance", id, Geo.Flat(w.Face(room), w.Bottom), w.Facing, new() { ["kind"] = kind }, null, null);
            else mark("entrance", id, Geo.Flat(sea.Dock.Opening.Middle, room.Floor), sea.Dock.Facing, new() { ["kind"] = kind }, null, null);
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(Material, int), Lazy<byte[][]>> Painted = new();
    private static byte[][] Pictures(Material m, int size) => Painted.GetOrAdd((m, size), _ => new(() =>
    {
        var t = TextureSet.For(m, size)!;
        var png = new byte[3][];
        Parallel.For(0, 3, i => png[i] = (i switch { 0 => t.Color, 1 => t.Normal, _ => t.Orm }).ToPng());
        return png;
    })).Value;

    /// <summary>Triangles that share their corners, which physics engines like better.</summary>
    private static (Vertex[], int[]) Weld(Solid s)
    {
        var known = new Dictionary<Vector3, int>();
        var points = new List<Vertex>();
        var triangles = new List<int>();
        Span<int> t = stackalloc int[3];
        for (int i = 0; i < s.Points.Count; i += 3)
        {
            for (int k = 0; k < 3; k++)
            {
                var p = s.Points[i + k];
                if (!known.TryGetValue(p, out t[k])) { known[p] = t[k] = points.Count; points.Add(new(p, Vector3.UnitY, default, 0)); }
            }
            if (t[0] != t[1] && t[1] != t[2] && t[0] != t[2]) triangles.AddRange(t);
        }
        return ([.. points], [.. triangles]);
    }

    /// <summary>Turns the front of a node, +Z, to a way of the compass.</summary>
    private static Quaternion Turn(int facing)
    {
        const float half = 0.70710678f;
        return (facing & 3) switch { 0 => new(0, half, 0, half), 1 => Quaternion.Identity, 2 => new(0, -half, 0, half), _ => new(0, 1, 0, 0) };
    }

    private static JsonObject Noor(JsonObject with) { var o = new JsonObject { ["v"] = 1 }; foreach (var (k, v) in with.ToList()) { with.Remove(k); o[k] = v; } return new() { ["noor"] = o }; }
    private static JsonObject Moves(Move m) => new() { ["kind"] = m.Turns ? "turn" : "slide", ["axis"] = Numbers(m.Axis), ["max"] = Short(m.Max), ["rest"] = Short(m.Rest), ["works"] = m.Works };
    internal static JsonObject Prop(Place p) => new() { ["type"] = p.Type, ["size"] = Numbers(p.Size), ["mount"] = p.Mount, ["tags"] = Words(p.Tags), ["seed"] = p.Seed };

    // ---------------------------------------------------------------- the plan as data

    /// <summary>name.facility.json: everything a game needs to know that is no picture.</summary>
    private static JsonObject About(Facility f)
    {
        var (plan, r) = (f.Plan, f.Recipe);
        JsonArray List<T>(IEnumerable<T> items, Func<T, JsonNode?> of) => new([.. items.Select(of)]);
        return new()
        {
            ["format"] = "badfacility/1",
            ["purpose"] = r.Purpose, ["parts"] = r.Parts, ["style"] = r.Style, ["condition"] = r.Condition,
            ["floors"] = new JsonArray([0, .. Enumerable.Range(1, plan.Lowest).Select(l => (JsonNode)Short(plan.FloorBelow - (l - 1) * Planner.Storey))]),
            ["ground"] = new JsonObject
            {
                ["level"] = List(plan.Ground.Level, g => new JsonObject { ["outline"] = Outline(g.Outline), ["height"] = Short(g.Height), ["soft"] = Short(g.Soft) }),
                ["holes"] = List(plan.Ground.Holes, h => new JsonObject { ["outline"] = Outline(h.Outline), ["slack"] = Short(h.Slack) }),
                ["clear"] = List(plan.Ground.Clear, a => Outline(a)),
            },
            ["rooms"] = List(plan.Rooms, o => new JsonObject
            {
                ["id"] = o.Id, ["index"] = o.Index, ["job"] = o.Job, ["kind"] = o.Kind.ToString().ToLowerInvariant(), ["department"] = o.Department, ["floor"] = o.Level, ["storeys"] = o.Span, ["node"] = o.Node,
                ["min"] = Numbers(new(o.Bounds.Metres.X0, o.Floor, o.Bounds.Metres.Z0)), ["max"] = Numbers(new(o.Bounds.Metres.X1, o.Ceiling, o.Bounds.Metres.Z1)),
                ["outline"] = List(o.Edges, e => Pair(e.From)), ["roles"] = Words(o.Roles), ["sees"] = List(o.Sees, i => plan.Rooms[i].Id),
            }),
            ["ways"] = new JsonArray([.. plan.Ways.Select(w =>
            {
                var o = new JsonObject
                {
                    ["id"] = w.Id, ["index"] = w.Index, ["kind"] = w.Kind.ToString().ToLowerInvariant(), ["between"] = new JsonArray(w.A.Id, w.B?.Id), ["at"] = Numbers(Geo.Flat(w.At, w.Bottom)), ["facing"] = Numbers(Compass.Vector(w.Facing)),
                    ["width"] = Short(w.Width), ["height"] = Short(w.Height), ["state"] = w.State,
                };
                if (w.Circuit is { } c) o["circuit"] = c;
                if (w.Release is { } from) o["opensByHandFrom"] = from.Id;
                if (w.HasLeaves) o["nodes"] = Words(f.Parts.Where(p => p.Move?.Works == w.Id).Select(p => p.Name));
                return (JsonNode)o;
            }), .. plan.Climbs.Select(c =>
            {
                var o = new JsonObject { ["id"] = c.Id, ["kind"] = c.Lift ? "lift" : "ladder", ["bottom"] = Numbers(c.Bottom), ["top"] = Numbers(c.Top), ["facing"] = Numbers(Compass.Vector(c.Facing)) };
                if (c.Lift) { o["stops"] = List(c.Stops, s => Short(s.Height)); o["rooms"] = Words(c.Stops.Select(s => s.Room.Id)); o["speed"] = c.Speed; o["node"] = c.Id + "_car"; }
                if (c.Circuit is { } s) o["circuit"] = s;
                return (JsonNode)o;
            })]),
            ["circuits"] = List(plan.Circuits, c => new JsonObject { ["id"] = c.Id, ["source"] = c.Source, ["on"] = c.OnAtStart, ["feeds"] = Words(c.Feeds) }),
            ["controls"] = List(plan.Controls, c => new JsonObject { ["id"] = c.Id, ["kind"] = c.Kind, ["works"] = c.Works, ["at"] = Numbers(c.At), ["facing"] = Numbers(Compass.Vector(c.Facing)) }),
            ["lamps"] = Lamps(f),
            ["signs"] = List(plan.Signs, s => new JsonObject { ["below"] = s.Below, ["above"] = s.Above, ["kind"] = s.Kind }),
            ["buildings"] = List(plan.Buildings, b => new JsonObject { ["id"] = b.Id, ["outline"] = Outline(b.Outer), ["roof"] = Short(b.Roof), ["door"] = b.Door.Id }),
            ["fixtures"] = List(plan.Fixtures, x => new JsonObject { ["id"] = x.Id, ["kind"] = x.Kind, ["room"] = x.Room.Id, ["outline"] = Outline(x.Foot), ["bottom"] = Short(x.Room.Floor + x.Above), ["height"] = Short(x.Height) }),
            ["places"] = List(plan.Places, p => new JsonObject { ["id"] = p.Id, ["room"] = p.Room.Id, ["at"] = Numbers(p.At), ["way"] = Numbers(Compass.Vector(p.Facing)), ["prop"] = Prop(p) }),
            ["walk"] = Walk(f),
            ["proof"] = List(f.Checks, c => new JsonObject { ["id"] = c.Id, ["rule"] = c.Rule, ["passed"] = c.Passed, ["detail"] = c.Detail }),
        };
    }

    internal static JsonArray Lamps(Facility f) => new([.. f.Lamps.Select(l => (JsonNode)new JsonObject { ["id"] = l.Id, ["room"] = l.Room?.Id, ["node"] = f.Parts.First(p => p.Lamp == l).Name, ["at"] = Numbers(l.At), ["state"] = l.State, ["circuit"] = l.Circuit, ["color"] = l.Color, ["candela"] = l.Candela, ["range"] = l.Range })]);

    internal static JsonObject Walk(Facility f) => new()
    {
        ["file"] = f.Recipe.FileName + ".walk.bin", ["square"] = Compass.Square,
        ["levels"] = Words(f.Map.Levels.Select(l => l.Name)),
        ["bodies"] = new JsonArray([.. f.Recipe.Enemies.Prepend(f.Recipe.Person).Select(b => (JsonNode)new JsonObject { ["name"] = b.Name, ["width"] = Short(b.Width), ["height"] = Short(b.Height), ["crouched"] = Short(b.Crouched) })]),
    };

    // ---------------------------------------------------------------- the manifest

    private static JsonObject Manifest(Facility f, List<(string Name, byte[] Bytes)> files, SortedDictionary<string, int> markers)
    {
        var r = f.Recipe;
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (var part in f.Parts) foreach (var s in part.Levels[0].Shapes.Values) foreach (var v in s.Vertices) { min = Vector3.Min(min, v.Position + part.At); max = Vector3.Max(max, v.Position + part.At); }
        string Role(string file) => file.Contains(".lod") ? "lod" : file.EndsWith(".glb") ? "model" : file.EndsWith(".recipe.json") ? "recipe" : "other";
        var list = new JsonArray();
        foreach (var (name, bytes) in files)
        {
            var o = new JsonObject { ["path"] = name, ["role"] = Role(name) };
            if (Role(name) == "lod") o["lod"] = name[^5] - '0';
            o["sha256"] = Hash(bytes);
            list.Add(o);
        }
        var recipe = files.First(x => Role(x.Name) == "recipe");
        return new()
        {
            ["noor_interchange"] = "0.4",
            ["id"] = Id(recipe.Bytes).ToString(),
            ["name"] = r.FileName, ["kind"] = "level",
            // Another processor may round a last digit differently, and nobody has compared two yet.
            ["generator"] = new JsonObject { ["tool"] = "BadFacility", ["version"] = Recipe.ToolVersion, ["determinism"] = "same_platform" },
            ["recipe"] = new JsonObject { ["file"] = recipe.Name, ["seed"] = r.Seed, ["sha256"] = Hash(recipe.Bytes) },
            ["created"] = Made,
            ["space"] = new JsonObject { ["up"] = "+Y", ["forward"] = "+Z", ["handedness"] = "right", ["units"] = "meters" },
            ["bounds"] = new JsonObject { ["min"] = Numbers(min), ["max"] = Numbers(max) },
            ["files"] = list,
            ["lods"] = new JsonArray([.. Enumerable.Range(0, 3).Select(l => (JsonNode)new JsonObject { ["level"] = l, ["triangles"] = f.Parts.Sum(p => p.Triangles(l)) })]),
            ["collision"] = "mesh",
            ["markers"] = new JsonObject(markers.Select(m => KeyValuePair.Create(m.Key, (JsonNode?)m.Value))),
            ["tags"] = Words([r.Sunken ? "underwater" : "underground", r.Purpose, r.Style, r.Condition]),
            ["validation"] = new JsonObject { ["gltf_validator"] = "not_run" },
            ["badfacility"] = With(new() { ["data"] = r.FileName + ".facility.json", ["walk"] = r.FileName + ".walk.bin", ["plan"] = r.FileName + ".plan.svg", ["rooms"] = f.Plan.Rooms.Count, ["storeys"] = f.Plan.Lowest, ["passed"] = f.Passed, ["nodeDistances"] = new JsonArray(16, 34) }, f.Hull is null ? null : new JsonArray(40, 100)),
        };
    }

    /// <summary>The outside of a sunken station is seen from much further away than a room, so its nodes change their level later.</summary>
    private static JsonObject With(JsonObject about, JsonArray? hull) { if (hull is not null) about["hullDistances"] = hull; return about; }

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>A UUID v5: always the same for the same recipe.</summary>
    private static Guid Id(byte[] key)
    {
        var hash = SHA1.HashData([.. Tool.ToByteArray(bigEndian: true), .. key]);
        hash[6] = (byte)(hash[6] & 0x0F | 0x50);
        hash[8] = (byte)(hash[8] & 0x3F | 0x80);
        return new(hash.AsSpan(0, 16), bigEndian: true);
    }

    internal static byte[] Text(JsonNode node) => Text(node.ToJsonString(Tidy) + "\n");
    internal static byte[] Text(string text) => Encoding.UTF8.GetBytes(text);
    internal static JsonArray Words(IEnumerable<string> words) => new([.. words.Select(w => (JsonNode)w)]);
    internal static JsonArray Outline(Area a) => new(new JsonArray(Short(a.X0), Short(a.Z0)), new JsonArray(Short(a.X1), Short(a.Z0)), new JsonArray(Short(a.X1), Short(a.Z1)), new JsonArray(Short(a.X0), Short(a.Z1)));
    internal static JsonArray Pair(Vector2 v) => new(Short(v.X), Short(v.Y));
    internal static JsonArray Numbers(Vector3 v) => new(Short(v.X), Short(v.Y), Short(v.Z));
    internal static decimal Short(float v) => Math.Round((decimal)v, 3);
}
