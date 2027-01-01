using System.Buffers.Binary;
using System.Numerics;

namespace BadFacility.Core;

/// <summary>One square of the walking map.</summary>
/// <param name="Y">The height of the floor here, in metres.</param>
/// <param name="Room">The number of the room, or -1 in the open.</param>
/// <param name="Way">The number of the opening this square lies in, or -1. If that is shut, one cannot stand here.</param>
/// <param name="Width">How wide the widest body is that has its middle here, up to 6 m.</param>
/// <param name="Head">How much room there is above the floor, up to 12 m.</param>
/// <param name="Crouch">Only the crouched person of the recipe fits.</param>
/// <param name="Open">To which neighbours one can go: bit 0 = +X, 1 = +Z, 2 = -X, 3 = -Z.</param>
public readonly record struct Square(float Y, int Room, int Way, float Width, float Head, bool Crouch, int Open);

public readonly record struct Spot(int Level, int X, int Z);

/// <summary>A way that is no step to the next square: a ladder or a lift. Both directions.</summary>
public sealed record Link(Climb Climb, Spot Bottom, Spot Top, float Width, float Height);

/// <summary>
/// Where one can walk, as squares of 0.5 m on several levels. It is measured on the finished collision mesh, not taken from the plan, so it
/// notices when the two differ. All doors count as open here; the squares inside them say which door it is.
/// </summary>
public sealed class WalkMap
{
    /// <summary>The least upward part of a normal that one can still walk on: 50 degrees.</summary>
    public const float Steepest = 0.6428f;
    private const float MostStep = 0.62f;

    public sealed record Level(string Name, float From, float To, int X0, int Z0, int Nx, int Nz)
    {
        public Square?[] Squares { get; } = new Square?[Nx * Nz];
        public Square? At(int x, int z) => x < X0 || z < Z0 || x >= X0 + Nx || z >= Z0 + Nz ? null : Squares[(z - Z0) * Nx + x - X0];
    }

    public List<Level> Levels { get; } = [];
    public List<Link> Links { get; } = [];
    public Soup Soup { get; } = new();
    private readonly Plan _plan;

    public WalkMap(Facility f)
    {
        _plan = f.Plan;
        var person = f.Recipe.Person;
        foreach (var part in f.Parts)
        {
            // Doors stand open, and the car of the lift waits at every stop.
            if (part.Move is { Turns: true } door) { float gone = OpenAt(door); Soup.Add(part.Solid, p => part.Placed(p, gone)); }
            else if (part.Move is { } m && m.Works == "lift_a") foreach (var stop in _plan.Lift.Stops) Soup.Add(part.Solid, part.At with { Y = stop.Height });
            // On the sea bed doors are narrower, and there it matters that a broken one stays as it hangs.
            else if (_plan.Sea is not null && part.Move is { } stuck && _plan.Ways.Any(w => w.Id == stuck.Works && w.State == "broken")) Soup.Add(part.Solid, part.At);
            else if (part.Move is { } move) Soup.Add(part.Solid, part.At + move.Axis * (move.Max - move.Rest));
            else Soup.Add(part.Solid, part.At);
        }
        if (_plan.Sea is null) Soup.Add(Facility.GroundOf(_plan));
        Facility.AddPlaces(_plan, Soup);
        if (_plan.Sea is null) Storeys(); else SunkenFloors();
        Measure(person);
    }

    /// <summary>How far something on a hinge stands open on the map. Hatches into the sea stay shut: nobody walks there.</summary>
    private float OpenAt(Move m) => _plan.Ways.FirstOrDefault(w => w.Id == m.Works)?.B is null ? 0 : m.Max;

    private void Storeys()
    {
        float below = _plan.FloorBelow, gallery = below + 2.6f;
        AddLevel("ground", -1, 2.5f, 0);
        AddLevel("floor_1", below - 0.3f, gallery, 1);
        AddLevel("floor_1_gallery", gallery, below + 6, 1);
        for (int l = 2; l <= _plan.Lowest; l++)
        {
            float floor = below - (l - 1) * Planner.Storey;
            AddLevel($"floor_{l}", floor - 0.3f, floor + 2.6f, l);
            // The stairs in between. Their upper end belongs to the storey above.
            AddLevel($"floor_{l}_stairs", floor + 2.6f, floor + Planner.Storey - 0.3f, l);
        }
    }

