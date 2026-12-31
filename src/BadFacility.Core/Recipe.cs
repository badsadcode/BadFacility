using System.Text.Json;
using System.Text.Json.Serialization;

namespace BadFacility.Core;

/// <summary>What has to fit through what. Metres.</summary>
public sealed record Body(string Name, float Width, float Height, float Crouched = 0)
{
    /// <summary>The lowest this one gets.</summary>
    [JsonIgnore] public float Lowest => Crouched > 0 ? Crouched : Height;
}

/// <summary>
/// The order for one place. Everything has a default. The same recipe always gives the same files.
/// The names are those of section 3 of docs/design.md; values that are planned but not built yet are refused with a message.
/// </summary>
public sealed record Recipe
{
    public const string ToolVersion = "0.2.0";

    public string Name { get; init; } = "";
    public string Version { get; init; } = ToolVersion;
    public ulong Seed { get; init; } = 1;
    public string Purpose { get; init; } = "laboratory";
    public string Parts { get; init; } = "underground";
    public string Size { get; init; } = "small";
    /// <summary>Floor area above ground compared with below. Kept for the surface half; nothing reads it yet.</summary>
    public float Share { get; init; } = 0.15f;
    /// <summary>How many storeys below ground, 1 to 3. The small station is the first; below it lie the big halls and warehouses.</summary>
    public int Depth { get; init; } = 2;
    /// <summary>How deep the first floor lies, in metres. A hall 9 m high needs at least 12.</summary>
    public float FloorDepth { get; init; } = 14;
    public string Style { get; init; } = "industrial";
    /// <summary>abandoned: only the emergency lamps burn. working: the generator runs, and somebody still sweeps the floor.</summary>
    public string Condition { get; init; } = "abandoned";
    /// <summary>The share of broken lamps, dirt and rubble, 0 to 1. In a working station a third of it is left.</summary>
    public float Damage { get; init; } = 0.4f;
    public string OwnerColor { get; init; } = "#C8641E";
    public string OwnerText { get; init; } = "STATION";
    /// <summary>How likely ways round are, beyond the one that every station has.</summary>
    public float Loops { get; init; } = 0.4f;
    /// <summary>How often rooms and corridors leave the right angle: octagons and diagonal stretches. At 0 nearly everything is square.</summary>
    public float Angles { get; init; } = 0.6f;
    public Body Person { get; init; } = new("person", 0.70f, 1.86f, 1.2f);
    public Body[] Enemies { get; init; } = [new("swarm", 1.95f, 1.3f), new("walker", 1.2f, 2.2f)];

    public static readonly string[] Conditions = ["abandoned", "working"];
    [JsonIgnore] public bool Works => Condition == "working";
    /// <summary>The damage one sees.</summary>
    [JsonIgnore] public float Wear => Works ? Damage * 0.33f : Damage;

    [JsonIgnore] public string FileName => new string([.. (Name.Trim() is { Length: > 0 } n ? n : $"station_{Seed}").ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_')]);

    /// <summary>Says what cannot be made. A setting that was silently ignored would be a lie in the file.</summary>
    public Recipe Check()
    {
        void Only(string setting, string value, string[] built, string planned)
        {
            if (built.Contains(value)) return;
            throw new ArgumentException(planned.Split(' ').Contains(value) ? $"{setting} '{value}' is planned, but not built yet. There is: {string.Join(", ", built)}." : $"There is no {setting} '{value}'. There is: {string.Join(", ", built)}.");
        }
        Only("purpose", Purpose, [.. Core.Purpose.All.Select(p => p.Id)], "mine_head data_centre prison storage black_site");
        Only("parts", Parts, ["underground"], "surface both");
        Only("size", Size, ["small"], "medium large");
        Only("condition", Condition, Conditions, "wrecked burnt overgrown");
        Core.Style.Get(Style);
        if (Depth is < 1 or > 3) throw new ArgumentException("depth goes from 1 to 3 storeys.");
        void Range(string setting, float value, float min, float max) { if (!(value >= min && value <= max)) throw new ArgumentException($"{setting} goes from {min} to {max}."); }
        Range("floorDepth", FloorDepth, 12, 15);
        Range("damage", Damage, 0, 1);
        Range("loops", Loops, 0, 1);
        Range("angles", Angles, 0, 1);
        Range("share", Share, 0.15f, 0.9f);
        // The openings have fixed sizes in this version, so nobody larger can be promised a way.
        Range("person.width", Person.Width, 0.3f, 0.8f);
        Range("person.height", Person.Height, 1, 2.2f);
        if (Person.Crouched > 0) Range("person.crouched", Person.Crouched, 0.5f, Person.Height);
        if (OwnerColor.Length != 7 || OwnerColor[0] != '#' || !OwnerColor.Skip(1).All(char.IsAsciiHexDigit)) throw new ArgumentException("ownerColor is written like #C8641E.");
        if (Enemies.Select(e => e.Name).Append(Person.Name).GroupBy(n => n).Any(g => g.Count() > 1)) throw new ArgumentException("Two bodies have the same name.");
        return this;
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true, NewLine = "\n",
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public string ToJson() => JsonSerializer.Serialize(this, Options) + "\n";
    public static Recipe FromJson(string json) => (JsonSerializer.Deserialize<Recipe>(json, Options) ?? throw new FormatException("There is no recipe in this file.")).Check();
}
