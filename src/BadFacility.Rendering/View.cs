using System.Numerics;
using BadFacility.Core;

namespace BadFacility.Rendering;

public enum Look
{
    /// <summary>One storey, cut open at a height, from above.</summary>
    Cutaway,
    /// <summary>All storeys, each cut open, laid out side by side so that one sees into every one.</summary>
    Storeys,
    /// <summary>What stands on the surface, in daylight.</summary>
    Outside,
    /// <summary>From within, by the light of the lamps.</summary>
    Inside,
}

public enum ViewMode { Shaded, Wireframe, Clay }

public sealed record View(int Width, int Height, Vector3 Eye, Vector3 Target)
{
    public Look Look { get; init; }
    public uint Framebuffer { get; init; }
    public float Angle { get; init; } = 0.6f;
    public ViewMode Mode { get; init; }
    public int Storey { get; init; } = 1;
    /// <summary>How high above the floor a storey is cut open.</summary>
    public float Cut { get; init; } = 2.7f;
    /// <summary>Fixed level of detail, or -1 to choose by distance as a game does.</summary>
    public int Level { get; init; } = -1;
    public bool Collision { get; init; }
    /// <summary>Plain figures where props will stand.</summary>
    public bool StandIns { get; init; } = true;
    /// <summary>Where doors, lift and power are at the moment. Without it, everything is as in the file.</summary>
    public Visit? Visit { get; init; }
    /// <summary>The lamp on one's helmet.</summary>
    public bool Torch { get; init; } = true;

    /// <summary>Where a storey goes in the picture of all storeys: to the right of the one above it.</summary>
    public static Vector3 Beside(Plan plan, int storey)
    {
        float right = 0;
        for (int l = 2; l <= storey; l++) right += plan.Rooms.Where(r => r.Reaches(l - 1)).Max(r => r.Bounds.Metres.X1) - plan.Rooms.Where(r => r.Reaches(l)).Min(r => r.Bounds.Metres.X0) + 5;
        return new(right, 0, 0);
    }

    public Matrix4x4 Camera => Matrix4x4.CreateLookAt(Eye, Target, Vector3.UnitY);
    public Matrix4x4 Projection { get { float far = Vector3.Distance(Eye, Target); return Matrix4x4.CreatePerspectiveFieldOfView(Angle, Width / (float)Math.Max(1, Height), Look == Look.Inside ? 0.06f : Math.Clamp(far * 0.03f, 0.1f, 3), MathF.Max(400, far * 6)); } }

    /// <summary>Corners of what has to be in the picture.</summary>
    private static List<Vector3> Corners(Facility f, Look look, int storey)
    {
        var points = new List<Vector3>();
        void Add(Area a, float y0, float y1) { foreach (float x in new[] { a.X0, a.X1 }) foreach (float z in new[] { a.Z0, a.Z1 }) { points.Add(new(x, y0, z)); points.Add(new(x, y1, z)); } }
        if (look == Look.Outside && f.Plan.Sea is { } sea)
        {
            foreach (var b in sea.Blocks) foreach (var r in b.Rooms) Add(r.Bounds.Metres.Grow(1.5f), 0, r.Ceiling + 1);
            if (f.Hull is { } hull) { Add(hull.Platform, 0, sea.Escape.Ceiling); points.AddRange(hull.Stairs?.Line ?? []); }
            return points;
        }
        if (look == Look.Outside) { foreach (var b in f.Plan.Buildings) Add(b.Outer.Grow(2), 0, b.Id == "lift_house" ? 11 : b.Roof); foreach (var s in f.Plan.Signs) Add(s.Foot, 0, s.Height); return points; }
        for (int l = 1; l <= f.Plan.Lowest; l++)
        {
            if (look == Look.Cutaway && l != storey) continue;
            float floor = FloorOf(f.Plan, l), right = look == Look.Storeys ? Beside(f.Plan, l).X : 0;
            foreach (var r in f.Plan.Rooms.Where(r => r.Reaches(l))) { var m = r.Bounds.Metres.Grow(1); Add(new Area(m.X0 + right, m.Z0, m.X1 + right, m.Z1), floor, floor + 2); }
        }
        return points;
    }

