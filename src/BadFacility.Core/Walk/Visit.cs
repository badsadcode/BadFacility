using System.Numerics;

namespace BadFacility.Core;

/// <summary>What somebody wants to do in this moment.</summary>
/// <param name="Way">Where to walk, on the floor, at most 1 long.</param>
/// <param name="PassBy">Walk past ladders without taking hold of them.</param>
/// <param name="Up">On a ladder and in the sea: 1 up, -1 down.</param>
public readonly record struct Wish(Vector2 Way, float Up = 0, bool Run = false, bool Crouch = false, bool PassBy = false);

/// <summary>
/// Somebody in the finished place, with doors, lift, ladders and power that work. The app walks with it, and so does the proof.
/// A game has its own way to do all this; this one shows how the data is meant.
/// </summary>
public sealed partial class Visit
{
    private sealed class Mover(Part part)
    {
        public Part Part { get; } = part;
        public Move Move { get; } = part.Move!;
        public Soup Soup { get; } = new();
        public float Rest = part.Move!.Rest, Goal = part.Move!.Rest;
        public Vector3 At => Move.Turns ? Part.At : Part.At + Move.Axis * (Rest - Move.Rest);
        /// <summary>How far it has turned from how it is built.</summary>
        public float Angle => Move.Turns ? Move.Axis.Y * (Rest - Move.Rest) : 0;
        /// <summary>
        /// The angle that bodies feel. A leaf on a hinge would crush whoever stands beside it, so it is shut until it is well open, and
        /// then open at once.
        /// </summary>
        private float Felt => Move.Turns ? Move.Axis.Y * ((Rest < Move.Max * 0.6f ? 0 : Move.Max) - Move.Rest) : 0;
        public Vector3 Into(Vector3 world) => Move.Turns ? Part.Turned(world - Part.At, -Felt) : world - At;
        public Vector3 Out(Vector3 local) => Move.Turns ? Part.At + Part.Turned(local, Felt) : local + At;
    }

    private const float WalkSpeed = 3.6f, RunSpeed = 6, ClimbSpeed = 2.4f, Gravity = 18, DoorSpeed = 1.4f;
    private readonly Facility _f;
    private readonly Soup _fixed = new();
    private readonly Dictionary<string, Mover> _movers = [];
    private readonly Mover? _car;
    private readonly HashSet<string> _open = [];
    private Climb? _ladder;
    private float _fall;

    public Body Person { get; }
    public Vector3 Feet { get; private set; }
    public bool Crouched { get; private set; }
    public bool OnLadder => _ladder is not null;
    public bool Grounded { get; private set; }
    public bool Power { get; private set; }
    /// <summary>The generator runs. Before that, what power there is comes from the last of the batteries.</summary>
    public bool Started { get; private set; }
    /// <summary>The first ride down uses up the batteries.</summary>
    public bool PowerFails { get; set; } = true;
    public float Height => Crouched ? Person.Crouched : Person.Height;
    public string Said { get; private set; } = "";

    /// <param name="running">Whether the generator runs. Without a word it does so in a working station.</param>
    public Visit(Facility f, bool power = true, bool? running = null)
    {
        (_f, Person, Power, Started) = (f, f.Recipe.Person, power, power && (running ?? f.Recipe.Works));
        foreach (var p in f.Parts)
            if (p.Move is null) _fixed.Add(p.Solid, p.At);
            else { var m = _movers[p.Name] = new(p); m.Soup.Add(p.Solid); }
        Facility.AddPlaces(f.Plan, _fixed);
        foreach (var w in f.Plan.Ways.Where(w => w.HasLeaves && w.State is "open" or "broken")) _open.Add(w.Id);
        if (f.Plan.Sea is { } sea) { Arrive(sea); return; }
        _fixed.Add(Facility.GroundOf(f.Plan, 60));
        _car = _movers["lift_a_car"];
        // Outside the lift house, looking at its door.
        var door = f.Plan.Buildings[0].Door;
        Feet = Geo.Flat(door.At + Compass.Flat(door.Facing) * 2.9f, 0.05f);
    }

    public void Put(Vector3 feet) { Feet = feet; _ladder = null; _fall = 0; Swims = false; }

    /// <summary>Where a moving part is now.</summary>
    public Vector3 Where(Part p) => p.Move is null ? p.At : _movers[p.Name].At;
    /// <summary>How far something on a hinge has turned about its origin, in radians from +Z towards +X. 0 for everything else.</summary>
    public float TurnOf(Part p) => p.Move is null ? 0 : _movers[p.Name].Angle;
    public bool Lit(Lamp l) => l.State != "broken" && (l.Circuit == "emergency" ? !(Power && Started) : Power);
    public bool IsOpen(Way w) => !w.HasLeaves || (w.Heavy ? _movers.GetValueOrDefault(w.Id + "_leaf") is not { } leaf || leaf.Rest > leaf.Move.Max * 0.98f : _movers[w.Id + "_leaf_a"].Rest > 0.45f);
    public float CarHeight => _car?.At.Y ?? 0;
    public bool CarMoves => _car is not null && MathF.Abs(_car.Rest - _car.Goal) > 0.001f;

