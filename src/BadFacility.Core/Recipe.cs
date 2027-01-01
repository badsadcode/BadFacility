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
    public const string ToolVersion = "0.7";

    public string Name { get; init; } = "";
    public string Version { get; init; } = ToolVersion;
    public ulong Seed { get; init; } = 1;
    public string Purpose { get; init; } = "laboratory";
    public string Parts { get; init; } = "underground";
    /// <summary>
    /// Where it stands. underground: in the ground, reached by lift. sunken: a complex of concrete buildings on the sea bed, reached by
    /// submarine. Only its inside is built so far. It reads Seed, Purpose, Size, Depth, Loops, Damage, Condition,
    /// Style, the owner, the bodies, and the three settings below.
    /// </summary>
    public string Site { get; init; } = "underground";
    public static readonly string[] Sites = ["underground", "sunken"];
    /// <summary>Only for a sunken station. pool: the boat comes up in a hole in the floor of the dock. collar: it lies outside at a hatch.</summary>
    public string Dock { get; init; } = "pool";
    public static readonly string[] Docks = ["pool", "collar"];
    /// <summary>Only for a sunken station: the size of the boat that docks. The pool is half a metre larger on each side.</summary>
    public Boat Boat { get; init; } = new(4, 12, 4);
    /// <summary>Only for a sunken station: the share of buildings that have water in them, 0 to 0.6.</summary>
    public float Water { get; init; } = 0.4f;
    public const int MostSunkenDepth = 3;
    /// <summary>How much there is on each storey: small, medium with about one and a half times the rooms, or large with about twice as many.</summary>
    public string Size { get; init; } = "small";
    public static readonly string[] Sizes = ["small", "medium", "large"];
    /// <summary>Floor area above ground compared with below. Kept for the surface half; nothing reads it yet.</summary>
    public float Share { get; init; } = 0.15f;
    /// <summary>How many storeys below ground, 1 to 6. The small station is the first; below it lie the big halls and warehouses.</summary>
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
    /// <summary>
    /// Whether the round hall is an atrium: open through up to four storeys, with balconies and bridges. none, sometimes, or always, as far as
    /// there are two storeys. sometimes leaves it to the seed.
    /// </summary>
    public string Atrium { get; init; } = "sometimes";
    public static readonly string[] Atriums = ["none", "sometimes", "always"];
    /// <summary>The floor of the room with the prize, whose door waits for the generator: first, deepest, or any, which leaves it to the seed.</summary>
    public string PrizeFloor { get; init; } = "first";
    public static readonly string[] PrizeFloors = ["first", "deepest", "any"];
    /// <summary>At least so many metres on foot from the generator to the prize, by the shortest way. Rides and ladders do not count. 0 asks for nothing.</summary>
    public float PrizeWalk { get; init; }
    public const float LongestPrizeWalk = 150;
    /// <summary>The longest walk worth asking for on each floor, as surveys found it. Beyond it most seeds search for up to a minute and find nothing.</summary>
    public static float LongestWalkOn(int floor) => floor switch { 1 => 40, 2 => 90, 3 => 120, _ => LongestPrizeWalk };
    /// <summary>Rooms that stay where they are and as they are, whatever the seed says about the rest.</summary>
    public RoomLock[] Locks { get; init; } = [];
    /// <summary>Doors and corridors that stay because all their rooms are locked.</summary>
    public KeptWays[] Ways { get; init; } = [];
    public Body Person { get; init; } = new("person", 0.70f, 1.86f, 1.2f);
    public Body[] Enemies { get; init; } = [new("swarm", 1.95f, 1.3f), new("walker", 1.2f, 2.2f)];

    public static readonly string[] Conditions = ["abandoned", "working"];
    public const int MostDepth = 6;
    [JsonIgnore] public bool Sunken => Site == "sunken";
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
        Only("site", Site, Sites, "");
        Only("dock", Dock, Docks, "");
        Only("size", Size, Sizes, "");
        Only("atrium", Atrium, Atriums, "");
        Only("prizeFloor", PrizeFloor, PrizeFloors, "");
        Only("condition", Condition, Conditions, "wrecked burnt overgrown");
        Core.Style.Get(Style);
        if (Depth is < 1 or > MostDepth) throw new ArgumentException($"depth goes from 1 to {MostDepth} storeys.");
        void Range(string setting, float value, float min, float max) { if (!(value >= min && value <= max)) throw new ArgumentException($"{setting} goes from {min} to {max}."); }
        Range("floorDepth", FloorDepth, 12, 15);
        Range("damage", Damage, 0, 1);
        Range("loops", Loops, 0, 1);
        Range("angles", Angles, 0, 1);
        Range("prizeWalk", PrizeWalk, 0, LongestPrizeWalk);
        Range("share", Share, 0.15f, 0.9f);
        Range("water", Water, 0, 0.6f);
        Range("boat.width", Boat.Width, 2, 8);
        Range("boat.length", Boat.Length, 4, 24);
        Range("boat.height", Boat.Height, 1.5f, 8);
        if (Sunken) CheckSunken();
        int floor = PrizeFloor == "first" ? 1 : Depth;
        if (PrizeWalk > LongestWalkOn(floor)) throw new ArgumentException($"On floor {floor} the prize can be at most {LongestWalkOn(floor):0} m from the generator. For {PrizeWalk:0} m it has to lie deeper.");
        // The openings have fixed sizes in this version, so nobody larger can be promised a way.
        Range("person.width", Person.Width, 0.3f, 0.8f);
        Range("person.height", Person.Height, 1, 2.2f);
        if (Person.Crouched > 0) Range("person.crouched", Person.Crouched, 0.5f, Person.Height);
        if (OwnerColor.Length != 7 || OwnerColor[0] != '#' || !OwnerColor.Skip(1).All(char.IsAsciiHexDigit)) throw new ArgumentException("ownerColor is written like #C8641E.");
        CheckLocks();
        if (Enemies.Select(e => e.Name).Append(Person.Name).GroupBy(n => n).Any(g => g.Count() > 1)) throw new ArgumentException("Two bodies have the same name.");
        return this;
    }

    /// <summary>What belongs to the ground cannot be asked of a station on the sea bed.</summary>
    private void CheckSunken()
    {
        if (Depth > MostSunkenDepth) throw new ArgumentException($"A sunken station has 1 to {MostSunkenDepth} floors.");
        if (Depth == 1 && Size == "small") throw new ArgumentException("A small sunken station needs at least 2 floors to have enough rooms.");
        if (Locks.Length > 0 || Ways.Length > 0) throw new ArgumentException("Rooms of a sunken station cannot be locked yet.");
        if (PrizeFloor != "first" || PrizeWalk > 0) throw new ArgumentException("In a sunken station the prize lies in the building that is pumped out last. prizeFloor and prizeWalk do not apply.");
        if (Atrium == "always") throw new ArgumentException("A sunken station has a great hall, but no atrium.");
    }

    private void CheckLocks()
    {
        if (Ways.FirstOrDefault(w => !w.Rooms.All(id => Locks.Any(l => l.Room == id))) is { } loose) throw new ArgumentException($"A way between {string.Join(", ", loose.Rooms)} can only be kept while all of them are locked.");
        foreach (var w in Ways) w.Check();
        if (Locks.Length == 0) return;
        var purpose = Core.Purpose.Get(Purpose);
        var rooms = purpose.Lockable(this).ToDictionary(r => r.Id);
        // An atrium takes more storeys than a plain round hall, and its lock says how many.
        foreach (var l in Locks.Where(l => l.Storeys > 0 && rooms.ContainsKey(l.Room)))
        {
            var room = rooms[l.Room];
            if (room.Job != purpose.Round.Job || l.Storeys is < 2 or > Planner.MostAtrium || l.Storeys > room.Level) throw new ArgumentException($"The lock of '{l.Room}' cannot go through {l.Storeys} storeys.");
            rooms[l.Room] = room with { Span = l.Storeys };
        }
        foreach (var l in Locks)
        {
            if (!rooms.ContainsKey(l.Room)) throw new ArgumentException($"There is no room '{l.Room}' to lock in this kind of station. Shafts, stairs, corridors and vents cannot be locked.");
            l.Check();
        }
        if (Locks.GroupBy(l => l.Room).FirstOrDefault(g => g.Count() > 1) is { } twice) throw new ArgumentException($"'{twice.Key}' is locked twice.");
        bool Has(string id) => Locks.Any(l => l.Room == id);
        if (Has("control_room") && !Has("generator_hall")) throw new ArgumentException("control_room can only be locked together with generator_hall, because its window looks into it.");
        if (Locks.Count(l => rooms[l.Room].Job == purpose.Round.Job) > 1) throw new ArgumentException("There is only one round hall, so only one can be locked.");
        if (Locks.Count(l => rooms[l.Room].Job == purpose.Prize.Job) > 1) throw new ArgumentException("There is only one room with the prize, so only one can be locked.");
        foreach (var a in Locks) foreach (var b in Locks)
        {
            if (string.CompareOrdinal(a.Room, b.Room) >= 0 || !a.Bounds.Grow(1).Touches(b.Bounds)) continue;
            var (p, q) = (rooms[a.Room], rooms[b.Room]);
            if (p.Level > q.Level - q.Span && q.Level > p.Level - p.Span) throw new ArgumentException($"The locked rooms '{a.Room}' and '{b.Room}' are in each other's way.");
        }
    }

    /// <summary>Locks a room of the station that this recipe gives. That station stays as it is; the lock counts from the next change on.</summary>
    public Recipe Lock(Plan plan, string id)
    {
        // The window of the control room looks into the hall, so one cannot stay without the other.
        var recipe = id == "control_room" ? Lock(plan, "generator_hall") : this;
        int at = Array.FindIndex(recipe.Locks, l => l.Room == id);
        if (at < 0) recipe = recipe with { Locks = [.. recipe.Locks, RoomLock.Of(plan.Room(id)) with { State = LockState.New }] };
        else if (recipe.Locks[at].State == LockState.Released) recipe = recipe.With(at, LockState.Held);
        else return recipe;
        // What joins it to the others that are locked stays too.
        var ways = recipe.Ways.ToList();
        foreach (var w in KeptWays.In(plan, recipe.Keeps))
        {
            int known = ways.FindIndex(k => k.Mark == w.Mark);
            if (known < 0) ways.Add(w with { State = LockState.New });
            else if (ways[known].State == LockState.Released) ways[known] = ways[known] with { State = LockState.Held };
        }
        return recipe with { Ways = [.. ways] };
    }

    /// <summary>Unlocks a room. This too leaves the station as it is until the next change.</summary>
    public Recipe Unlock(string id)
    {
        var recipe = id == "generator_hall" ? Unlock("control_room") : this;
        int at = Array.FindIndex(recipe.Locks, l => l.Room == id);
        if (at < 0) return recipe;
        recipe = recipe with { Ways = [.. recipe.Ways.Where(w => w.State != LockState.New || !w.Rooms.Contains(id)).Select(w => w.Rooms.Contains(id) ? w with { State = LockState.Released } : w)] };
        return recipe.Locks[at].State == LockState.New ? recipe with { Locks = [.. recipe.Locks.Where(l => l.Room != id)] } : recipe.With(at, LockState.Released);
    }

    private Recipe With(int at, LockState state) => this with { Locks = [.. Locks.Select((l, i) => i == at ? l with { State = state } : l)] };

    /// <summary>Whether a room stays when something changes.</summary>
    public bool Keeps(string id) => Locks.Any(l => l.Room == id && l.State != LockState.Released);

    /// <summary>
    /// To be called after every change by hand. If the walls move anyway, locks that were waiting begin to count, those that were released
    /// go, and so do those whose room does not exist with the new settings.
    /// </summary>
    public Recipe After(Recipe before)
    {
        bool moved = (Seed, Site, Purpose, Size, Depth, Angles, Loops, Atrium, PrizeFloor, PrizeWalk) != (before.Seed, before.Site, before.Purpose, before.Size, before.Depth, before.Angles, before.Loops, before.Atrium, before.PrizeFloor, before.PrizeWalk);
        if (!moved || Locks.Length == 0) return this;
        var rooms = Core.Purpose.All.FirstOrDefault(p => p.Id == Purpose)?.Lockable(this).Select(r => r.Id).ToHashSet() ?? [];
        rooms.IntersectWith(Locks.Where(l => l.State != LockState.Released).Select(l => l.Room));
        return this with
        {
            Locks = [.. Locks.Where(l => rooms.Contains(l.Room)).Select(l => l with { State = LockState.Held })],
            Ways = [.. Ways.Where(w => w.State != LockState.Released && w.Rooms.All(rooms.Contains)).Select(w => w with { State = LockState.Held })],
        };
    }

    /// <summary>Whether another recipe gives the same place, apart from its name and from locks that do not count yet.</summary>
    public bool SamePlace(Recipe other)
    {
        static IEnumerable<RoomLock> Rooms(Recipe r) => r.Locks.Where(l => l.State != LockState.New).Select(l => l with { State = LockState.Held });
        static IEnumerable<KeptWays> Between(Recipe r) => r.Ways.Where(w => w.State != LockState.New).Select(w => w with { State = LockState.Held });
        return this with { Name = "", Locks = other.Locks, Ways = other.Ways } == other with { Name = "" } && Rooms(this).SequenceEqual(Rooms(other)) && Between(this).SequenceEqual(Between(other));
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true, NewLine = "\n",
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    public string ToJson() => JsonSerializer.Serialize(this, Options) + "\n";
    public static Recipe FromJson(string json) => (JsonSerializer.Deserialize<Recipe>(json, Options) ?? throw new FormatException("There is no recipe in this file.")).Check();
}
