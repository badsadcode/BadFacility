using System.Globalization;
using BadFacility.Cli;
using BadFacility.Core;
using BadFacility.Rendering;

// One number format everywhere, whatever language Windows speaks.
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
try { return Commands.Run(args); }
catch (Exception e) when (e is ArgumentException or FormatException or IOException or UnauthorizedAccessException or NoLayoutException or System.Text.Json.JsonException)
{
    Console.Error.WriteLine(e.Message);
    return 2;
}

internal static class Commands
{
    private const string Help = """
        BadFacility makes underground stations with what stands above them, and sunken ones from within.

          badfacility make    <recipe or seed> [out folder]   all files of one station
          badfacility plan    <recipe or seed> [file.svg]     only the floor plans, in a second
          badfacility check   <recipe or seed>                the proof, on the plan and on the finished mesh
          badfacility survey  <first seed> <last seed>        the proof for many seeds, and why any fail
          badfacility picture <recipe or seed> <file.png>     one picture
          badfacility help

        Settings that stand in for a recipe file, or change one:
          --site NAME         underground, sunken: a complex of concrete buildings on the sea bed. It has
                              no outside yet, so --look outside does not work for it
          --seed N            another station; rooms that the recipe locks stay
          --purpose NAME      laboratory, military, shelter, power_station
          --style NAME        industrial, bunker, clean
          --condition NAME    abandoned, working
          --size NAME         small, medium, large: rooms on each storey
          --depth 1..6        storeys below ground (2)
          --floor-depth 12..15  how deep the first one lies, in metres (14)
          --damage 0..1       dirt, rubble and broken lamps (0.4)
          --loops 0..1        ways round beyond the one that every station has (0.4)
          --angles 0..1       how often rooms and corridors leave the right angle (0.6)
          --atrium NAME       none, sometimes, always: a hall open through up to four storeys (sometimes)
          --prize-floor NAME  first, deepest, any: where the locked room with the prize lies (first)
          --prize-walk 0..150 at least so many metres on foot from the generator to the prize (0);
                              up to 40 on the first floor, 90 on the second, 120 on the third
          --color #C8641E     colour of the owner
          --text STATION      what stands on the lift house
          --name NAME         name of the files

        Only for sunken stations, which have 1 to 3 floors:
          --dock NAME         pool, collar: a hole in the floor for the boat, or a hatch in the wall (pool)
          --boat WxLxH        size of the boat in metres (4x12x4)
          --water 0..0.6      share of the buildings with water in them (0.4)

        For the survey:
          --lock N            lock N rooms of each station, plan the rest anew, and look at that one

        Pictures:
          --look cutaway|storeys|outside|inside   (cutaway)
          --storey N          which one is cut open (1)
          --cut M             how high above its floor (2.7)
          --room ID           stand in this room; the names are on the floor plan
          --eye X,Y,Z --at X,Y,Z   or stand here and look there; needs --room
          --power             the generator runs
          --yaw A --pitch A   where to look from, in radians
          --pixels WxH        (1600x1000)
          --wire --clay --collision --no-props
        """;

    public static int Run(string[] args)
    {
        var words = new List<string>();
        var options = new Dictionary<string, string>();
        string[] flags = ["power", "wire", "clay", "collision", "no-props"];
        for (int i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) { words.Add(args[i]); continue; }
            string key = args[i][2..];
            options[key] = flags.Contains(key) ? "yes" : i + 1 < args.Length ? args[++i] : throw new ArgumentException($"--{key} needs a value.");
        }
        string[] known = [.. flags, "purpose", "style", "condition", "depth", "floor-depth", "damage", "loops", "angles", "atrium", "prize-floor", "prize-walk", "site", "dock", "boat", "water", "color", "text", "name", "look", "storey", "cut", "seed", "lock", "room", "yaw", "pitch", "pixels", "size", "lod", "eye", "at"];
        if (options.Keys.FirstOrDefault(k => !known.Contains(k)) is { } odd) throw new ArgumentException($"There is no --{odd}. Try: badfacility help");
        string Word(int i, string what) => i < words.Count ? words[i] : throw new ArgumentException($"Missing: {what}. Try: badfacility help");
        float Number(string key, float usual) => options.TryGetValue(key, out var v) ? float.TryParse(v, out float n) ? n : throw new ArgumentException($"--{key} needs a number.") : usual;