    /// <summary>On the sea bed floors lie closer together, so the lower flight of the stairs still belongs to the floor and the upper one to the level above it.</summary>
    private void SunkenFloors()
    {
        for (int l = 1; l <= _plan.Lowest; l++)
        {
            float floor = _plan.FloorOf(l);
            AddLevel($"floor_{l}", floor - 0.3f, floor + 1.9f, l);
            if (_plan.Rooms.Any(r => r.Level == l && r.Job == "stairwell")) AddLevel($"floor_{l}_stairs", floor + 1.9f, floor + Sea.FloorToFloor - 0.3f, l);
        }
    }

    private void Measure(Body person)
    {
        for (int l = 0; l < Levels.Count; l++)
        {
            var level = Levels[l];
            for (int z = level.Z0; z < level.Z0 + level.Nz; z++) for (int x = level.X0; x < level.X0 + level.Nx; x++)
            {
                float px = x * Compass.Square, pz = z * Compass.Square;
                foreach (var (y, up) in Soup.Heights(px, pz))
                {
                    if (up < Steepest || y < level.From || y >= level.To) continue;
                    var at = new Vector3(px, y, pz);
                    // Around a sunken station there is water. Nobody walks on its roofs or on the platform of the divers.
                    if (_plan.Sea is not null && RoomAt(at) < 0 && WayAt(at) < 0) continue;
                    // Whoever sees the back of a face above is inside something solid.
                    var (above, open) = Soup.Ray(at + Vector3.UnitY * 0.05f, Vector3.UnitY, 12);
                    if (!open) continue;
                    bool stands = Fits(at, up, person.Width, person.Height), crouches = !stands && person.Crouched > 0 && Fits(at, up, person.Width, person.Crouched);
                    if (!stands && !crouches) continue;
                    float width = 2 * Soup.Beside(at, 0.35f, 1.2f, 3), head = above + 0.05f;
                    level.Squares[(z - level.Z0) * level.Nx + x - level.X0] = new(y, RoomAt(at), WayAt(at), width, MathF.Min(head, 12), crouches, 0);
                }
            }
        }
        Join(person);
        foreach (var c in _plan.Climbs)
        {
            // A lift is a link from each stop to the next one below.
            if (c.Lift)
            {
                for (int i = 1; i < c.Stops.Length; i++)
                    if (Nearest(c.Top with { Y = c.Stops[i].Height }) is { } low && Nearest(c.Top with { Y = c.Stops[i - 1].Height }) is { } high) Links.Add(new(c, low, high, 2 * Builder.CarHalf - 0.3f, Builder.CarHeight));
                continue;
            }
            var way = Compass.Vector(c.Facing);
            if (Nearest(c.Bottom - way * 0.55f) is { } a && Nearest(c.Top + way * 0.8f) is { } b) Links.Add(new(c, a, b, 0.8f, 2.0f));
        }
    }

    private void AddLevel(string name, float from, float to, int floor)
    {
        var areas = _plan.Rooms.Where(r => r.Reaches(floor)).Select(r => r.Bounds);
        if (name.EndsWith("stairs")) areas = _plan.Rooms.Where(r => r.Level == floor && r.Job == "stairwell").Select(r => r.Bounds);
        if (floor == 0) areas = [.. _plan.Buildings.Select(b => { var a = b.Outer.Grow(3); return new Rect(Compass.SquareAt(a.X0), Compass.SquareAt(a.Z0), Compass.SquareAt(a.X1) + 1, Compass.SquareAt(a.Z1) + 1); })];
        if (name.EndsWith("gallery")) areas = [_plan.Room("generator_hall").Bounds];
        var list = areas.ToList();
        int x0 = list.Min(r => r.X0) - 1, z0 = list.Min(r => r.Z0) - 1;
        Levels.Add(new(name, from, to, x0, z0, list.Max(r => r.X1) + 1 - x0, list.Max(r => r.Z1) + 1 - z0));
    }

    /// <summary>Whether an upright capsule fits with its feet here. On a slope it touches the ground beside its middle, so it stands a little higher.</summary>
    private bool Fits(Vector3 at, float up, float width, float height)
    {
        float r = width / 2, lift = r * (1 / up - 1) + 0.02f;
        // At the foot of stairs the round body rests on two faces and stands a little higher than on either.
        foreach (float more in new[] { 0, 0.07f }) if (Soup.Closest(at + Vector3.UnitY * (r + lift + more), MathF.Max(height - 2 * r, 0.01f), r + 0.05f) >= r - 0.005f) return true;
        return false;
    }