    public static float FloorOf(Plan plan, int storey) => storey == 0 ? Plan.Sill : plan.FloorOf(storey);

    /// <summary>A usual view that holds everything.</summary>
    public static View Of(Facility f, Look look, int width, int height, float yaw = 0.5f, float pitch = 0.95f, int storey = 1, float room = 1.04f)
    {
        const float angle = 0.6f;
        var corners = Corners(f, look, storey);
        Vector3 way = new(MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), MathF.Cos(yaw) * MathF.Cos(pitch));
        Vector3 right = Vector3.Normalize(Vector3.Cross(-way, Vector3.UnitY)), up = Vector3.Cross(right, -way);
        float Middle(Vector3 axis) => (corners.Min(c => Vector3.Dot(c, axis)) + corners.Max(c => Vector3.Dot(c, axis))) / 2;
        var middle = right * Middle(right) + up * Middle(up) + way * Middle(way);
        float tall = MathF.Tan(angle / 2), wide = tall * width / height, far = 0;
        foreach (var c in corners) { var p = c - middle; far = MathF.Max(far, Vector3.Dot(p, way) + MathF.Max(MathF.Abs(Vector3.Dot(p, right)) / wide, MathF.Abs(Vector3.Dot(p, up)) / tall) * room); }
        return new(width, height, middle + way * far, middle) { Look = look, Angle = angle, Storey = storey };
    }

    /// <summary>The eyes of somebody who stands in a room, looking along its longest free line.</summary>
    public static View Stand(Facility f, Room room, int width, int height, Visit visit)
    {
        var map = f.Map;
        // A staircase shows best from its upper landing.
        // So does a round hall from its balcony, if it has one.
        bool hall = room.Job == "stairwell" || f.Plan.Fixtures.Any(x => x.Kind == "ring" && x.Room == room);
        var best = (Far: -1f, Eye: Vector3.Zero, Way: Vector3.UnitX);
        foreach (var spot in map.All.Where(s => map.At(s) is { } q && q.Room == room.Index && q.Way < 0 && q.Width > 0.9f && (MathF.Abs(q.Y - room.Floor) < 0.1f) != hall && (s.X + s.Z) % 2 == 0))
        {
            var eye = map.Point(spot) + Vector3.UnitY * 1.68f;
            if (hall)
            {
                // Machines are higher than the balcony, but nobody can get up there, or down again.
                if (eye.Y - 1.68f > room.Floor + (room.Span - 1) * f.Plan.StoreyHeight + 0.1f) continue;
                var m = room.Bounds.Metres;
                var over = new Vector3((m.X0 + m.X1) / 2 - eye.X, 0, (m.Z0 + m.Z1) / 2 - eye.Z);
                if (over.Length() < 3) continue;
                float score = over.Length() + (eye.Y - room.Floor) * 4;
                if (score > best.Far) best = (score, eye, Vector3.Normalize(over));
                continue;
            }
            for (int i = 0; i < 24; i++)
            {
                float a = i * MathF.PI / 12;
                var way = new Vector3(MathF.Cos(a), 0, MathF.Sin(a));
                // Standing near a corner and looking through the middle shows most.
                // On the map all doors stand open. On the sea bed most are shut, so there only the room itself counts.
                float most = 60;
                if (f.Plan.Sea is not null) for (most = 0; most < 22 && room.Holds(new Vector2(eye.X + way.X * most, eye.Z + way.Z * most));) most += 0.5f;
                float far = MathF.Min(map.Soup.Ray(eye, way, most).Distance, 22) + MathF.Min(map.Soup.Ray(eye - Vector3.UnitY * 0.9f, way, most).Distance, 12) * 0.5f, back = map.Soup.Ray(eye, -way, 6).Distance;
                if (far - back > best.Far) best = (far - back, eye, way);
            }
        }
        return new(width, height, best.Eye, best.Eye + best.Way - Vector3.UnitY * (hall ? 0.5f : 0.08f)) { Look = Look.Inside, Angle = 1.2f, Visit = visit };
    }
}

/// <param name="Parts">How many nodes were drawn.</param>
public readonly record struct FrameStats(int Triangles, int Parts, int AllParts);