    /// <summary>The room somebody is in, or null in the open.</summary>
    public Room? Room => Swims ? null : RoomAt(Feet);
    public Room? RoomAt(Vector3 feet)
    {
        var flat = new Vector2(feet.X, feet.Z);
        return _f.Plan.Rooms.Where(r => feet.Y > r.Floor - 0.8f && feet.Y < r.Ceiling - 0.2f && r.Holds(flat)).OrderBy(r => r.Kind == RoomKind.Shaft ? 1 : 0).FirstOrDefault()
            ?? _f.Plan.Ways.Where(w => w.Walkable && feet.Y > w.Bottom - 0.3f && feet.Y < w.Top && Vector2.Distance(w.At, flat) < w.Width / 2 + 0.3f).Select(w => w.A.Kind == RoomKind.Shaft ? w.B : w.A).FirstOrDefault();
    }

    // ---------------------------------------------------------------- things to operate

    /// <summary>What the E key would do here, in words, or null.</summary>
    public string? Offer() => Find()?.Text;
    public void Use() { if (Find() is { } o) o.Do(); }
    /// <summary>What the Q key would do: only in the lift, which has two ways to go.</summary>
    public string? OfferUp() => InCar() && Power && Next(-1) is { } stop ? "ride up to " + Floor(stop) : null;
    public void UseUp() { if (InCar() && Power && Next(-1) is { } stop) Ride(stop.Height); }

    /// <summary>The stop above (-1) or below (1) the one the car stands at or rides to, or null at the end.</summary>
    private Stop? Next(int step)
    {
        var stops = _f.Plan.Lift.Stops;
        float goal = _f.Plan.Lift.Bottom.Y + _car!.Goal;
        int here = Array.IndexOf(stops, stops.MinBy(s => MathF.Abs(s.Height - goal)));
        return stops.ElementAtOrDefault(here + step);
    }
    private static string Floor(Stop s) => s.Room.Level == 0 ? "the ground" : $"floor {s.Room.Level}";

    private (string Text, Action Do)? Find()
    {
        var hand = Feet + Vector3.UnitY * 1.1f;
        if (_ladder is not null) return ("let go", () => { _ladder = null; });
        if (Swims) return WayIn();
        if (InCar()) return !Power ? ("the lift has no power", () => { }) : Next(1) is { } stop ? ("ride down to " + Floor(stop), () => Ride(stop.Height)) : ("this is the lowest stop", () => { });
        // Of two pumps side by side the one that still has something to do comes first.
        foreach (var c in _f.Plan.Controls.Where(c => Vector3.Distance(c.At, hand) <= 1.7f).OrderBy(c => PumpIsDone(c) ? 1 : 0).ThenBy(c => Vector3.Distance(c.At, hand)))
        {
            // Not through the wall it hangs on.
            if (Vector3.Dot(hand - c.At, Compass.Vector(c.Facing)) < 0) continue;
            if (c.Kind == "switch") return Started ? ("the generator runs", () => { }) : ("start the generator", () => { Power = Started = true; Said = _car is null ? "The generator runs. Lamps, pumps and locked doors have power." : "The generator runs. Lamps, lift and locked doors have power."; });
            if (c.Kind == "button") return Power ? ("call the lift", () => Ride(c.At.Y - 1.25f)) : ("the lift has no power", () => { });
            if (c.Kind == "pump") return PumpOffer(c);
            // A handle is only in reach from its own side.
            if (Room == _f.Plan.Ways.First(w => w.Id == c.Works).Release) return ("open by hand", () => OpenUp(_f.Plan.Ways.First(w => w.Id == c.Works)));
        }
        foreach (var l in _f.Plan.Climbs.Where(l => !l.Lift)) if (Vector2.Distance(new(l.Top.X, l.Top.Z), new(Feet.X, Feet.Z)) < 1.3f && MathF.Abs(Feet.Y - l.Top.Y) < 0.4f) return ("climb down", () => { _ladder = l; Feet = Stand(l) with { Y = l.Top.Y - 0.1f }; });
        var door = _f.Plan.Ways.Where(w => w.HasLeaves && w.Kind != WayKind.Landing && w.State != "broken").Select(w => (Way: w, Far: Vector3.Distance(Geo.Flat(w.At, w.Bottom + 1.1f), hand))).Where(d => d.Far < 2.2f).OrderBy(d => d.Far).Select(d => d.Way).FirstOrDefault();
        if (HideOffer(hand, door) is { } hide) return hide;
        if (door is null) return null;
        if (IsEscape(door)) return ("go out as a diver", () => Dive(door));
        if (Refused(door) is { } no) return (no, () => { });
        if (_open.Contains(door.Id)) return ("shut the door", () => _open.Remove(door.Id));
        if (door.Circuit is not null && !Power) return Room == door.Release ? ("open by hand", () => OpenUp(door)) : ("this door needs power", () => { });
        return (door.Heavy ? "turn the wheel" : "open the door", () => OpenUp(door));
    }

