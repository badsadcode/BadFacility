using System.Numerics;

namespace BadFacility.Core;

/// <summary>How a moving part moves. The game moves it; this only says how. The part is made where Rest says.</summary>
/// <param name="Axis">The way it goes when it opens or rises.</param>
/// <param name="Max">How far, in metres.</param>
/// <param name="Rest">How far it has gone in the file.</param>
public sealed record Move(Vector3 Axis, float Max, float Rest, string Works);

/// <summary>A lamp. Its glowing part is a node of its own: hide it, and the light is out.</summary>
/// <param name="State">on, emergency, off or broken, as somebody finds it.</param>
public sealed record Lamp(string Id, Room Room, Vector3 At, Vector3 Facing, string State, string Circuit, string Color, float Candela, float Range);

/// <summary>One node of the model: a room with everything built into it, a building from outside, or something that moves or glows.</summary>
public sealed class Part(string name, Room? room)
{
    public string Name { get; } = name;
    /// <summary>The room it is seen with, or null for what stands in the open.</summary>
    public Room? Room { get; } = room;
    /// <summary>A second room it is seen with, for a door between two.</summary>
    public Room? Other { get; init; }
    /// <summary>Where its origin is. Rooms have theirs at that of the whole place.</summary>
    public Vector3 At { get; init; }
    public Move? Move { get; init; }
    public Lamp? Lamp { get; init; }
    /// <summary>Three levels of detail, closest first.</summary>
    public List<MeshBuilder> Levels { get; } = [];
    public Solid Solid { get; } = new();
    public int Triangles(int level) => Levels[level].Triangles;
}
