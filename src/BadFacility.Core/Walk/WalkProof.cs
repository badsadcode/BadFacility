using System.Numerics;

namespace BadFacility.Core;

/// <summary>
/// The proof once more, on the finished collision mesh. The walking map answers who can go where. Then a body of the real size walks,
/// rides and climbs through the whole place.
/// </summary>
public static class WalkProof
{
    public static List<Check> Run(Facility f)
    {
        var checks = new List<Check>();
        void Say(string id, string rule, bool ok, string detail) => checks.Add(new(id, rule, ok, detail));
        var (plan, map, person) = (f.Plan, f.Map, f.Recipe.Person);
        var rooms = plan.Rooms.Where(r => r.Kind != RoomKind.Shaft).ToList();
        if (Outside(f, 0) is not { } main || Outside(f, 1) is not { } hut) { Say("mesh_reach", "One can stand in front of both entrances", false, "no floor there"); return checks; }

        var missed = new List<string>();
        if (map.Links.Count != plan.Climbs.Count(c => !c.Lift) + plan.Lift.Stops.Length - 1) missed.Add("a ladder or lift leads nowhere");
        var all = new HashSet<Spot>();
        foreach (var start in new[] { main, hut })
        {
            var reach = map.Reach([start], person, true);
            all.UnionWith(reach.Keys);
            var there = reach.Keys.Select(s => map.At(s)!.Value.Room).ToHashSet();
            missed.AddRange(rooms.Where(r => !there.Contains(r.Index)).Select(r => $"{r.Id} from {(start == main ? "the lift house" : "the ladder hut")}"));
        }
        if (!all.Any(s => map.Levels[s.Level].Name.EndsWith("gallery"))) missed.Add("the catwalk");
        Say("mesh_reach", "On the finished mesh, every room can be reached from each way in", missed.Count == 0, missed.Count == 0 ? $"{all.Count} squares" : string.Join(", ", missed));

        // Backwards from the hut: whoever cannot get there without power is trapped. The lift house has its own door.
        var into = new Dictionary<Spot, List<Spot>>();
        foreach (var s in all) foreach (var (to, _) in map.Steps(s, person, false)) { if (!into.TryGetValue(to, out var list)) into[to] = list = []; list.Add(s); }
        var free = new HashSet<Spot> { main, hut };
        var queue = new Queue<Spot>(free);
        while (queue.TryDequeue(out var at)) foreach (var from in into.GetValueOrDefault(at) ?? []) if (free.Add(from)) queue.Enqueue(from);
        // The lift car hangs at both ends on the map. Without power its upper end belongs to the lift house.
        var stuck = all.Where(s => !free.Contains(s)).ToList();
        Say("mesh_trapped", "On the finished mesh, one gets out of every square without power", stuck.Count == 0, stuck.Count == 0 ? "by ladder" : $"{stuck.Count} squares, one at {map.Point(stuck[0])}");

        // A ladder beside them would hide from the rules above that nobody gets onto the stairs.
        var blocked = plan.Fixtures.Where(x => x.Kind == "stairs").Select(x => x.Room).Distinct().Where(r => !StairsWork(f, r)).Select(r => r.Id).ToList();
        Say("mesh_stairs", "All stairs can be walked from the floor to their upper end", blocked.Count == 0, blocked.Count == 0 ? "without ladders" : "not in " + string.Join(", ", blocked));

        var narrow = new List<string>();
        var hall = plan.Room("generator_hall");
        foreach (var e in f.Recipe.Enemies)
        {
            var from = map.All.Where(s => map.At(s) is { } q && q.Room == hall.Index && q.Way < 0 && s.Level == 1 && map.Holds(q, e)).ToList();
            if (from.Count == 0) { narrow.Add($"{e.Name} does not fit into the hall"); continue; }
            var ways = map.Reach(from, e, false, false).Keys.Select(s => map.At(s)!.Value.Way).ToHashSet();
            // With every door open. A broken door is as wide as its leaves leave it, and Builder.RestOf leaves 2 m.
            foreach (var w in plan.WaysOf(hall).Where(w => w.Walkable && w.Circuit is null && w.Width >= e.Width && w.Height >= e.Lowest)) if (!ways.Contains(w.Index)) narrow.Add($"{e.Name} does not fit through {w.Id}");
        }
        Say("mesh_enemies", "Each enemy fits through the ways that the plan promises", narrow.Count == 0, narrow.Count == 0 ? string.Join(", ", f.Recipe.Enemies.Select(e => e.Name)) : string.Join(", ", narrow));

        var leak = Leaks(f, map.Soup);
        Say("mesh_closed", "No gap in the collision mesh", leak is null, leak ?? "no ray got out");
        var tour = Tour(f);
        Say("walked", $"A body {person.Width:0.00} m wide and {person.Height:0.00} m tall rides down, visits every room and climbs out", tour.Trouble is null, tour.Trouble ?? $"{tour.Metres:0} m in {tour.Seconds:0} s");
        return checks;
    }

