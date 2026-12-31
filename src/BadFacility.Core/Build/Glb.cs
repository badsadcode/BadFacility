using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;

namespace BadFacility.Core;

/// <summary>Puts together one binary glTF 2.0 file. Taken from BadCaves and extended with tangents, lamps and glowing materials.</summary>
internal sealed class Glb
{
    private const int Float = 5126, Byte = 5121, Short = 5123, Int = 5125, VertexData = 34962, IndexData = 34963;
    private readonly MemoryStream _data = new();
    private readonly JsonArray _nodes = [], _meshes = [], _materials = [], _textures = [], _images = [], _accessors = [], _views = [], _roots = [], _lights = [];
    private readonly SortedSet<string> _extensions = [];

    public int Texture(string name, byte[] png)
    {
        _images.Add(new JsonObject { ["name"] = name, ["mimeType"] = "image/png", ["bufferView"] = View(png, null) });
        _textures.Add(new JsonObject { ["sampler"] = 0, ["source"] = _images.Count - 1 });
        return _textures.Count - 1;
    }

    /// <param name="orm">Hollows in red, roughness in green, metal in blue.</param>
    /// <param name="holes">Whether one sees through where the picture is transparent.</param>
    public int Material(string name, int color, int normal, int orm, bool holes)
    {
        JsonObject Texture(int i) => new() { ["index"] = i };
        var m = new JsonObject
        {
            ["name"] = name,
            ["pbrMetallicRoughness"] = new JsonObject { ["baseColorTexture"] = Texture(color), ["metallicRoughnessTexture"] = Texture(orm) },
            ["normalTexture"] = Texture(normal), ["occlusionTexture"] = Texture(orm),
        };
        if (holes) { m["alphaMode"] = "MASK"; m["alphaCutoff"] = 0.5f; }
        _materials.Add(m);
        return _materials.Count - 1;
    }

    public int GlassMaterial(string name)
    {
        _materials.Add(new JsonObject { ["name"] = name, ["alphaMode"] = "BLEND", ["pbrMetallicRoughness"] = new JsonObject { ["baseColorFactor"] = new JsonArray(0.55f, 0.65f, 0.68f, 0.22f), ["metallicFactor"] = 0, ["roughnessFactor"] = 0.08f } });
        return _materials.Count - 1;
    }

    /// <summary>Something that shines in one colour, linear.</summary>
    public int GlowMaterial(string name, Vector3 color, float strength)
    {
        const string extension = "KHR_materials_emissive_strength";
        _extensions.Add(extension);
        _materials.Add(new JsonObject
        {
            ["name"] = name, ["pbrMetallicRoughness"] = new JsonObject { ["metallicFactor"] = 0, ["roughnessFactor"] = 0.5f }, ["emissiveFactor"] = Numbers(color),
            ["extensions"] = new JsonObject { [extension] = new JsonObject { ["emissiveStrength"] = strength } },
        });
        return _materials.Count - 1;
    }

    /// <summary>A lamp that shines to all sides. Attach it to a node.</summary>
    public int Light(string name, Vector3 color, float candela, float range)
    {
        _extensions.Add("KHR_lights_punctual");
        _lights.Add(new JsonObject { ["name"] = name, ["type"] = "point", ["color"] = Numbers(color), ["intensity"] = candela, ["range"] = range });
        return _lights.Count - 1;
    }

    public int Mesh(string name, params (Vertex[] Vertices, int[] Indices, int? Material)[] parts)
    {
        _meshes.Add(new JsonObject { ["name"] = name, ["primitives"] = new JsonArray([.. parts.Select(p => Part(p.Vertices, p.Indices, p.Material))]) });
        return _meshes.Count - 1;
    }

    private JsonNode Part(Vertex[] vertices, int[] indices, int? material)
    {
        int n = vertices.Length;
        int position = Accessor<Vector3>([.. vertices.Select(v => v.Position)], Float, n, "VEC3", VertexData);
        _accessors[position]!["min"] = Numbers(vertices.Select(v => v.Position).Aggregate(Vector3.Min));
        _accessors[position]!["max"] = Numbers(vertices.Select(v => v.Position).Aggregate(Vector3.Max));
        var attributes = new JsonObject { ["POSITION"] = position };
        if (material is not null)
        {
            attributes["NORMAL"] = Accessor<Vector3>([.. vertices.Select(v => v.Normal)], Float, n, "VEC3", VertexData);
            // Only materials with textures need to know which way the picture lies.
            bool pictures = _materials[material.Value]!["normalTexture"] is not null;
            if (pictures) attributes["TANGENT"] = Accessor<Vector4>(Tangents(vertices, indices), Float, n, "VEC4", VertexData);
            if (pictures) attributes["TEXCOORD_0"] = Accessor<Vector2>([.. vertices.Select(v => v.Uv)], Float, n, "VEC2", VertexData);
            attributes["COLOR_0"] = Accessor<uint>([.. vertices.Select(v => v.Color)], Byte, n, "VEC4", VertexData);
            _accessors[^1]!["normalized"] = true;
        }
        int index = n <= ushort.MaxValue ? Accessor<ushort>([.. indices.Select(i => (ushort)i)], Short, indices.Length, "SCALAR", IndexData) : Accessor<int>(indices, Int, indices.Length, "SCALAR", IndexData);
        var primitive = new JsonObject { ["attributes"] = attributes, ["indices"] = index };
        if (material is { } m) primitive["material"] = m;
        return primitive;
    }