    /// <summary>Sends the lift to the stop that is nearest to this height. Only with power.</summary>
    public void Ride(float height) { if (Power && _car is not null) _car.Goal = _f.Plan.Lift.Stops.MinBy(s => MathF.Abs(s.Height - height))!.Height - _f.Plan.Lift.Bottom.Y; }
    /// <summary>Opens a door as if somebody had done it, if that is possible from this room.</summary>
    public bool Open(Way w) { if (w.Circuit is not null && !Power && Room != w.Release || Refused(w) is not null) return false; OpenUp(w); return true; }
    public void Start() => Power = Started = true;
    public void SetPower(bool on) => (Power, Started) = (on, on);

    private bool InCar() { if (_car is null) return false; var p = Feet - _car.At; return MathF.Abs(p.X) < Builder.CarHalf && MathF.Abs(p.Z) < Builder.CarHalf && p.Y is > -0.3f and < 2.5f; }

    // ---------------------------------------------------------------- time

    public void Step(Wish wish, float time)
    {
        // Short steps, so that nobody goes through a wall.
        int parts = Math.Max(1, (int)MathF.Ceiling(time / 0.017f));
        for (int i = 0; i < parts; i++) Small(wish, time / parts);
    }

    private void Small(Wish wish, float time)
    {
        if (_f.Plan.Sea is null) MoveThings(time); else MoveSunken(time);
        if (Swims) { Swim(wish, time); return; }
        if (_ladder is not null) { Climb(wish, time); return; }
        // Nobody stands up under a low ceiling.
        if (wish.Crouch && Person.Crouched > 0) Crouched = true;
        else if (Crouched && Free(Feet, Person.Height)) Crouched = false;

        var way = wish.Way;
        if (way.LengthSquared() > 1) way = Vector2.Normalize(way);
        if (!wish.PassBy && Grab(way)) return;
        var before = Feet;
        Feet += Geo.Flat(way * (Crouched ? WalkSpeed * 0.5f : wish.Run ? RunSpeed : WalkSpeed) * time, 0);
        _fall = MathF.Min(_fall + Gravity * time, 25);
        Feet -= Vector3.UnitY * _fall * time;
        Grounded = Collide();
        if (Grounded) _fall = 0;
        // Down a slope one stays on the floor instead of hopping.
        else if (_fall < 1)
        {
            var kept = Feet;
            Feet -= Vector3.UnitY * 0.12f;
            if (Collide()) { Grounded = true; _fall = 0; } else Feet = kept;
        }
        // The low vents are entered by whoever walks into them.
        if (!Crouched && Person.Crouched > 0 && way.LengthSquared() > 0.01f && Vector2.Distance(new(before.X, before.Z), new(Feet.X, Feet.Z)) < WalkSpeed * time * 0.2f)
        {
            var ahead = Feet + Geo.Flat(way * 0.35f, 0);
            if (Free(ahead, Person.Crouched) && !Free(ahead, Person.Height)) Crouched = true;
        }
        if (_f.Plan.Sea is not null) { KeepDry(before); return; }
        // Fallen out of the world, below the lowest floor.
        if (Feet.Y < _f.Plan.Rooms.Min(r => r.Floor) - 20) Put(Geo.Flat(_f.Plan.Buildings[0].Door.At, 0.3f));
    }

    private bool Collide()
    {
        var feet = Feet;
        float r = Person.Width / 2;
        bool stands = _fixed.Push(ref feet, r, Height);
        foreach (var m in _movers.Values)
        {
            var local = m.Into(feet);
            if (MathF.Abs(local.X) > 5 || MathF.Abs(local.Z) > 5 || MathF.Abs(local.Y) > 5) continue;
            stands |= m.Soup.Push(ref local, r, Height);
            feet = m.Out(local);
        }
        Feet = feet;
        return stands;
    }

    private bool Free(Vector3 feet, float height)
    {
        float r = Person.Width / 2;
        bool Clear(Soup s, Vector3 at) => s.Closest(at + Vector3.UnitY * (r + 0.06f), height - 2 * r, r) >= r - 0.02f;
        return Clear(_fixed, feet) && _movers.Values.All(m => Clear(m.Soup, m.Into(feet)));
    }

