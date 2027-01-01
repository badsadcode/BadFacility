using System.Numerics;

namespace BadFacility.Core;

/// <summary>
/// What is different on the sea bed: doors with wheels that take their time, airlocks, water and the pumps against it.
/// Water does not flow here. A section keeps its level until its pump runs; a game may do better with the volumes in the data.
/// </summary>
public sealed partial class Visit
{
    /// <summary>Seconds in which a pump empties its section, however large it is.</summary>
    private const float PumpSeconds = 20;
    private readonly Dictionary<Section, float> _water = [];
    private readonly HashSet<Section> _pumping = [];
    private readonly HashSet<string> _shutHides = [];

    private void Arrive(Sea sea)
    {
        // There is no last ride on batteries here: either the generator runs, or it is dark.
        Power = Started;
        foreach (var s in sea.Sections) if (s.Water is { } w) _water[s] = w;
        if (sea.Dock.Kind == "pool")
        {
            // Somebody can step onto the boat, which the game brings along.
            var boat = _f.Recipe.Boat;
            bool alongX = sea.Dock.Facing % 2 == 0;
            var hull = new Solid();
            hull.Box(Area.Around(new(sea.Dock.At.X, sea.Dock.At.Z), alongX ? boat.Length * 0.9f : boat.Width * 0.6f, alongX ? boat.Width * 0.6f : boat.Length * 0.9f), sea.Dock.At.Y, sea.Dock.At.Y + boat.Height / 2 - 0.1f);
            _fixed.Add(hull);
        }
        Feet = Sea.Arrival(_f.Plan).At + Vector3.UnitY * 0.02f;
    }

    /// <summary>How high the water stands in a section now, or null if it is dry.</summary>
    public float? LevelOf(Section s) => _water.TryGetValue(s, out float w) ? w : null;
    public bool Pumping(Section s) => _pumping.Contains(s);
    /// <summary>How deep the water is over this height in a room.</summary>
    public float Depth(Room? room, float y) => room is not null && _f.Plan.Sea is { } sea && LevelOf(sea.Of(room)) is { } w ? MathF.Max(0, w - y) : 0;

    /// <summary>Why a door does not open now, in words, or null if it does.</summary>
    private string? Refused(Way w)
    {
        if (_f.Plan.Sea is null) return null;
        if (w.B is null) return w.Id == "hatch_escape" ? "the sea is behind this hatch: a diver leaves here" : "the boat lies behind this hatch";
        return Depth(w.A, w.Bottom) > Sea.Wade || Depth(w.B, w.Bottom) > Sea.Wade ? "the water behind it holds it shut" : null;
    }

    /// <summary>Opens a door. In an airlock the other door has to shut first.</summary>
    private void OpenUp(Way w)
    {
        _open.Add(w.Id);
        foreach (var a in _f.Plan.Sea?.Airlocks ?? []) if (a.Inner == w) _open.Remove(a.Outer.Id); else if (a.Outer == w) _open.Remove(a.Inner.Id);
    }

    private (string Text, Action Do) PumpOffer(Control c)
    {
        var section = _f.Plan.Sea!.Sections.First(s => s.Pump == c);
        if (LevelOf(section) is null) return ("this section is dry", () => { });
        if (!Power) return ("the pump has no power", () => { });
        return _pumping.Contains(section) ? ("the pump runs", () => { }) : ("start the pump", () => { _pumping.Add(section); Said = "The pump runs. Listen to the water going."; });
    }

    /// <summary>The doors of a locker, if it is nearer than the nearest door.</summary>
    private (string Text, Action Do)? HideOffer(Vector3 hand, Way? door)
    {
        float most = door is null ? 1.3f : MathF.Min(1.3f, Vector3.Distance(Geo.Flat(door.At, door.Bottom + 1.1f), hand));
        var hide = _f.Plan.Sea?.Hides.Where(h => h.Kind == "locker" && MathF.Abs(h.Room.Floor + 1.1f - hand.Y) < 1 && Vector2.Distance(h.At + Compass.Flat(h.Facing) * 0.35f, new(hand.X, hand.Z)) < most).FirstOrDefault();
        if (hide is null) return null;
        return _shutHides.Contains(hide.Id) ? ("push the locker open", () => _shutHides.Remove(hide.Id)) : ("pull the locker shut", () => _shutHides.Add(hide.Id));
    }

    private void MoveSunken(float time)
    {
        var sea = _f.Plan.Sea!;
        foreach (var w in _f.Plan.Ways.Where(w => w.HasLeaves))
        {
            bool open = _open.Contains(w.Id);
            if (!w.Heavy) { Slide(w, open, time); continue; }
            if (_movers.GetValueOrDefault(w.Id + "_leaf") is not { } m) continue; // a collar, whose lid belongs to the boat
            // Never both doors of an airlock.
            if (open && sea.Airlocks.FirstOrDefault(a => a.Inner == w || a.Outer == w) is { } lockOf && _movers.GetValueOrDefault((lockOf.Inner == w ? lockOf.Outer : lockOf.Inner).Id + "_leaf") is { Rest: > 0.001f }) continue;
            m.Goal = open ? m.Move.Max : 0;
            m.Rest = Toward(m.Rest, m.Goal, m.Move.Max / Sea.WheelSeconds * time);
        }
        foreach (var m in _movers.Values.Where(m => m.Move.Turns && sea.Hides.Any(h => h.Id == m.Move.Works)))
        {
            m.Goal = _shutHides.Contains(m.Move.Works) ? 0 : m.Move.Max;
            m.Rest = Toward(m.Rest, m.Goal, 2.5f * time);
        }
        if (!Power) return;
        foreach (var s in _pumping.ToList())
        {
            _water[s] -= (s.Water!.Value - s.Bottom) / PumpSeconds * time;
            if (_water[s] > s.Bottom) continue;
            _water.Remove(s); _pumping.Remove(s);
            Said = "Dry. The doors there open again.";
        }
    }

    /// <summary>One wades, but does not swim: whoever would get in too deep stays where they were. Out of the pool one is helped back.</summary>
    private void KeepDry(Vector3 before)
    {
        var dock = _f.Plan.Sea!.Dock.Room;
        if (Feet.Y < dock.Floor - 0.9f && _f.Plan.Sea.Dock.Opening.Grow(0.2f).Holds(new Vector2(Feet.X, Feet.Z)) && _f.Plan.Sea.Dock.Kind == "pool") { Put(Sea.Arrival(_f.Plan).At); Said = "Cold. Back out of the pool."; return; }
        if (Feet.Y < _f.Plan.Rooms.Min(r => r.Floor) - 5) { Put(Sea.Arrival(_f.Plan).At); return; }
        float deep = Depth(Room, Feet.Y);
        if (deep <= Sea.Wade || deep <= Depth(RoomAt(before), before.Y) + 0.0001f) return;
        Feet = before; _fall = 0;
        Said = "The water is too deep here. Somewhere there is a pump.";
    }
}
