using System.Numerics;

namespace BadFacility.Core;

/// <summary>
/// Sends the body of a visit along the walking map: through doors it opens itself, up and down ladders and with the lift. The map says where
/// one can go; whether a body of the real size then gets there shows only here.
/// </summary>
internal sealed class Walker(Facility f, Visit visit)
{
    private const float Step = 1 / 60f;
    private readonly WalkMap _map = f.Map;
    private readonly HashSet<Room> _visited = [];
    private float _metres, _seconds;

    public string? Trouble { get; private set; }
    /// <summary>Rooms it has not been in yet.</summary>
    public HashSet<Room> Todo { get; } = f.Plan.Rooms.Where(r => r.Kind != RoomKind.Shaft).ToHashSet();
    /// <summary>Squares it may use, or null for all. In a sunken station some lie under water.</summary>
    public Func<Spot, bool>? Dry { get; init; }

    public WalkProof.Trip Trip(string? trouble = null) => new(trouble ?? Trouble, _metres, _seconds, _visited);

    private void Pass(Wish wish)
    {
        var was = visit.Feet;
        visit.Step(wish, Step);
        _seconds += Step; _metres += Vector3.Distance(was, visit.Feet);
        if (visit.Room is { } r) { _visited.Add(r); Todo.Remove(r); }
    }

    public bool Until(Func<bool> done, float most, Func<Wish> wish, string what)
    {
        for (float t = 0; t < most; t += Step) { if (done()) return true; Pass(wish()); }
        if (done()) return true;
        Trouble = $"stuck {what} at {visit.Feet} in {visit.Room?.Id ?? "the open"}";
        return false;
    }

    public bool Go(Func<Spot, bool> goal, string where)
    {
        if (_map.Nearest(visit.Feet) is not { } start || _map.Path(start, goal, visit.Person, visit.Power, Dry) is not { } path) { Trouble = $"no way to {where} from {visit.Feet}"; return false; }
        var at = start;
        foreach (var ((to, by), step) in path.Select((s, i) => (s, i)))
        {
            var p = _map.Point(to);
            // The leaf of a pressure door lies in front of its wall, so it has to be out of the way a metre earlier.
            if (path.Skip(step).Take(3).Select(s => _map.At(s.To)!.Value.Way).Where(w => w >= 0 && f.Plan.Ways[w].Heavy).Select(w => f.Plan.Ways[w]).FirstOrDefault(w => !visit.IsOpen(w)) is { } heavy)
            {
                if (!visit.Open(heavy)) { Trouble = $"{heavy.Id} does not open"; return false; }
                if (!Until(() => visit.IsOpen(heavy), 25, () => default, $"before {heavy.Id}")) return false;
            }
            if (by is null)
            {
                if (_map.At(to)!.Value.Way is >= 0 and var w && f.Plan.Ways[w] is { HasLeaves: true } door)
                {
                    // The lift may have stayed at the other end.
                    if (door.Kind == WayKind.Landing) visit.Ride(door.Bottom);
                    else if (!visit.Open(door)) { Trouble = $"{door.Id} does not open"; return false; }
                    if (!Until(() => visit.IsOpen(door), 25, () => default, $"before {door.Id}")) return false;
                }
                bool low = _map.At(to)!.Value.Crouch || _map.At(at)!.Value.Crouch;
                Vector2 To() => new(p.X - visit.Feet.X, p.Z - visit.Feet.Z);
                if (!Until(() => To().Length() < 0.12f && MathF.Abs(visit.Feet.Y - p.Y) < 0.5f, 3, () => { var d = To(); return new(d.Length() > 0.05f ? Vector2.Normalize(d) * MathF.Min(1, d.Length() * 6) : default, Crouch: low, PassBy: true); }, $"at {p} ({f.Plan.Ways.ElementAtOrDefault(_map.At(to)!.Value.Way)?.Id ?? "no door"}, {(by is null ? "on foot" : by.Climb.Id)}) on the way to {where}")) return false;
            }
            else if (by.Climb.Lift)
            {
                visit.Ride(p.Y);
                if (!Until(() => !visit.CarMoves && MathF.Abs(visit.Feet.Y - p.Y) < 0.2f, 30 + MathF.Abs(visit.Feet.Y - p.Y) / f.Plan.Lift.Speed, () => default, "in the lift")) return false;
            }
            else
            {
                bool up = to == by.Top;
                var facing = Compass.Flat(by.Climb.Facing);
                if (!up) visit.Use();
                if (!Until(() => visit.OnLadder, 3, () => new(facing), "before a ladder")) return false;
                if (!Until(() => !visit.OnLadder, 20, () => new(default, up ? 1 : -1), "on a ladder")) return false;
            }
            at = to;
        }
        return true;
    }
}
