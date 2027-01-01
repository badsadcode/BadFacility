namespace BadFacility.Core;

/// <summary>
/// What makes a station medium or large. The rooms of a small one are planned first, on all storeys, and stay the heart of it. Only then every
/// storey gets wings: a corridor that leads away, with rooms on its sides, and often another corridor back. Lower storeys get more big halls too.
/// In this order the difficult part, stairs and ladders that fit together, is never harder than in a small station.
/// </summary>
public sealed partial class Planner
{
    /// <summary>For each size: wings on the first floor and on the others, the most rooms on each, and more big halls on each lower storey.</summary>
    private static readonly Dictionary<string, (int First, int Lower, int Rooms, int Halls)> Growth = new() { ["small"] = (0, 0, 0, 0), ["medium"] = (2, 2, 3, 1), ["large"] = (5, 4, 4, 2) };

    /// <summary>For each storey the rooms and corridors that wings may start from.</summary>
    private readonly Dictionary<int, List<Room>> _pools = [];

    /// <summary>Ends the heart of a storey. Locked rooms that nothing has asked for yet, because this time the seed wished for others, get their ways here.</summary>
    private void JoinLocked(List<Room> pool)
    {
        _pools[_level] = pool;
        foreach (var held in _plan.Rooms.Where(r => r.Level == _level && r.Kind == RoomKind.Room && _locks.ContainsKey(r.Id)).ToList())
        {
            if (!Group(pool[0]).Contains(held)) Join(_rng.Pick(pool), held, WayKind.Door, null, narrow: false, wide: false);
            if (!pool.Contains(held) && held.Job != _purpose.Prize.Job) pool.Add(held);
        }
    }

    private void Grow(List<Room> pool)
    {
        var growth = Growth[_recipe.Size];
        if (_level > 1)
            for (int i = _plan.Rooms.Count(r => r.Level == _level && r.Kind == RoomKind.Room && (r.Job == _purpose.Hall.Job || r.Job == _purpose.Racks.Job || r.Circular)) - 2; i < growth.Halls; i++)
                for (int go = 0; go < 3; go++)
                {
                    Room? hall = null;
                    if (!Trial(pool, () => hall = Somewhere(pool, parent => Space(_rng.Chance(0.5f) ? Big.Open : Big.Racks, parent, another: true)))) continue;
                    pool.Add(hall!);
                    break;
                }

        // Every kind of room comes once before any comes twice.
        var wishes = _purpose.Extras.Concat(_purpose.Sides).DistinctBy(w => w.Job).ToList();
        _rng.Shuffle(wishes);
        wishes = [.. wishes.OrderBy(w => _plan.Rooms.Any(r => r.Level == _level && r.Job == w.Job) ? 1 : 0)];
        int next = 0, wanted = _level == 1 ? growth.First : growth.Lower, built = 0;
        for (int go = 0; go < wanted * 4 && built < wanted; go++) if (Trial(pool, Wing)) built++;
        if (built * 2 < wanted) throw new Stuck("wings");

        void Wing()
        {
            var lane = Somewhere(pool, parent => Attach(parent, NewCorridor(3.6f), (17, 33), (MainCorridor, MainCorridor), parent.Kind == RoomKind.Corridor || _rng.Chance(0.5f) ? WayKind.Open : WayKind.Door));
            var wing = new List<Room>();
            for (int n = _rng.Whole(2, growth.Rooms); n > 0; n--)
            {
                var wish = wishes[next++ % wishes.Count];
                try { wing.Add(Attach(lane, NewRoom(wish.Job, FreeId(wish.Job)), wish.Along, wish.Across, WayKind.Door)); } catch (Stuck) { }
            }
            // A corridor to nowhere is no wing.
            if (wing.Count == 0) throw new Stuck("rooms in a wing");
            if (_rng.Chance(0.4f + 0.6f * _recipe.Loops)) JoinTo(_rng.Pick(wing), pool.Where(r => r.Kind == RoomKind.Room), 76);
            pool.Add(lane);
            pool.AddRange(wing);
        }
    }

    /// <summary>
    /// Builds something, and takes it away again if there is no space for it or if one could shoot too far through it. Otherwise one unlucky wing
    /// would cost the whole station. Whatever is built may only add rooms and ways, and rooms at the end of the pool.
    /// </summary>
    /// <param name="through">Asks only about lines through this hall, whose machine already stands in the way.</param>
    private bool Trial(List<Room> pool, Action build, Room? through = null)
    {
        int before = pool.Count, rooms = _plan.Rooms.Count, ways = _plan.Ways.Count;
        var counted = (_corridors, _doors, _vents);
        try
        {
            build();
            if (!(through is null ? Sight.TooLong(_plan, _level, rooms, PlanProof.LongestSight) : Sight.TooLongThrough(_plan, _level, through, PlanProof.LongestSight))) return true;
        }
        catch (Stuck) { }
        foreach (var r in _plan.Rooms.Skip(rooms)) _taken[_level].ExceptWith(r.Cells.Keys);
        pool.RemoveRange(before, pool.Count - before);
        _plan.Rooms.RemoveRange(rooms, _plan.Rooms.Count - rooms);
        _plan.Ways.RemoveRange(ways, _plan.Ways.Count - ways);
        (_corridors, _doors, _vents) = counted;
        return false;
    }

    /// <summary>Tries some of the rooms as neighbours, until there is one with space beside it.</summary>
    private Room Somewhere(List<Room> pool, Func<Room, Room> attach)
    {
        var parents = pool.ToList();
        _rng.Shuffle(parents);
        foreach (var parent in parents.Take(10)) try { return attach(parent); } catch (Stuck) { }
        throw new Stuck("another room");
    }

    /// <summary>The first id for one more room of this kind that neither a room nor a lock has: office, office_b, office_c.</summary>
    private string FreeId(string job) => Purpose.Ids(job, _level).FirstOrDefault(id => !_locks.ContainsKey(id) && !_plan.Rooms.Any(r => r.Id == id)) ?? throw new Stuck("another " + job);
}
