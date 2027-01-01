using System.Numerics;

namespace BadFacility.Core;

/// <summary>
/// An atrium: a round hall that is open through two to four storeys, with a balcony on each of them, bridges across the hole, and one tall
/// machine from the bottom to the top. It takes the place of the plain round hall.
/// Every storey it goes through has to leave it space, so its place is drawn before any room is planned, and from then on it is treated like
/// a room that somebody has locked there. Its balconies get their doors when its own storey, the lowest of them, is planned.
/// </summary>
public sealed partial class Planner
{
    /// <summary>The most storeys an atrium goes through. With one more, one could look too far down.</summary>
    public const int MostAtrium = 4;
    /// <summary>What hangs on a balcony: the bridges to the machine, and the small platform from which a ladder goes on up. In metres.</summary>
    public const float BridgeWidth = 2.2f, WalkWidth = 1.5f, PerchWidth = 1.8f, PerchDepth = 1.5f;

    /// <summary>Draws the place of the atrium of this layout, if it has one. The locked rooms already have theirs.</summary>
    private void ReserveAtrium()
    {
        var rng = Rng.For(_recipe.Seed, $"atrium {_layout}");
        bool wanted = _recipe.Atrium switch { "always" => true, "sometimes" => rng.Chance(0.5f), _ => false };
        if (!wanted || _recipe.Depth < 2) return;
        // With two storeys it takes both. With more it takes at least three, or it would be no better than a plain round hall.
        int span = _recipe.Depth == 2 ? 2 : rng.Whole(3, Math.Min(MostAtrium, _recipe.Depth));
        var lowest = Enumerable.Range(span, _recipe.Depth - span + 1).Where(HasSpaceForRound).ToList();
        if (lowest.Count > 0)
        {
            int level = rng.Pick(lowest);
            const int half = LiftShaft / 2;
            for (int go = 0; go < 60; go++)
            {
                // On one side of the lift, close enough to be the middle of the station, with space for a lobby in between.
                int size = rng.Whole(39, 45) | 1, way = rng.Whole(0, 3), gap = half + rng.Whole(8, 34), aside = rng.Whole(-30, 30) - size / 2;
                var r = way switch
                {
                    0 => new Rect(gap, aside, gap + size, aside + size),
                    1 => new Rect(aside, gap, aside + size, gap + size),
                    2 => new Rect(-gap - size, aside, -gap, aside + size),
                    _ => new Rect(aside, -gap - size, aside + size, -gap),
                };
                // Storeys that are not planned yet count too: this place has to be the same in every attempt.
                if (_locks.Values.Any(l => l.Bounds.Touches(r.Grow(1))) || _between.SelectMany(w => w.Corridors).Any(c => new Room("", "", "", c.Kind, 0, c.Height).FillOutline(c.Corners).Bounds.Touches(r.Grow(1)))) continue;
                string id = Named(_purpose.Round.Job, level);
                _locks.Add(id, new(id, r.X0, r.Z0, size, size, (uint)Rng.Key(_recipe.Seed, $"atrium dice {_layout}") | 1) { Storeys = span });
                _roundOn = level;
                return;
            }
        }
        if (_recipe.Atrium == "always") throw new Stuck("an atrium");
    }

    /// <summary>A storey whose two big halls are both locked has no space for a round one.</summary>
    private bool HasSpaceForRound(int level) => !new[] { _purpose.Hall, _purpose.Racks }.All(w => _locks.ContainsKey(Named(w.Job, level)));

    /// <summary>
    /// The balconies, one on each storey above the floor of the atrium. Each has at least one door, and where there is space two, so that it
    /// is a way through and no dead end. Bridges run in one direction and ladders hang on the other two sides, a different one on each
    /// storey, so whoever climbs has to walk around.
    /// </summary>
    private void Balconies(Room hall)
    {
        var dice = Rng.For(hall.Dice, "bridges");
        int axis = dice.Whole(0, 1), side = axis + (dice.Chance(0.5f) ? 1 : 3), always = dice.Whole(1, hall.Span - 1);
        for (int up = 1; up < hall.Span; up++)
        {
            _level = hall.Level - up;
            Doors();
            string number = up == 1 ? "" : $"_{up}";
            float above = up * Storey;
            _plan.Fixtures.Add(new($"{hall.Id}_ring{number}", "ring", hall, hall.Bounds.Metres, 0.2f, 0) { Above = above });

            // The lowest ladder does not hang in front of a door, if it can be helped.
            bool Door(int way) => _plan.WaysOf(hall).Any(w => w.Level == hall.Level && (w.Into(hall) + 2 & 3) == (way & 3));
            if (up == 1 && Door(side) && !Door(side + 2)) side += 2;
            side &= 3;
            var at = hall.Middle + Compass.Flat(side) * (RingEdge(hall) - 0.08f);
            _plan.Climbs.Add(new(hall.Id + (up == 1 ? "_ladder" : $"_ladder_{(char)('a' + up - 1)}"), false, hall, hall, Geo.Flat(at, hall.Floor + above - Storey), Geo.Flat(at, hall.Floor + above), side));
            // From the second one on it starts over the hole, so the balcony below reaches out under it.
            if (up > 1) _plan.Fixtures.Add(new($"{hall.Id}_perch_{up - 1}", "perch", hall, Area.Before(hall.Middle + Compass.Flat(side) * RingEdge(hall), side + 2 & 3, PerchWidth, PerchDepth), 0.12f, side) { Above = above - Storey });
            side += 2;

            if (dice.Chance(0.45f) || up == always)
            {
                float across = (RingEdge(hall)) * 2;
                _plan.Fixtures.Add(new($"{hall.Id}_bridge{number}", "bridge", hall, Area.Around(hall.Middle, axis == 0 ? across : BridgeWidth, axis == 0 ? BridgeWidth : across), 0.12f, axis) { Above = above });
            }
        }

        void Doors()
        {
            int doors = 0;
            var near = _pools[_level].Where(r => r.Hole is null && r.Job != "stairwell" && r.Job != _purpose.Prize.Job && r != hall).OrderBy(r => Vector2.Distance(r.Middle, hall.Middle)).ToList();
            // Whatever happens to stand right beside it opens onto it.
            foreach (var r in near.Where(r => r.Kind == RoomKind.Room).ToList()) if (doors < 3 && Fits(() => TryDoor(r, hall))) { doors++; near.Remove(r); }
            foreach (var r in near.Take(6)) { if (doors >= 2) break; if (Fits(() => Corridor(r, hall, 120))) doors++; }
            if (doors == 0) throw new Stuck("a door to a balcony");
            // A door that lets one shoot too far across the hole is taken back.
            bool Fits(Func<bool> build) => Trial(near, () => { if (!build()) throw new Stuck("a door"); }, hall);
        }
    }
}