    private int RoomAt(Vector3 p) => _plan.Rooms.Where(r => p.Y > r.Floor - 0.3f && p.Y < r.Ceiling && r.Holds(new(p.X, p.Z))).OrderByDescending(r => r.Floor).ThenBy(r => r.Kind == RoomKind.Shaft ? 0 : 1).FirstOrDefault()?.Index ?? _plan.Ways.Where(w => InWay(w, p)).Select(w => (int?)w.A.Index).FirstOrDefault() ?? -1;
    private int WayAt(Vector3 p) => _plan.Ways.FirstOrDefault(w => InWay(w, p))?.Index ?? -1;
    private static bool InWay(Way w, Vector3 p) => w.Walkable && p.Y > w.Bottom - 0.3f && p.Y < w.Top && Area.Before(w.At - Compass.Flat(w.Facing) * 0.26f, w.Facing, w.Width, 0.52f).Holds(new Vector2(p.X, p.Z));

    /// <summary>Finds out for each square to which of its four neighbours one can go.</summary>
    private void Join(Body person)
    {
        foreach (var level in Levels) for (int i = 0; i < level.Squares.Length; i++)
        {
            if (level.Squares[i] is not { } s) continue;
            int x = level.X0 + i % level.Nx, z = level.Z0 + i / level.Nx, open = 0;
            for (int way = 0; way < 4; way++)
            {
                if (Beside(s, x + Compass.Ways[way].X, z + Compass.Ways[way].Z) is not { } to) continue;
                var other = At(to)!.Value;
                float y = (s.Y + other.Y) / 2, px = (x + Compass.Ways[way].X / 2f) * Compass.Square, pz = (z + Compass.Ways[way].Z / 2f) * Compass.Square;
                // The floor has to go on in between, without a step.
                var floor = Soup.Heights(px, pz).Where(h => h.Up > Steepest && MathF.Abs(h.Y - y) < 0.16f).ToList();
                if (floor.Count > 0 && Fits(new(px, floor[^1].Y, pz), floor[^1].Up, person.Width, s.Crouch || other.Crouch ? person.Crouched : person.Height)) open |= 1 << way;
            }
            level.Squares[i] = s with { Open = open };
        }
    }

    /// <summary>The square of a neighbouring column that one can step on from here, on whatever level it is.</summary>
    private Spot? Beside(Square from, int x, int z)
    {
        Spot? best = null;
        float near = MostStep;
        for (int l = 0; l < Levels.Count; l++) if (Levels[l].At(x, z) is { } s && MathF.Abs(s.Y - from.Y) < near) (near, best) = (MathF.Abs(s.Y - from.Y), new(l, x, z));
        return best;
    }

    public Square? At(Spot s) => Levels[s.Level].At(s.X, s.Z);
    public Vector3 Point(Spot s) => new(s.X * Compass.Square, At(s)!.Value.Y, s.Z * Compass.Square);
    public IEnumerable<Spot> All => Levels.SelectMany((l, i) => l.Squares.Select((s, k) => (s, k)).Where(p => p.s is not null).Select(p => new Spot(i, l.X0 + p.k % l.Nx, l.Z0 + p.k / l.Nx)));

    public Spot? Nearest(Vector3 p)
    {
        var near = All.Where(s => Vector3.DistanceSquared(Point(s), p) < 1.5f).ToList();
        return near.Count == 0 ? null : near.MinBy(s => (Vector3.DistanceSquared(Point(s), p), s.X, s.Z));
    }

    /// <summary>Whether a body may stand on a square. The person has been measured as a capsule, everybody else by width and height.</summary>
    public bool Holds(Square s, Body who) => who == _plan.Recipe.Person || s.Width >= who.Width - 0.01f && s.Head >= who.Lowest;

    /// <summary>All steps from here. Without power, lifts stand still and doors with a circuit open from one side only.</summary>
    public IEnumerable<(Spot To, Link? By)> Steps(Spot at, Body who, bool power, bool climbs = true)
    {
        var s = At(at)!.Value;
        for (int way = 0; way < 4; way++)
        {
            if ((s.Open & 1 << way) == 0 || Beside(s, at.X + Compass.Ways[way].X, at.Z + Compass.Ways[way].Z) is not { } to) continue;
            var o = At(to)!.Value;
            if (!Holds(o, who)) continue;
            if (o.Way >= 0 && o.Way != s.Way && _plan.Ways[o.Way] is { Circuit: not null } w && !power && w.Kind != WayKind.Landing && w.Release?.Index != s.Room) continue;
            yield return (to, null);
        }
        if (!climbs) yield break;
        foreach (var l in Links)
        {
            if (l.Climb.Lift && !power || l.Width < who.Width || l.Height < who.Lowest) continue;
            if (l.Bottom == at) yield return (l.Top, l);
            if (l.Top == at) yield return (l.Bottom, l);
        }
    }

