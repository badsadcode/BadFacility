using System.Numerics;

namespace BadFacility.Core;

public enum RoomKind { Room, Corridor, Vent, Shaft, Building }

/// <summary>
/// How much of a square belongs to a room. The four halves are what a cut corner leaves; their name says which corner is gone.
/// Part is a square that a round wall runs through.
/// </summary>
public enum Cell : byte { None, Full, NoWestNorth, NoEastNorth, NoEastSouth, NoWestSouth, Part }

/// <summary>
/// The four ways of the compass as numbers: 0 = +X east, 1 = +Z south, 2 = -X west, 3 = -Z north.
/// Squares are 0.5 m wide. Square k reaches from k * 0.5 - 0.25 to k * 0.5 + 0.25, so its middle is at k * 0.5. Doors have their middle in
/// the middle of a square, which lets the walking map see their full width.
/// </summary>
public static class Compass
{
    public const float Square = 0.5f;
    public static readonly (int X, int Z)[] Ways = [(1, 0), (0, 1), (-1, 0), (0, -1)];
    public static Vector2 Flat(int way) => new(Ways[way & 3].X, Ways[way & 3].Z);
    public static Vector3 Vector(int way) => new(Ways[way & 3].X, 0, Ways[way & 3].Z);
    /// <summary>The left border of a square.</summary>
    public static float Line(int square) => square * Square - Square / 2;
    public static int SquareAt(float metres) => (int)MathF.Floor((metres + Square / 2) / Square);
}

/// <summary>Squares from Min up to, but not including, Max.</summary>
public readonly record struct Rect(int X0, int Z0, int X1, int Z1)
{
    public int Width => X1 - X0;
    public int Length => Z1 - Z0;
    public Rect Grow(int by) => new(X0 - by, Z0 - by, X1 + by, Z1 + by);
    public bool Touches(Rect o) => X0 < o.X1 && o.X0 < X1 && Z0 < o.Z1 && o.Z0 < Z1;
    public Area Metres => new(Compass.Line(X0), Compass.Line(Z0), Compass.Line(X1), Compass.Line(Z1));
}

/// <summary>A rectangle in metres.</summary>
public readonly record struct Area(float X0, float Z0, float X1, float Z1)
{
    public float Width => X1 - X0;
    public float Length => Z1 - Z0;
    public Vector2 Middle => new((X0 + X1) / 2, (Z0 + Z1) / 2);
    public Area Grow(float by) => new(X0 - by, Z0 - by, X1 + by, Z1 + by);
    public bool Touches(Area o) => X0 < o.X1 - 1e-4f && o.X0 < X1 - 1e-4f && Z0 < o.Z1 - 1e-4f && o.Z0 < Z1 - 1e-4f;
    public bool Holds(Area o) => X0 <= o.X0 + 1e-4f && Z0 <= o.Z0 + 1e-4f && X1 >= o.X1 - 1e-4f && Z1 >= o.Z1 - 1e-4f;
    public bool Holds(Vector2 p) => p.X >= X0 && p.X <= X1 && p.Y >= Z0 && p.Y <= Z1;
    public static Area Around(Vector2 middle, float width, float length) => new(middle.X - width / 2, middle.Y - length / 2, middle.X + width / 2, middle.Y + length / 2);
    /// <summary>A rectangle on one side of a line through <paramref name="from"/>: so wide across, and so deep along the way.</summary>
    public static Area Before(Vector2 from, int way, float across, float deep)
    {
        Vector2 a = from + Compass.Flat(way + 1) * (across / 2), b = from - Compass.Flat(way + 1) * (across / 2) + Compass.Flat(way) * deep;
        return new(MathF.Min(a.X, b.X), MathF.Min(a.Y, b.Y), MathF.Max(a.X, b.X), MathF.Max(a.Y, b.Y));
    }
}

