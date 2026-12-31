using System.Numerics;
using System.Text.Json.Serialization;

namespace BadFacility.Core;

/// <param name="Outline">Its corners in order, written like "-4,12 -4,30 3,30", counted in lines between squares. One text, or it would fill the file.</param>
public sealed record KeptCorridor(RoomKind Kind, float Height, uint Dice, string Outline)
{
    /// <summary>The corners as numbers, x and z in turns. Empty if the text is no outline.</summary>
    [JsonIgnore] public int[] Corners
    {
        get
        {
            var parts = Outline.Split(' ').SelectMany(p => p.Split(',') is { Length: 2 } pair ? pair : [""]).ToList();
            return parts.All(p => int.TryParse(p, out _)) ? [.. parts.Select(int.Parse)] : [];
        }
    }
    public static string Write(int[] corners) => string.Join(' ', corners.Chunk(2).Select(c => $"{c[0]},{c[1]}"));
}

/// <param name="A">The id of a locked room, or #0, #1 and so on for the corridors of the same entry.</param>
public sealed record KeptDoor(WayKind Kind, string A, string B, float X, float Z, int Facing, float Width, float Height, string State, string? Circuit);

/// <summary>
/// What joins locked rooms to each other: a door in the wall between two of them, or a corridor with all its doors and side corridors. It
/// stays as long as all its rooms are locked. That is what one expects of rooms that are locked together, and it proves that there is a way
/// between them, which a planner would not always find again.
/// </summary>
public sealed record KeptWays(string[] Rooms, KeptCorridor[] Corridors, KeptDoor[] Doors)
{
    public LockState State { get; init; }

    /// <summary>No two can have a door at the same place, so this tells them apart.</summary>
    [JsonIgnore] public (float, float) Mark => (Doors[0].X, Doors[0].Z);

    /// <summary>Finds all of them in a plan.</summary>
    /// <param name="locked">Whether a room is locked.</param>
    public static IEnumerable<KeptWays> In(Plan plan, Func<string, bool> locked)
    {
        var lockable = Purpose.Get(plan.Recipe.Purpose).Lockable(plan.Recipe.Size, plan.Recipe.Depth).Select(r => r.Id).ToHashSet();
        static KeptDoor Door(Way w, Func<Room, string> name) => new(w.Kind, name(w.A), name(w.B!), w.At.X, w.At.Y, w.Facing, w.Width, w.Height, w.State, w.Circuit);

        foreach (var w in plan.Ways)
            if (w.A.Kind == RoomKind.Room && w.B is { Kind: RoomKind.Room } b && w.A.Level == b.Level && locked(w.A.Id) && locked(b.Id)) yield return new([w.A.Id, b.Id], [], [Door(w, r => r.Id)]);

        static bool Lane(Room? r) => r?.Kind is RoomKind.Corridor or RoomKind.Vent;
        var seen = new HashSet<Room>();
        foreach (var first in plan.Rooms.Where(Lane))
        {
            if (!seen.Add(first)) continue;
            // A corridor and all that branch off from it.
            var lanes = new List<Room> { first };
            for (int i = 0; i < lanes.Count; i++) foreach (var w in plan.WaysOf(lanes[i])) if (w.Other(lanes[i]) is { } o && Lane(o) && seen.Add(o)) lanes.Add(o);
            // Stairs and ladders cannot be locked, so their doors go. The upper door of a round hall belongs to its balcony, which is planned later.
            bool Counts(Room r) => lockable.Contains(r.Id) && r.Level == first.Level;
            var ways = lanes.SelectMany(plan.WaysOf).Distinct().Where(w => new[] { w.A, w.B! }.All(r => Lane(r) || Counts(r))).ToList();
            var rooms = ways.SelectMany(w => new[] { w.A, w.B! }).Where(r => !Lane(r)).Select(r => r.Id).Distinct().ToArray();
            if (rooms.Length < 2 || !rooms.All(locked)) continue;
            var outlines = lanes.Select(l => l.Outline()).ToList();
            if (outlines.Any(o => o is null)) continue;
            yield return new(rooms, [.. lanes.Select((l, i) => new KeptCorridor(l.Kind, l.Height, l.Dice, KeptCorridor.Write(outlines[i]!)))], [.. ways.Select(w => Door(w, r => Lane(r) ? $"#{lanes.IndexOf(r)}" : r.Id))]);
        }
    }

    /// <summary>Refuses what cannot be built. Such an entry only comes from a file that was edited by hand.</summary>
    internal void Check()
    {
        void Must(bool ok, string what) { if (!ok) throw new ArgumentException($"The kept way between {string.Join(", ", Rooms)} {what}."); }
        bool Known(string end) => Rooms.Contains(end) || end.StartsWith('#') && int.TryParse(end[1..], out int n) && n >= 0 && n < Corridors.Length;
        Must(Rooms.Length >= 2 && Doors.Length > 0, "needs two rooms and a door");
        Must(Doors.All(d => Known(d.A) && Known(d.B) && d.A != d.B), "has a door to nowhere");
        Must(Doors.All(d => d.Facing is >= 0 and < 4 && d.Width is > 1 and < 6 && d.Height is > 1 and < 4 && Math.Abs(d.X) < 200 && Math.Abs(d.Z) < 200), "has a door that cannot be");
        Must(Corridors.All(c => c.Kind is RoomKind.Corridor or RoomKind.Vent && c.Height is > 1 and < 6 && c.Corners.Length >= 8 && c.Corners.All(v => Math.Abs(v) <= 400)), "has a corridor that cannot be");
    }
}