    /// <summary>Everything that can be reached, with the step that led there.</summary>
    /// <param name="dry">Squares that may be used. In a sunken station some are under water.</param>
    public Dictionary<Spot, (Spot From, Link? By)?> Reach(IEnumerable<Spot> from, Body who, bool power, bool climbs = true, Func<Spot, bool>? dry = null)
    {
        var found = new Dictionary<Spot, (Spot, Link?)?>();
        var queue = new Queue<Spot>();
        foreach (var s in from) if (found.TryAdd(s, null)) queue.Enqueue(s);
        while (queue.TryDequeue(out var at)) foreach (var (to, by) in Steps(at, who, power, climbs)) if (dry?.Invoke(to) != false && found.TryAdd(to, (at, by))) queue.Enqueue(to);
        return found;
    }

    /// <summary>The steps to a goal, first to last, or null.</summary>
    public List<(Spot To, Link? By)>? Path(Spot from, Func<Spot, bool> goal, Body who, bool power, Func<Spot, bool>? dry = null)
    {
        var reach = Reach([from], who, power, dry: dry);
        foreach (var end in reach.Keys)
        {
            if (!goal(end)) continue;
            var path = new List<(Spot, Link?)>();
            for (var at = end; reach[at] is { } step; at = step.From) path.Add((at, step.By));
            path.Reverse();
            return path;
        }
        return null;
    }

    /// <summary>
    /// How far one walks from here to a goal by the shortest way, with power, or null if there is none. Squares next to each other and across a
    /// corner count, which can make it up to 8 % longer than a stretched string. Rides and ladders cost nothing.
    /// </summary>
    public float? Metres(Spot from, Func<Spot, bool> goal, Body who)
    {
        var far = new Dictionary<Spot, float> { [from] = 0 };
        var done = new HashSet<Spot>();
        var queue = new PriorityQueue<Spot, float>([(from, 0)]);
        while (queue.TryDequeue(out var at, out _))
        {
            if (!done.Add(at)) continue;
            if (goal(at)) return far[at];
            void To(Spot to, float more)
            {
                if (done.Contains(to) || far.TryGetValue(to, out float known) && known <= far[at] + more) return;
                queue.Enqueue(to, far[to] = far[at] + more);
            }
            var beside = new List<Spot>();
            foreach (var (to, by) in Steps(at, who, power: true)) { To(to, by is null ? Compass.Square : 0); if (by is null) beside.Add(to); }
            // Across a corner only where both ways around it are free.
            foreach (var corner in beside.SelectMany(b => Steps(b, who, power: true, climbs: false)).GroupBy(s => s.To).Where(g => g.Count() > 1)) To(corner.Key, Compass.Square * 1.4142f);
        }
        return null;
    }

    /// <summary>What the file says instead of the number of a room or a way where there is none.</summary>
    private const int None = 4095;

    /// <summary>name.walk.bin, little-endian. docs/format.md describes it.</summary>
    public byte[] ToBytes()
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write("BFWM"u8); w.Write(2); w.Write(Compass.Square); w.Write(Levels.Count); w.Write(Links.Count);
        foreach (var l in Levels) { w.Write(l.From); w.Write(l.To); w.Write(l.X0); w.Write(l.Z0); w.Write(l.Nx); w.Write(l.Nz); }
        foreach (var level in Levels) foreach (var square in level.Squares)
        {
            if (square is not { } s) { w.Write(short.MinValue); w.Write((byte)255); w.Write((byte)255); w.Write((ushort)0); w.Write((byte)0); w.Write((byte)255); continue; }
            // Twelve bits each, because a large and deep station has more than 255 ways.
            int room = s.Room < 0 ? None : s.Room, opening = s.Way < 0 ? None : s.Way;
            w.Write((short)MathF.Round(s.Y * 100));
            w.Write((byte)(room & 255));
            w.Write((byte)(opening & 255));
            w.Write((byte)MathF.Floor(s.Width * 20 + 0.01f)); // twentieths of a metre, rounded down
            w.Write((byte)MathF.Floor(s.Head * 20 + 0.01f));
            w.Write((byte)(s.Open | (s.Crouch ? 16 : 0)));
            w.Write((byte)(room >> 8 | opening >> 8 << 4));
        }
        foreach (var l in Links)
        {
            w.Write(_plan.Climbs.IndexOf(l.Climb)); w.Write(l.Climb.Lift ? 1 : 0);
            foreach (var s in new[] { l.Bottom, l.Top }) { w.Write(s.Level); w.Write(s.X); w.Write(s.Z); }
            w.Write(l.Width); w.Write(l.Height);
        }
        w.Flush();
        return stream.ToArray();
    }
}