        Recipe Order(string word)
        {
            var r = ulong.TryParse(word, out ulong seed) ? new Recipe { Seed = seed } : Recipe.FromJson(File.ReadAllText(word));
            return (r with
            {
                Seed = !options.TryGetValue("seed", out var other) ? r.Seed : ulong.TryParse(other, out ulong s) ? s : throw new ArgumentException("--seed needs a whole number."),
                Depth = (int)Number("depth", r.Depth), FloorDepth = Number("floor-depth", r.FloorDepth), Damage = Number("damage", r.Damage), Loops = Number("loops", r.Loops), Angles = Number("angles", r.Angles),
                Size = options.GetValueOrDefault("size", r.Size), Atrium = options.GetValueOrDefault("atrium", r.Atrium), PrizeFloor = options.GetValueOrDefault("prize-floor", r.PrizeFloor), PrizeWalk = Number("prize-walk", r.PrizeWalk),
                Site = options.GetValueOrDefault("site", r.Site), Dock = options.GetValueOrDefault("dock", r.Dock), Water = Number("water", r.Water), Boat = options.TryGetValue("boat", out var boat) ? BoatOf(boat) : r.Boat,
                Purpose = options.GetValueOrDefault("purpose", r.Purpose), Style = options.GetValueOrDefault("style", r.Style), Condition = options.GetValueOrDefault("condition", r.Condition),
                OwnerColor = options.GetValueOrDefault("color", r.OwnerColor), OwnerText = options.GetValueOrDefault("text", r.OwnerText), Name = options.GetValueOrDefault("name", r.Name),
            }).After(r).Check();
        }