/// <summary>A straight piece of wall, seen from inside the room. Going from From to To, the room lies on the side of Inward.</summary>
public readonly record struct Edge(Vector2 From, Vector2 To, Vector2 Inward)
{
    public float Length => Vector2.Distance(From, To);
    public Vector2 Along => (To - From) / Length;
}

/// <summary>A room, corridor, vent, shaft or the inside of a building: some squares, a floor and a ceiling.</summary>
public sealed class Room(string id, string job, string department, RoomKind kind, float floor, float height)
{
    private readonly Dictionary<(int X, int Z), Cell> _cells = [];

    public int Index { get; internal set; }
    public string Id { get; internal set; } = id;
    public string Job { get; internal set; } = job;
    public string Department { get; internal set; } = department;
    public RoomKind Kind { get; } = kind;
    public float Floor { get; } = floor;
    public float Height { get; } = height;
    public float Ceiling => Floor + Height;
    /// <summary>The storey its floor is on: 0 above ground, 1 for the first floor below it.</summary>
    public int Level { get; init; } = 1;
    /// <summary>How many storeys it takes up, counted upwards. Shafts and staircases take two.</summary>
    public int Span { get; init; } = 1;
    public bool Reaches(int level) => level <= Level && level > Level - Span;
    /// <summary>A round hall. It has a flat piece of wall in the middle of each side, and only there can it have openings.</summary>
    public bool Circular { get; init; }
    /// <summary>A round hall with a balcony on every storey but the lowest, bridges, and a machine as high as all of them. See Planner.Atrium.</summary>
    public bool Atrium { get; init; }
    /// <summary>The radius of a round hall in metres, otherwise 0.</summary>
    public float Radius { get; private set; }
    /// <summary>The shaft that opens into the floor of this room, if there is one.</summary>
    public Room? Hole { get; init; }
    public List<string> Roles { get; } = [];
    /// <summary>Decides everything inside this room, and nothing outside.</summary>
    public uint Dice { get; internal set; }
    /// <summary>Things that a door or a button has pushed away from the place they would like best: x and z in centimetres, and where they look.</summary>
    public Dictionary<string, (int X, int Z, int Facing)> Moved { get; } = [];
    /// <summary>The corners it has lost.</summary>
    public List<Corner> Corners { get; } = [];
    /// <summary>Rooms that can be seen from here if every door stands open, itself included.</summary>
    public SortedSet<int> Sees { get; } = [];

    public Rect Bounds { get; private set; }
    public IReadOnlyDictionary<(int X, int Z), Cell> Cells => _cells;
    public List<Edge> Edges { get; private set; } = [];
    public string Node => "room_" + Id;
    public Vector2 Middle => Bounds.Metres.Middle;
    /// <summary>Square metres.</summary>
    public float Size => Circular ? Edges.Sum(e => (e.From.X - Middle.X) * (e.To.Y - Middle.Y) - (e.To.X - Middle.X) * (e.From.Y - Middle.Y)) / 2 : _cells.Values.Sum(c => c == Cell.Full ? 0.25f : 0.125f);

    public Cell At(int x, int z) => _cells.GetValueOrDefault((x, z));
    public bool Holds(Vector2 p) => Circular ? Edges.All(e => Vector2.Dot(p - e.From, e.Inward) >= 0) : At(Compass.SquareAt(p.X), Compass.SquareAt(p.Y)) != Cell.None;

    public Room Fill(Rect r) { for (int x = r.X0; x < r.X1; x++) for (int z = r.Z0; z < r.Z1; z++) _cells[(x, z)] = Cell.Full; return Trace(); }
    public Room Fill(IEnumerable<(int, int)> squares) { foreach (var s in squares) _cells[s] = Cell.Full; return Trace(); }

    /// <summary>Half the length of the flat piece of wall in the middle of each side: enough for a door, its frame and a lamp beside it.</summary>
    public const float Flat = 2.25f;
    /// <summary>Pieces of wall in each quarter of a round hall.</summary>
    public const int Arcs = 8;

