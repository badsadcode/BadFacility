using System.Numerics;

namespace BadFacility.Core;

/// <summary>The proof for a sunken station on its finished collision mesh: the same questions as underground, plus water, wheels and airlocks.</summary>
public static class SunkenWalkProof
{
    public static List<Check> Run(Facility f)
    {
        var checks = new List<Check>();
        void Say(string id, string rule, bool ok, string detail) => checks.Add(new(id, rule, ok, detail));
        var (plan, map, person, sea) = (f.Plan, f.Map, f.Recipe.Person, f.Plan.Sea!);
        if (map.Nearest(Sea.Arrival(plan).At) is not { } start) { Say("mesh_reach", "One can stand beside the boat", false, "no floor there"); return checks; }

        var missed = new List<string>();
        foreach (var c in plan.Climbs) if (map.Links.All(l => l.Climb != c)) missed.Add(c.Id + " leads nowhere");
        var all = map.Reach([start], person, true).Keys.ToHashSet();
        var there = all.Select(s => map.At(s)!.Value.Room).ToHashSet();
        missed.AddRange(plan.Rooms.Where(r => !there.Contains(r.Index)).Select(r => r.Id));
        Say("mesh_reach", "On the finished mesh, every room can be reached from the dock once the pumps have run", missed.Count == 0, missed.Count == 0 ? $"{all.Count} squares" : string.Join(", ", missed));

        // Backwards from both ways out: whoever cannot get there without power is trapped.
        var stuck = new List<string>();
        var into = new Dictionary<Spot, List<Spot>>();
        foreach (var s in all) foreach (var (to, _) in map.Steps(s, person, false)) { if (!into.TryGetValue(to, out var list)) into[to] = list = []; list.Add(s); }
        foreach (var (name, room) in new[] { ("the dock", sea.Dock.Room), ("the diver's lock", sea.Escape) })
        {
            var free = all.Where(s => WalkProof.InRoom(f, s, room)).ToHashSet();
            var queue = new Queue<Spot>(free);
            while (queue.TryDequeue(out var at)) foreach (var from in into.GetValueOrDefault(at) ?? []) if (free.Add(from)) queue.Enqueue(from);
            if (all.FirstOrDefault(s => !free.Contains(s)) is var lost && free.Count < all.Count) stuck.Add($"{all.Count - free.Count} squares without a way to {name}, one at {map.Point(lost)}");
        }
        Say("mesh_trapped", "On the finished mesh, one gets from every square to both ways out without power", stuck.Count == 0, stuck.Count == 0 ? "dock and diver's lock" : string.Join("; ", stuck));

        var blocked = plan.Fixtures.Where(x => x.Kind == "stairs").Select(x => x.Room).Distinct().Where(r => !WalkProof.StairsWork(f, r)).Select(r => r.Id).ToList();
        Say("mesh_stairs", "All stairs can be walked from the floor to their upper end", blocked.Count == 0, blocked.Count == 0 ? "without ladders" : "not in " + string.Join(", ", blocked));

        // What walks around: from one room of its round through all doors of all others, without a ladder.
        var rounds = SunkenProof.Rounds(plan);
        var narrow = new List<string>();
        var who = SunkenProof.Stalker;
        foreach (var round in rounds)
        {
            var from = map.All.Where(s => WalkProof.InRoom(f, s, round[0]) && map.Holds(map.At(s)!.Value, who)).ToList();
            var can = map.Reach(from, who, false, false).Keys.Select(s => map.At(s)!.Value).ToList();
            var ways = can.Select(s => s.Way).ToHashSet();
            var rooms = can.Where(s => s.Way < 0).Select(s => s.Room).ToHashSet();
            narrow.AddRange(round.Where(r => !rooms.Contains(r.Index)).Select(r => r.Id));
            narrow.AddRange(plan.Ways.Where(w => w.B is not null && w.Kind != WayKind.Window && w.Circuit is null && w.Width > who.Width && w.Height > who.Height && round.Contains(w.A) && round.Contains(w.B) && w.Level == sea.Main && !ways.Contains(w.Index)).Select(w => w.Id));
        }
        Say("mesh_stalker", "On the finished mesh, with furniture and open doors, what hunts there gets through its whole round", narrow.Count == 0, narrow.Count == 0 ? $"{rounds.Sum(r => r.Count)} rooms and corridors" : string.Join(", ", narrow));

        // One has to be able to step into what one hides in.
        var shut = sea.Hides.Where(h => !all.Any(s => Vector3.Distance(map.Point(s), Geo.Flat(h.At + Compass.Flat(h.Facing) * 1.1f, h.Room.Floor)) < 0.6f) || map.Soup.Closest(Geo.Flat(h.At + Compass.Flat(h.Facing) * 0.36f, h.Room.Floor + person.Width / 2 + 0.03f), person.Height - person.Width, 1) < person.Width / 2 - 0.02f).Select(h => h.Id).ToList();
        Say("mesh_hide", "One can walk up to every hiding place, and a body fits in", shut.Count == 0, shut.Count == 0 ? $"{sea.Hides.Count} of them" : string.Join(", ", shut));

        // The pool is open below. For this question somebody puts a lid on it.
        var closed = new Soup();
        foreach (var part in f.Parts) { var p0 = part; float gone = p0.Move is { } m && plan.Ways.Any(w => w.Id == m.Works && w.B is not null) ? m.Max : 0; closed.Add(p0.Solid, p => p0.Placed(p, gone)); }
        Facility.AddPlaces(plan, closed);
        if (sea.Dock.Kind == "pool") { var lid = new Solid(); var a = sea.Dock.Opening.Grow(0.1f); float y = sea.Dock.Room.Floor - 0.5f; lid.Quad(new(a.X0, y, a.Z0), new(a.X1, y, a.Z0), new(a.X1, y, a.Z1), new(a.X0, y, a.Z1), Vector3.UnitY); closed.Add(lid); }
        var leak = WalkProof.Leaks(f, closed);
        Say("mesh_closed", "No gap in the collision mesh but the pool", leak is null, leak ?? "no ray got out");

        var tour = Tour(f);
        Say("walked", $"A body {person.Width:0.00} m wide and {person.Height:0.00} m tall comes from the boat, pumps the station out, visits every room and leaves by the diver's lock", tour.Trouble is null, tour.Trouble ?? $"{tour.Metres:0} m in {tour.Seconds / 60:0} min");
        return checks;
    }