    /// <summary>Whether the upper end of each flight and all ways of the room hang together, without leaving the room and without ladders.</summary>
    private static bool StairsWork(Facility f, Room r)
    {
        var (plan, map) = (f.Plan, f.Map);
        var doors = plan.WaysOf(r).Where(w => w.Walkable).Select(w => w.Index).ToHashSet();
        var inside = map.All.Where(s => map.At(s) is { } q && (q.Room == r.Index || doors.Contains(q.Way))).ToHashSet();
        var goals = doors.Select(d => inside.Where(s => map.At(s)!.Value.Way == d).ToList()).ToList();
        foreach (var x in plan.Fixtures.Where(x => x.Room == r && x.Kind == "stairs"))
        {
            float run = x.Facing % 2 == 0 ? x.Foot.Width : x.Foot.Length;
            var top = Geo.Flat(x.Foot.Middle + Compass.Flat(x.Facing) * (run / 2 + 0.6f), r.Floor + x.Above + x.Height);
            goals.Add([.. inside.Where(s => Vector3.Distance(map.Point(s), top) < 0.6f)]);
        }
        if (goals.Any(g => g.Count == 0)) return false;
        var found = new HashSet<Spot> { goals[0][0] };
        var queue = new Queue<Spot>(found);
        while (queue.TryDequeue(out var at)) foreach (var (to, _) in map.Steps(at, f.Recipe.Person, power: true, climbs: false)) if (inside.Contains(to) && found.Add(to)) queue.Enqueue(to);
        return goals.All(g => g.Any(found.Contains));
    }

    private static Spot? Outside(Facility f, int building)
    {
        var door = f.Plan.Buildings[building].Door;
        return f.Map.Nearest(Geo.Flat(door.At + Compass.Flat(door.Facing) * 2.9f, 0));
    }

    /// <summary>
    /// Looks from inside the rooms in many directions. A line that ends on the back of a triangle, or nowhere, has found a gap.
    /// </summary>
    public static string? Leaks(Facility f, Soup soup)
    {
        var rng = Rng.For(f.Recipe.Seed, "leaks");
        foreach (var r in f.Plan.Rooms.Where(r => r.Level >= 1))
        {
            // From the middle of squares, away from machines and props.
            var squares = r.Cells.Where(c => Enumerable.Range(-1, 3).All(dx => Enumerable.Range(-1, 3).All(dz => r.At(c.Key.X + dx, c.Key.Z + dz) == Cell.Full))).Select(c => c.Key).OrderBy(c => c.X).ThenBy(c => c.Z).ToList();
            var full = f.Plan.Fixtures.Where(x => x.Room == r && x.Kind is not ("ring" or "bridge" or "perch")).Select(x => x.Foot).Concat(f.Plan.Places.Where(p => p.Room == r).Select(p => p.Foot)).ToList();
            squares = [.. squares.Where(c => !full.Any(a => a.Grow(0.1f).Holds(new Vector2(c.X, c.Z) * Compass.Square)))];
            if (r.Id == "lift_shaft") continue; // the car fills it
            for (int i = 0; i < 90; i++)
            {
                var (x, z) = rng.Pick(squares);
                var from = new Vector3(x * Compass.Square + rng.Between(-0.2f, 0.2f), r.Floor + rng.Between(0.2f, r.Height - 0.2f), z * Compass.Square + rng.Between(-0.2f, 0.2f));
                if (soup.Closest(from, 0.001f, 0.4f) < 0.4f) continue; // it may be inside a piece of rubble
                float turn = rng.Between(0, 2 * Geo.Pi), up = rng.Between(-1, 1), flat = MathF.Sqrt(1 - up * up);
                var way = new Vector3(Geo.Cos(turn) * flat, up, Geo.Sin(turn) * flat);
                var (far, front) = soup.Ray(from, way, 60);
                // A line that runs exactly through the edge of a box can slip in between its two faces. Those next to it do not.
                bool Slips((float Distance, bool Front) hit) => hit.Distance >= 60 ? r.Job != "ladder_shaft" : !hit.Front;
                if (Slips((far, front)) && !Slips(soup.Ray(from + new Vector3(0.004f, 0.003f, 0.005f), way, 60)) && !Slips(soup.Ray(from - new Vector3(0.004f, 0.003f, 0.005f), way, 60))) continue;
                if (far >= 60 && r.Job != "ladder_shaft") return $"a line from {r.Id} at {from} towards {way} never ends";
                if (far < 60 && !front) return $"a line from {r.Id} at {from} towards {way} meets the back of something after {far:0.00} m";
            }
        }
        return null;
    }