    /// <summary>
    /// Makes a plain square room round. Its edges are then, from the east side on, a flat piece and a quarter of the circle, four times.
    /// The squares stay as a rough picture for everything that only wants to know what is free.
    /// </summary>
    public void MakeRound()
    {
        var m = Middle;
        float half = Bounds.Metres.Width / 2;
        Radius = MathF.Sqrt(half * half + Flat * Flat);
        var corners = new List<Vector2>();
        for (int side = 0; side < 4; side++)
        {
            Vector2 n = Compass.Flat(side), t = Compass.Flat(side + 1);
            var quarter = new List<Vector2> { n * half + t * Flat, t * half + n * Flat };
            // Halving a chord and pushing its middle out to the circle needs no angles.
            while (quarter.Count <= Arcs)
                for (int i = quarter.Count - 1; i > 0; i--) quarter.Insert(i, Vector2.Normalize(quarter[i - 1] + quarter[i]) * Radius);
            corners.Add(m + n * half - t * Flat);
            corners.AddRange(quarter.Take(Arcs).Select(q => m + q));
        }
        var edges = new List<Edge>();
        for (int i = 0; i < corners.Count; i++)
        {
            Vector2 from = corners[i], to = corners[(i + 1) % corners.Count], along = (to - from) / Vector2.Distance(from, to);
            edges.Add(new(from, to, new(-along.Y, along.X)));
        }
        Edges = edges;
        foreach (var (x, z) in _cells.Keys.ToList())
        {
            var a = new Rect(x, z, x + 1, z + 1).Metres;
            bool all = new[] { new Vector2(a.X0, a.Z0), new(a.X1, a.Z0), new(a.X1, a.Z1), new(a.X0, a.Z1) }.All(p => edges.All(e => Vector2.Dot(p - e.From, e.Inward) > -1e-3f));
            if (all) continue;
            if (Piece(x, z).Count >= 3) _cells[(x, z)] = Cell.Part; else _cells.Remove((x, z));
        }
    }

    /// <summary>The corners of what a round wall leaves of a square, in order.</summary>
    public List<Vector2> Piece(int x, int z)
    {
        var a = new Rect(x, z, x + 1, z + 1).Metres;
        var piece = new List<Vector2> { new(a.X0, a.Z0), new(a.X1, a.Z0), new(a.X1, a.Z1), new(a.X0, a.Z1) };
        foreach (var e in Edges)
        {
            var cut = new List<Vector2>();
            for (int i = 0; i < piece.Count; i++)
            {
                Vector2 p = piece[i], q = piece[(i + 1) % piece.Count];
                float dp = Vector2.Dot(p - e.From, e.Inward), dq = Vector2.Dot(q - e.From, e.Inward);
                if (dp >= 0) cut.Add(p);
                if (dp > 0 && dq < 0 || dp < 0 && dq > 0) cut.Add(p + (q - p) * (dp / (dp - dq)));
            }
            piece = cut;
        }
        float area = 0;
        for (int i = 2; i < piece.Count; i++) area += MathF.Abs((piece[i - 1].X - piece[0].X) * (piece[i].Y - piece[0].Y) - (piece[i].X - piece[0].X) * (piece[i - 1].Y - piece[0].Y)) / 2;
        return area > 1e-5f ? piece : [];
    }

    /// <summary>Takes a corner away, as a triangle or as a rectangle.</summary>
    public void Cut(Corner c)
    {
        var b = Bounds;
        if (c.Notch) Remove(new(c.East ? b.X1 - c.Width : b.X0, c.South ? b.Z1 - c.Length : b.Z0, c.East ? b.X1 : b.X0 + c.Width, c.South ? b.Z1 : b.Z0 + c.Length));
        else CutCorner(c.East, c.South, c.Width);
        Corners.Add(c);
    }