    /// <summary>For each point the way in which the picture runs to the right, and in W which way is up.</summary>
    private static Vector4[] Tangents(Vertex[] vertices, int[] indices)
    {
        var right = new Vector3[vertices.Length];
        var up = new Vector3[vertices.Length];
        for (int i = 0; i < indices.Length; i += 3)
        {
            var (a, b, c) = (vertices[indices[i]], vertices[indices[i + 1]], vertices[indices[i + 2]]);
            Vector3 p = b.Position - a.Position, q = c.Position - a.Position;
            Vector2 s = b.Uv - a.Uv, t = c.Uv - a.Uv;
            float d = s.X * t.Y - s.Y * t.X;
            if (MathF.Abs(d) < 1e-12f) continue;
            // V runs down the picture.
            Vector3 u = (p * t.Y - q * s.Y) / d, v = (p * t.X - q * s.X) / d;
            for (int k = 0; k < 3; k++) { right[indices[i + k]] += u; up[indices[i + k]] += v; }
        }
        return [.. vertices.Select((v, i) =>
        {
            var n = v.Normal;
            var t = right[i] - n * Vector3.Dot(n, right[i]);
            if (t.LengthSquared() < 1e-10f) t = Vector3.Cross(MathF.Abs(n.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX, n);
            t = Geo.Normal(t);
            return new Vector4(t, Vector3.Dot(Vector3.Cross(n, t), up[i]) < 0 ? -1 : 1);
        })];
    }

    public int Node(string name, int? parent, int? mesh = null, Vector3 at = default, Quaternion? turn = null, JsonObject? extras = null, int? light = null)
    {
        var node = new JsonObject { ["name"] = name };
        if (mesh is { } m) node["mesh"] = m;
        if (at != default) node["translation"] = Numbers(at);
        if (turn is { } q && q != Quaternion.Identity) node["rotation"] = new JsonArray(q.X, q.Y, q.Z, q.W);
        if (extras is not null) node["extras"] = extras;
        if (light is { } l) node["extensions"] = new JsonObject { ["KHR_lights_punctual"] = new JsonObject { ["light"] = l } };
        _nodes.Add(node);
        int id = _nodes.Count - 1;
        if (parent is not { } p) { _roots.Add(id); return id; }
        if (_nodes[p]!["children"] is not JsonArray children) _nodes[p]!["children"] = children = [];
        children.Add(id);
        return id;
    }

    public byte[] Build()
    {
        Pad(_data, 0);
        var root = new JsonObject { ["asset"] = new JsonObject { ["version"] = "2.0", ["generator"] = "BadFacility " + Recipe.ToolVersion }, ["scene"] = 0, ["scenes"] = new JsonArray(new JsonObject { ["nodes"] = _roots }) };
        foreach (var (name, list) in new[] { ("nodes", _nodes), ("meshes", _meshes), ("materials", _materials), ("textures", _textures), ("images", _images), ("accessors", _accessors), ("bufferViews", _views) })
            if (list.Count > 0) root[name] = list;
        // Smooth from near and far, repeating in both directions.
        if (_textures.Count > 0) root["samplers"] = new JsonArray(new JsonObject { ["magFilter"] = 9729, ["minFilter"] = 9987, ["wrapS"] = 10497, ["wrapT"] = 10497 });
        if (_lights.Count > 0) root["extensions"] = new JsonObject { ["KHR_lights_punctual"] = new JsonObject { ["lights"] = _lights } };
        if (_extensions.Count > 0) root["extensionsUsed"] = new JsonArray([.. _extensions.Select(e => (JsonNode)e)]);
        root["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = _data.Length });

        using var json = new MemoryStream();
        json.Write(Encoding.UTF8.GetBytes(root.ToJsonString()));
        Pad(json, (byte)' ');
        using var file = new MemoryStream();
        Words(0x46546C67, 2, (uint)(28 + json.Length + _data.Length), (uint)json.Length, 0x4E4F534A);
        json.WriteTo(file);
        Words((uint)_data.Length, 0x004E4942);
        _data.WriteTo(file);
        return file.ToArray();

        void Words(params uint[] words)
        {
            var bytes = new byte[words.Length * 4];
            for (int i = 0; i < words.Length; i++) BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i * 4), words[i]);
            file.Write(bytes);
        }
    }

    private static JsonArray Numbers(Vector3 v) => new(v.X, v.Y, v.Z);

    private int Accessor<T>(T[] values, int component, int count, string type, int target) where T : unmanaged
    {
        _accessors.Add(new JsonObject { ["bufferView"] = View(MemoryMarshal.AsBytes<T>(values).ToArray(), target), ["componentType"] = component, ["count"] = count, ["type"] = type });
        return _accessors.Count - 1;
    }

    private int View(byte[] bytes, int? target)
    {
        Pad(_data, 0);
        var view = new JsonObject { ["buffer"] = 0, ["byteOffset"] = _data.Length, ["byteLength"] = bytes.Length };
        if (target is { } t) view["target"] = t;
        _data.Write(bytes);
        _views.Add(view);
        return _views.Count - 1;
    }

    private static void Pad(MemoryStream stream, byte with) { while (stream.Length % 4 != 0) stream.WriteByte(with); }
}