        switch (words.Count == 0 ? "help" : words[0])
        {
            case "help": Console.WriteLine(Help); return 0;
            case "make":
            {
                var recipe = Order(Word(1, "a recipe or a seed"));
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var f = Facility.Generate(recipe);
                double built = watch.Elapsed.TotalSeconds;
                if (!f.Passed) { Report(f.Checks); Console.Error.WriteLine("This place fails its proof and is not exported."); return 1; }
                var files = Exporter.Save(f, words.Count > 2 ? words[2] : "out");
                foreach (string file in files) Console.WriteLine($"{Path.GetFullPath(file)}  {new FileInfo(file).Length / 1024f:0} KB");
                Console.WriteLine($"made in {built:0.0} s, written in {watch.Elapsed.TotalSeconds - built:0.0} s");
                return 0;
            }
            case "plan":
            {
                var recipe = Order(Word(1, "a recipe or a seed"));
                var plan = Planner.Make(recipe);
                string file = words.Count > 2 ? words[2] : recipe.FileName + ".plan.svg";
                // For a sunken station the data too. With the model come more of them.
                if (recipe.Sunken)
                {
                    foreach (var (name, bytes) in SunkenData.Files(plan)) Write(name.EndsWith(".svg") ? file : Path.Combine(Path.GetDirectoryName(file) ?? "", name), bytes);
                    return Report(plan.Checks);
                }
                Write(file, System.Text.Encoding.UTF8.GetBytes(new PlanDrawing(plan).ToSvg()));
                return Report(plan.Checks);
            }
            case "check": return Report(Facility.Generate(Order(Word(1, "a recipe or a seed"))).Checks);
            case "survey": return Survey(ulong.Parse(Word(1, "the first seed")), ulong.Parse(Word(2, "the last seed")), Order, (int)Number("lock", 0));
            case "picture": return Picture(Order(Word(1, "a recipe or a seed")), Word(2, "a file"), options, Number);
            default: throw new ArgumentException($"There is no command '{words[0]}'. Try: badfacility help");
        }
    }

    private static Boat BoatOf(string text)
    {
        var size = text.Split('x').Select(t => float.TryParse(t, out float n) ? n : 0).ToArray();
        return size.Length == 3 ? new(size[0], size[1], size[2]) : throw new ArgumentException("--boat is written like 4x12x4: width, length and height.");
    }

    private static System.Numerics.Vector3 Point(string text)
    {
        var parts = text.Split(',').Select(float.Parse).ToArray();
        return parts.Length == 3 ? new(parts[0], parts[1], parts[2]) : throw new ArgumentException("A point is written like 1.5,-12,3.");
    }

    private static void Write(string file, byte[] bytes)
    {
        if (Path.GetDirectoryName(Path.GetFullPath(file)) is { } folder) Directory.CreateDirectory(folder);
        File.WriteAllBytes(file, bytes);
        Console.WriteLine($"{Path.GetFullPath(file)}  {bytes.Length / 1024f:0} KB");
    }

    private static int Report(IReadOnlyList<Check> checks)
    {
        foreach (var c in checks) Console.WriteLine($"{(c.Passed ? "ok  " : "FAIL")} {c.Rule}: {c.Detail}");
        return checks.All(c => c.Passed) ? 0 : 1;
    }

    private static int Survey(ulong first, ulong last, Func<string, Recipe> order, int locks)
    {
        if (last < first) throw new ArgumentException("The last seed comes before the first.");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var rejected = new SortedDictionary<string, int>();
        var shapes = new HashSet<string>();
        int bad = 0, all = 0, things = 0, kept = 0;
        double longest = 0;
        for (ulong seed = first; seed <= last; seed++)
        {
            all++;
            try
            {
                var recipe = order(seed.ToString());
                Plan? before = null;
                if (locks > 0) (recipe, before) = WithLocks(recipe, locks);
                double start = watch.Elapsed.TotalSeconds;
                var f = Facility.Generate(recipe);
                var (plan, checks) = (f.Plan, f.Checks);
                longest = Math.Max(longest, watch.Elapsed.TotalSeconds - start);
                if (before is not null) { var (n, of) = Kept(before, plan); (kept, things) = (kept + n, things + of); }
                foreach (var (why, n) in plan.Rejected) rejected[why] = rejected.GetValueOrDefault(why) + n;
                // Rooms, not props: two seeds with the same rooms at the same places would be the same station.
                shapes.Add(string.Join(' ', plan.Rooms.Select(r => $"{r.Id}{r.Bounds}")));
                if (checks.All(c => c.Passed)) continue;
                foreach (var c in checks.Where(c => !c.Passed)) Console.WriteLine($"seed {seed} FAILS {c.Id}: {c.Detail}");
            }
            catch (NoLayoutException e) { Console.WriteLine($"from seed {seed}: {e.Message}"); }
            bad++;
        }
        Console.WriteLine($"{all} seeds, {all - bad} pass, {bad} fail, {shapes.Count} different layouts, {watch.Elapsed.TotalSeconds / all:0.0} s each, the longest {longest:0.0} s");
        if (things > 0) Console.WriteLine($"{100f * kept / things:0.0} % of {things} things in locked rooms are still where they were");
        Console.WriteLine("Layouts that were thrown away on the way there:");
        foreach (var (why, n) in rejected.OrderByDescending(r => r.Value)) Console.WriteLine($"  {n,6}  {why}");
        return bad == 0 ? 0 : 1;
    }

    /// <summary>The recipe of a station with some of its rooms locked and another seed, and the plan they come from.</summary>
    private static (Recipe, Plan) WithLocks(Recipe recipe, int count)
    {
        var plan = Planner.Make(recipe);
        var rooms = Purpose.Get(recipe.Purpose).Lockable(recipe).Select(r => r.Id).Where(id => plan.Rooms.Any(r => r.Id == id)).ToList();
        Rng.For(recipe.Seed, "locks").Shuffle(rooms);
        var locked = rooms.Take(count).Aggregate(recipe, (r, id) => r.Lock(plan, id));
        return ((locked with { Seed = recipe.Seed + 1_000_000 }).After(locked).Check(), plan);
    }

    /// <summary>How many of the things in locked rooms did not move, and how many there were.</summary>
    private static (int, int) Kept(Plan before, Plan after)
    {
        HashSet<string> Things(Plan p) => [.. p.Fixtures.Where(f => after.Recipe.Keeps(f.Room.Id)).Select(f => $"{f.Room.Id} {f.Kind} {f.Foot}"), .. p.Places.Where(x => after.Recipe.Keeps(x.Room.Id)).Select(x => $"{x.Room.Id} {x.Type} {x.Foot}")];
        var (old, now) = (Things(before), Things(after));
        return (old.Count(now.Contains), old.Count);
    }

    private static int Picture(Recipe recipe, string file, Dictionary<string, string> options, Func<string, float, float> number)
    {
        var f = Facility.Generate(recipe);
        var size = options.GetValueOrDefault("pixels", "1600x1000").Split('x');
        if (size.Length != 2 || !int.TryParse(size[0], out int width) || !int.TryParse(size[1], out int height) || width is < 16 or > 8192 || height is < 16 or > 8192) throw new ArgumentException("--pixels is written like 1600x1000.");
        string wanted = options.ContainsKey("room") ? "inside" : options.GetValueOrDefault("look", "cutaway");
        if (!Enum.TryParse<Look>(wanted, true, out var look)) throw new ArgumentException("--look is cutaway, storeys, outside or inside.");
        if (recipe.Sunken && look == Look.Outside) throw new ArgumentException("A sunken station has no outside yet. --look is cutaway, storeys or inside.");
        View view;
        if (look == Look.Inside)
        {
            var visit = new Visit(f);
            visit.SetPower(options.ContainsKey("power") || recipe.Works);
            string id = options.GetValueOrDefault("room", "generator_hall");
            var room = f.Plan.Rooms.FirstOrDefault(r => r.Id == id) ?? throw new ArgumentException($"There is no room '{id}'. There is: {string.Join(", ", f.Plan.Rooms.Select(r => r.Id))}.");
            view = View.Stand(f, room, width, height, visit);
            if (options.TryGetValue("eye", out var eye)) view = view with { Eye = Point(eye), Target = Point(options.GetValueOrDefault("at", "0,-13,0")) };
        }
        else
        {
            int storey = Math.Clamp((int)number("storey", 1), 1, f.Plan.Lowest);
            view = View.Of(f, look, width, height, number("yaw", look == Look.Outside ? 0.8f : 0.5f), number("pitch", look == Look.Outside ? 0.3f : look == Look.Storeys ? 0.7f : 0.95f), storey) with { Cut = number("cut", 2.7f) };
        }
        view = view with { Mode = options.ContainsKey("wire") ? ViewMode.Wireframe : options.ContainsKey("clay") ? ViewMode.Clay : ViewMode.Shaded, Collision = options.ContainsKey("collision"), StandIns = !options.ContainsKey("no-props"), Level = (int)number("lod", -1) };
        using var camera = new Snapshot();
        var (picture, stats) = camera.Take(f, view);
        Write(file, picture.ToPng());
        Console.WriteLine($"{stats.Triangles} triangles in {stats.Parts} of {stats.AllParts} parts");
        return 0;
    }
}