    /// <summary>
    /// From the boat to the generator, in the dark and through no more than a metre of water. Then to one pump after the other, each time
    /// waiting until the water is gone. Then to every room, and at last, without power, to the other way out.
    /// </summary>
    public static WalkProof.Trip Tour(Facility f)
    {
        var (plan, map, sea) = (f.Plan, f.Map, f.Plan.Sea!);
        var visit = new Visit(f, power: false);
        var walker = new Walker(f, visit) { Dry = s => map.At(s) is not { Room: >= 0 } q || visit.Depth(plan.Rooms[q.Room], q.Y) <= Sea.Wade };
        bool Use(Control c)
        {
            var at = WalkProof.Before(c);
            if (!walker.Go(s => Vector3.Distance(map.Point(s) with { Y = at.Y }, at) < 0.75f && MathF.Abs(map.Point(s).Y - at.Y) < 0.6f, c.Id)) return false;
            visit.Use();
            return true;
        }
        if (!Use(plan.Controls.First(c => c.Kind == "switch"))) return walker.Trip();
        if (!visit.Started) return walker.Trip($"the generator does not start, but: {visit.Offer()}");
        foreach (var s in sea.Order)
        {
            if (!Use(s.Pump!)) return walker.Trip();
            if (!visit.Pumping(s)) return walker.Trip($"the pump of {s.Id} does not start, but: {visit.Offer()}");
            if (!walker.Until(() => visit.LevelOf(s) is null, 90, () => default, $"waiting for {s.Id} to run dry")) return walker.Trip();
        }
        while (walker.Todo.Count > 0) if (!walker.Go(s => walker.Todo.Any(r => WalkProof.InRoom(f, s, r)), string.Join(", ", walker.Todo.Select(r => r.Id)))) return walker.Trip();
        if (!walker.Go(s => WalkProof.InRoom(f, s, plan.Prize!), plan.Prize!.Id)) return walker.Trip();
        visit.SetPower(false);
        if (!walker.Go(s => WalkProof.InRoom(f, s, sea.Escape), "the diver's lock")) return walker.Trip();
        return walker.Trip(visit.Blocked ? "something sticks out into a ladder" : null);
    }
}