    /// <summary>Takes squares away again, for an L.</summary>
    private void Remove(Rect r) { for (int x = r.X0; x < r.X1; x++) for (int z = r.Z0; z < r.Z1; z++) _cells.Remove((x, z)); Trace(); }

    /// <summary>What is left of a square when its corner towards this side is gone.</summary>
    private static Cell Without(bool east, bool south) => (east, south) switch { (false, false) => Cell.NoWestNorth, (true, false) => Cell.NoEastNorth, (true, true) => Cell.NoEastSouth, _ => Cell.NoWestSouth };

    /// <summary>Cuts a corner of the bounds off at 45 degrees, so many squares long.</summary>
    public void CutCorner(bool east, bool south, int size = 2) => CutCorner((east ? Bounds.X1 - 1 : Bounds.X0, south ? Bounds.Z1 - 1 : Bounds.Z0), east, south, size);

    /// <summary>Cuts off the corner whose outermost square is <paramref name="at"/>.</summary>
    public void CutCorner((int X, int Z) at, bool east, bool south, int size)
    {
        int dx = east ? -1 : 1, dz = south ? -1 : 1;
        for (int i = 0; i < size; i++) for (int j = 0; i + j < size; j++)
            if (i + j == size - 1) _cells[(at.X + i * dx, at.Z + j * dz)] = Without(east, south); else _cells.Remove((at.X + i * dx, at.Z + j * dz));
        Trace();
    }

    /// <summary>The squares of a triangle that fills an inner corner. <paramref name="at"/> is its first square; it grows to the east or west, and to the south or north.</summary>
    public static IEnumerable<((int X, int Z) Square, Cell Cell)> Triangle((int X, int Z) at, bool east, bool south, int size)
    {
        for (int i = 0; i < size; i++) for (int j = 0; i + j < size; j++)
            yield return ((at.X + (east ? i : -i), at.Z + (south ? j : -j)), i + j == size - 1 ? Without(east, south) : Cell.Full);
    }

    /// <summary>Adds squares, some of them halves.</summary>
    public void Add(IEnumerable<((int X, int Z) Square, Cell Cell)> squares) { foreach (var (s, c) in squares) _cells[s] = c; Trace(); }

    /// <summary>The corners of its wall in order, as x and z in turns. Nothing if it has an island of rock inside.</summary>
    public int[]? Outline()
    {
        for (int i = 0; i < Edges.Count; i++) if (Edges[i].To != Edges[(i + 1) % Edges.Count].From) return null;
        static int Number(float metres) => (int)MathF.Round((metres + Compass.Square / 2) / Compass.Square);
        return [.. Edges.SelectMany(e => new[] { Number(e.From.X), Number(e.From.Y) })];
    }