    private static float Toward(float from, float to, float by) => MathF.Abs(to - from) <= by ? to : from + MathF.Sign(to - from) * by;

    private void MoveThings(float time)
    {
        bool inside = InCar(), moved = CarMoves;
        // The doors at all stops have to be shut before it leaves. A ride that has begun is always finished, so nobody hangs between floors.
        var landings = _f.Plan.Ways.Where(w => w.Kind == WayKind.Landing).ToList();
        if (moved && landings.All(w => _movers[w.Id + "_leaf_a"].Rest < 0.01f))
        {
            float was = _car!.Rest;
            _car.Rest = Toward(_car.Rest, _car.Goal, _f.Plan.Lift.Speed * time);
            if (inside) Feet += Vector3.UnitY * (_car.Rest - was);
            if (!CarMoves && _car.At.Y < -1 && inside && PowerFails && !Started && Power) { Power = false; Said = "The power is gone. The generator is somewhere down here, and the ladder needs no power."; }
        }
        foreach (var w in _f.Plan.Ways.Where(w => w.HasLeaves))
        {
            bool open = w.Kind == WayKind.Landing ? !CarMoves && MathF.Abs(_car!.At.Y - w.Bottom) < 0.05f : _open.Contains(w.Id);
            Slide(w, open, time);
        }
    }

    /// <summary>The two leaves of an ordinary door. Broken ones stay where they are.</summary>
    private void Slide(Way w, bool open, float time)
    {
        for (int leaf = 0; leaf < 2; leaf++)
        {
            var m = _movers[$"{w.Id}_leaf_{(char)('a' + leaf)}"];
            m.Goal = w.State == "broken" ? m.Move.Rest : open ? m.Move.Max : 0;
            m.Rest = Toward(m.Rest, m.Goal, DoorSpeed * time);
        }
    }

    // ---------------------------------------------------------------- ladders

    /// <summary>Where somebody hangs on a ladder: in front of it, so that the body just clears the wall.</summary>
    private static Vector3 Stand(Climb l) => l.Bottom - Compass.Vector(l.Facing) * 0.5f;

    /// <summary>Whoever walks towards a ladder from its front takes hold of it.</summary>
    private bool Grab(Vector2 way)
    {
        foreach (var l in _f.Plan.Climbs.Where(l => !l.Lift))
        {
            var facing = Compass.Flat(l.Facing);
            if (way.Length() < 0.3f || Vector2.Dot(way, facing) < way.Length() * 0.7f) continue;
            var to = new Vector2(l.Bottom.X - Feet.X, l.Bottom.Z - Feet.Z);
            float ahead = Vector2.Dot(to, facing), aside = MathF.Abs(Vector2.Dot(to, Compass.Flat(l.Facing + 1)));
            if (ahead is < 0.1f or > 0.75f || aside > 0.35f || Feet.Y < l.Bottom.Y - 0.3f || Feet.Y > l.Top.Y - 0.4f) continue;
            _ladder = l;
            Feet = Stand(l) with { Y = MathF.Max(Feet.Y, l.Bottom.Y + 0.02f) };
            _fall = 0; Crouched = false;
            return true;
        }
        return false;
    }

    private void Climb(Wish wish, float time)
    {
        var l = _ladder!;
        var facing = Compass.Vector(l.Facing);
        float up = wish.Up != 0 ? wish.Up : Math.Clamp(Vector2.Dot(wish.Way, Compass.Flat(l.Facing)) * 1.5f, -1, 1);
        if (Feet.Y >= l.Top.Y + 0.02f)
        {
            // Over the edge: straight on between the rails, until there is floor below.
            if (up < 0) { Feet = Stand(l) with { Y = l.Top.Y - 0.05f }; return; }
            if (up > 0) Feet += facing * (WalkSpeed * 0.6f * time);
            if (Vector3.Dot(Feet - l.Top, facing) > 0.5f) { _ladder = null; _fall = 0; }
            return;
        }
        Feet += Vector3.UnitY * (up * ClimbSpeed * time);
        if (Feet.Y > l.Top.Y + 0.03f) Feet = Feet with { Y = l.Top.Y + 0.03f };
        if (Feet.Y <= l.Bottom.Y + 0.01f && up < 0) { Feet = Feet with { Y = l.Bottom.Y + 0.01f }; _ladder = null; _fall = 0; }
        // The proof wants to know if something is in the way.
        var hang = Feet;
        _fixed.Push(ref hang, Person.Width / 2, Height);
        if (Vector3.Distance(hang, Feet) > 0.03f) Blocked = true;
    }

    /// <summary>Something stuck out into a ladder.</summary>
    public bool Blocked { get; private set; }
}
