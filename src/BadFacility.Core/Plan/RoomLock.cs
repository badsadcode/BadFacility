using System.Text.Json.Serialization;

namespace BadFacility.Core;

/// <summary>
/// What a corner of a room has lost: a triangle at 45 degrees, or a whole rectangle, which makes an L. In squares of 0.5 m.
/// </summary>
/// <param name="At">north_west, north_east, south_west or south_east. North is -Z, east is +X.</param>
public sealed record Corner(string At, int Width, int Length, bool Notch)
{
    public static readonly string[] Names = ["north_west", "north_east", "south_west", "south_east"];
    public static string Name(bool east, bool south) => Names[(south ? 2 : 0) + (east ? 1 : 0)];
    [JsonIgnore] public bool East => At.EndsWith("east");
    [JsonIgnore] public bool South => At.StartsWith("south");
}

/// <summary>Where a thing stands that had to make way for a door: the middle in centimetres, and where it looks.</summary>
public sealed record MovedThing(string Thing, int X, int Z, int Facing);

/// <summary>
/// Held: the station is planned around this room. New: somebody has just locked it, so this station was planned without it.
/// Released: somebody has just unlocked it, but this station was still planned around it.
/// The last two make sure that a recipe always gives the station that was on the screen. See Recipe.After.
/// </summary>
public enum LockState { Held, New, Released }

/// <summary>
/// A room that stays while everything around it is planned anew: its place relative to the lift, its shape, and the dice for what is in it.
/// Its doors are not part of it, because they depend on the neighbours; see KeptWays. Furniture only gives way where a new door needs the space.
/// </summary>
/// <param name="Room">The id of the room, such as barracks_2. It says what the room is and on which storey.</param>
/// <param name="X">Its westernmost square.</param>
/// <param name="Z">Its northernmost square.</param>
/// <param name="Dice">Decides the furniture, pillars, racks and machines.</param>
public sealed record RoomLock(string Room, int X, int Z, int Width, int Length, uint Dice)
{
    public Corner[] Corners { get; init; } = [];
    /// <summary>The dice say where everything stands, except for these.</summary>
    public MovedThing[] Moved { get; init; } = [];
    public LockState State { get; init; }
    /// <summary>For an atrium: the storeys it goes through, counted from its floor upwards. A plain round hall and all other rooms have 0.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Storeys { get; init; }

    [JsonIgnore] public Rect Bounds => new(X, Z, X + Width, Z + Length);

    public static RoomLock Of(Room r) => new(r.Id, r.Bounds.X0, r.Bounds.Z0, r.Bounds.Width, r.Bounds.Length, r.Dice) { Corners = [.. r.Corners], Moved = [.. r.Moved.Select(m => new MovedThing(m.Key, m.Value.X, m.Value.Z, m.Value.Facing))], Storeys = r.Atrium ? r.Span : 0 };

    /// <summary>Whether a room is still what was locked.</summary>
    public bool Matches(Room r) => r.Bounds == Bounds && r.Dice == Dice && (r.Atrium ? r.Span : 0) == Storeys && r.Corners.Order(Sorting).SequenceEqual(Corners.Order(Sorting));
    private static readonly IComparer<Corner> Sorting = Comparer<Corner>.Create((a, b) => string.CompareOrdinal(a.At, b.At));

    /// <summary>Refuses what no planner could build. Such a lock only comes from a file that was edited by hand.</summary>
    internal void Check()
    {
        void Must(bool ok, string what) { if (!ok) throw new ArgumentException($"The lock of '{Room}' {what}."); }
        Must(Width is >= 8 and <= 60 && Length is >= 8 and <= 60, "needs a width and a length from 8 to 60 squares");
        Must(Math.Abs(X) <= 400 && Math.Abs(Z) <= 400, "lies too far from the lift");
        Must(Corners.Select(c => c.At).Distinct().Count() == Corners.Length, "names a corner twice");
        foreach (var c in Corners)
        {
            Must(Corner.Names.Contains(c.At), $"has no corner '{c.At}'. There is: {string.Join(", ", Corner.Names)}");
            Must(c.Width > 0 && c.Length > 0 && (c.Notch || c.Width == c.Length), "has a corner of a size that cannot be");
            Must(c.Notch ? c.Width <= Width - 8 && c.Length <= Length - 8 && Corners.Length == 1 : c.Width * 2 < Math.Min(Width, Length), "has corners that leave too little of the room");
        }
    }
}