    /// <summary>The way back from an outline to squares.</summary>
    public Room FillOutline(int[] outline)
    {
        int n = outline.Length / 2;
        bool Inside(float x, float z)
        {
            bool inside = false;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                float xi = outline[i * 2], zi = outline[i * 2 + 1], xj = outline[j * 2], zj = outline[j * 2 + 1];
                if (zi > z != zj > z && x < (xj - xi) * (z - zi) / (zj - zi) + xi) inside = !inside;
            }
            return inside;
        }
        var xs = outline.Where((_, i) => i % 2 == 0).ToList();
        var zs = outline.Where((_, i) => i % 2 == 1).ToList();
        for (int x = xs.Min(); x < xs.Max(); x++) for (int z = zs.Min(); z < zs.Max(); z++)
        {
            // One point near the middle of each side tells a whole square from a half one.
            bool east = Inside(x + 0.8f, z + 0.5f), south = Inside(x + 0.5f, z + 0.8f), west = Inside(x + 0.2f, z + 0.5f), north = Inside(x + 0.5f, z + 0.2f);
            var cell = (east, south, west, north) switch
            {
                (true, true, true, true) => Cell.Full, (true, true, false, false) => Cell.NoWestNorth, (false, true, true, false) => Cell.NoEastNorth,
                (false, false, true, true) => Cell.NoEastSouth, (true, false, false, true) => Cell.NoWestSouth, _ => Cell.None,
            };
            if (cell != Cell.None) _cells[(x, z)] = cell;
        }
        return Trace();
    }

    /// <summary>Whether all of a rectangle lies inside, away from cut corners.</summary>
    public bool HoldsAll(Area a)
    {
        for (int x = Compass.SquareAt(a.X0 + 0.01f); x <= Compass.SquareAt(a.X1 - 0.01f); x++) for (int z = Compass.SquareAt(a.Z0 + 0.01f); z <= Compass.SquareAt(a.Z1 - 0.01f); z++) if (At(x, z) != Cell.Full) return false;
        return true;
    }

    /// <summary>Finds the walls: the borders between squares of this room and everything else, joined into straight pieces.</summary>
    private Room Trace()
    {
        Bounds = new(_cells.Keys.Min(c => c.X), _cells.Keys.Min(c => c.Z), _cells.Keys.Max(c => c.X) + 1, _cells.Keys.Max(c => c.Z) + 1);
        // Each border runs so that the room lies to its left when X points right and Z up.
        var next = new SortedDictionary<(int X, int Z), (int X, int Z)>();
        foreach (var ((x, z), cell) in _cells)
        {
            if (Covers(cell, 3) && !Covers(At(x, z - 1), 1)) next[(x, z)] = (x + 1, z);
            if (Covers(cell, 0) && !Covers(At(x + 1, z), 2)) next[(x + 1, z)] = (x + 1, z + 1);
            if (Covers(cell, 1) && !Covers(At(x, z + 1), 3)) next[(x + 1, z + 1)] = (x, z + 1);
            if (Covers(cell, 2) && !Covers(At(x - 1, z), 0)) next[(x, z + 1)] = (x, z);
            switch (cell)
            {
                case Cell.NoWestNorth: next[(x, z + 1)] = (x + 1, z); break;
                case Cell.NoEastNorth: next[(x, z)] = (x + 1, z + 1); break;
                case Cell.NoEastSouth: next[(x + 1, z)] = (x, z + 1); break;
                case Cell.NoWestSouth: next[(x + 1, z + 1)] = (x, z); break;
            }
        }
        Edges = [];
        while (next.Count > 0)
        {
            var ring = new List<(int X, int Z)>();
            for (var at = next.Keys.First(); next.Remove(at, out var to); at = to) ring.Add(at);
            // Only the corners matter.
            var corners = new List<(int X, int Z)>();
            for (int i = 0; i < ring.Count; i++)
            {
                var (a, b, c) = (ring[(i + ring.Count - 1) % ring.Count], ring[i], ring[(i + 1) % ring.Count]);
                if ((b.X - a.X, b.Z - a.Z) != (c.X - b.X, c.Z - b.Z)) corners.Add(b);
            }
            for (int i = 0; i < corners.Count; i++)
            {
                var (a, b) = (corners[i], corners[(i + 1) % corners.Count]);
                Vector2 from = new(Compass.Line(a.X), Compass.Line(a.Z)), to = new(Compass.Line(b.X), Compass.Line(b.Z)), along = (to - from) / Vector2.Distance(from, to);
                Edges.Add(new(from, to, new(-along.Y, along.X)));
            }
        }
        return this;
    }

    /// <summary>Whether a square fills its whole border on one side.</summary>
    private static bool Covers(Cell cell, int way) => cell switch
    {
        Cell.None => false,
        Cell.Full => true,
        Cell.NoWestNorth => way is 0 or 1,
        Cell.NoEastNorth => way is 1 or 2,
        Cell.NoEastSouth => way is 2 or 3,
        _ => way is 3 or 0,
    };
}