    public sealed record Trip(string? Trouble, float Metres, float Seconds, HashSet<Room> Visited);

    /// <summary>
    /// In by lift, then the power fails. To the generator, which starts everything again. Then the nearest room that is still missing, until
    /// none is. At last the power goes for good, and the way out is the ladder.
    /// </summary>
    public static Trip Tour(Facility f)
    {
        const float step = 1 / 60f;
        var (plan, map) = (f.Plan, f.Map);
        // Even where the generator runs, one day it will not.
        var visit = new Visit(f, running: false);
        var visited = new HashSet<Room>();
        float metres = 0, seconds = 0;
        string? trouble = null;
        var todo = plan.Rooms.Where(r => r.Kind != RoomKind.Shaft).ToHashSet();

        void Pass(Wish wish)
        {
            var was = visit.Feet;
            visit.Step(wish, step);
            seconds += step; metres += Vector3.Distance(was, visit.Feet);
            if (visit.Room is { } r) { visited.Add(r); todo.Remove(r); }
        }
        bool Until(Func<bool> done, float most, Func<Wish> wish, string what)
        {
            for (float t = 0; t < most; t += step) { if (done()) return true; Pass(wish()); }
            if (done()) return true;
            trouble = $"stuck {what} at {visit.Feet} in {visit.Room?.Id ?? "the open"}";
            return false;
        }
        bool Go(Func<Spot, bool> goal, string where)
        {
            if (map.Nearest(visit.Feet) is not { } start || map.Path(start, goal, visit.Person, visit.Power) is not { } path) { trouble = $"no way to {where} from {visit.Feet}"; return false; }
            var at = start;
            foreach (var (to, by) in path)
            {
                var p = map.Point(to);
                if (by is null)
                {
                    if (map.At(to)!.Value.Way is >= 0 and var w && plan.Ways[w] is { HasLeaves: true } door)
                    {
                        // The lift may have stayed at the other end.
                        if (door.Kind == WayKind.Landing) visit.Ride(door.Bottom);
                        else if (!visit.Open(door)) { trouble = $"{door.Id} does not open"; return false; }
                        if (!Until(() => visit.IsOpen(door), 25, () => default, $"before {door.Id}")) return false;
                    }
                    bool low = map.At(to)!.Value.Crouch || map.At(at)!.Value.Crouch;
                    Vector2 To() => new(p.X - visit.Feet.X, p.Z - visit.Feet.Z);
                    if (!Until(() => To().Length() < 0.12f && MathF.Abs(visit.Feet.Y - p.Y) < 0.5f, 3, () => { var d = To(); return new(d.Length() > 0.05f ? Vector2.Normalize(d) * MathF.Min(1, d.Length() * 6) : default, Crouch: low, PassBy: true); }, $"on the way to {where}")) return false;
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
        bool InRoom(Spot s, Room r) => map.At(s) is { } q && q.Room == r.Index && q.Way < 0;

        var lift = plan.Lift;
        var below = map.Links.First(l => l.Climb == lift).Bottom; // the first floor, because the links begin at the top
        if (!Go(s => s == below, "the lift")) return new(trouble, metres, seconds, visited);
        if (visit.Power) return new("the power did not fail", metres, seconds, visited);
        var panel = plan.Controls.First(c => c.Kind == "switch");
        if (!Go(s => Vector3.Distance(map.Point(s) with { Y = panel.At.Y }, panel.At) < 1.0f && s.Level == 1, "the generator")) return new(trouble, metres, seconds, visited);
        visit.Use();
        if (!visit.Started) return new($"the generator does not start, but: {visit.Offer()}", metres, seconds, visited);
        // The catwalk too, although it is no room.
        if (!Go(s => map.Levels[s.Level].Name.EndsWith("gallery") && map.At(s)!.Value.Y > plan.FloorBelow + Planner.DeckHeight - 0.1f, "the catwalk")) return new(trouble, metres, seconds, visited);
        while (todo.Count > 0) if (!Go(s => todo.Any(r => InRoom(s, r)), string.Join(", ", todo.Select(r => r.Id)))) return new(trouble, metres, seconds, visited);
        var prize = plan.Rooms.First(r => r.Roles.Contains("prize"));
        // Down again by lift or ladder, whichever is nearer, and then the lights go out for good.
        if (!Go(s => InRoom(s, prize), prize.Id)) return new(trouble, metres, seconds, visited);
        visit.SetPower(false);
        if (Outside(f, 1) is not { } end || !Go(s => s == end, "the open")) return new(trouble ?? "no way out", metres, seconds, visited);
        if (visit.Blocked) trouble = "something sticks out into a ladder";
        return new(trouble, metres, seconds, visited);
    }
}
