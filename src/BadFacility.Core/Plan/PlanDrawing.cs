using System.Globalization;
using System.Numerics;

namespace BadFacility.Core;

/// <summary>
/// The floor plans as a list of simple shapes, in metres. The SVG file and the app draw the same list, so they never differ.
/// North, which is -Z, is up. The storeys lie side by side: the first floor, those below it, and the surface at the right.
/// </summary>
public sealed class PlanDrawing : Drawing
{
    private const string Grass = "#C5CBB0", Hole = "#ABA9A4";

    public PlanDrawing(Plan plan, bool props = true)
    {
        var style = Style.Get(plan.Recipe.Style);
        int[] order = [.. Enumerable.Range(1, plan.Lowest), 0];
        var frames = order.ToDictionary(l => l, l => l == 0 ? Around(plan.Buildings.Select(b => b.Outer).Append(plan.Signs[0].Foot)).Grow(6) : Around(plan.Rooms.Where(r => r.Reaches(l)).Select(r => r.Bounds.Metres)).Grow(3));
        Shifts = new Vector2[order.Length];
        // Within a row all lifts lie on one line. The number of columns is the one that shows everything largest in a window of 4:3.
        const float gap = 3, title = 5, shape = 4 / 3f;
        List<(int[] Levels, float Top, float Bottom)> Rows(int columns) => [.. order.Chunk(columns).Select(row => (row, row.Min(l => frames[l].Z0), row.Max(l => frames[l].Z1)))];
        float Width(int[] row) => row.Sum(l => frames[l].Width + gap) - gap;
        float Needs(int columns) { var all = Rows(columns); return MathF.Max(all.Max(r => Width(r.Levels)) / shape, all.Sum(r => r.Bottom - r.Top + title)); }
        var rows = Rows(Enumerable.Range(1, order.Length).MinBy(Needs));
        var (left, above) = (frames[1].X0, rows[0].Top);
        float down = above;
        var ends = new Dictionary<int, (float Top, float Bottom)>();
        foreach (var (levels, first, last) in rows)
        {
            float right = left;
            foreach (int l in levels) { Shifts[l] = new(right - frames[l].X0, down - first); ends[l] = (first, last); right += frames[l].Width + gap; }
            down += last - first + title;
        }
        float bottom = down - title;
        Bounds = new(left - 1, above - 4, left + rows.Max(r => Width(r.Levels)) + 1, bottom + 4);
        foreach (int l in order)
        {
            var f = frames[l];
            float top = ends[l].Top;
            Box(new(f.X0, top, f.X1, ends[l].Bottom), l == 0 ? Grass : Rock, Shifts[l]);
            string name = l == 0 ? "On the ground" : string.Create(CultureInfo.InvariantCulture, $"Floor {l}, {plan.Recipe.FloorDepth + (l - 1) * Planner.Storey:0.#} m below the ground");
            Text(new Vector2(f.Middle.X, top - 1.6f) + Shifts[l], name, 1.7f);
            if (l == 0) foreach (var b in plan.Buildings) Box(b.Outer, Ink, Shifts[0]);
            Level(plan, style, l, Shifts[l], props);
        }
        var ground = Shifts[0];
        foreach (var s in plan.Signs)
        {
            Marks.Add(new(Circle(s.Foot.Middle + ground, 1.5f), Steel, Ink, 0.15f));
            Text(s.Foot.Middle + ground + new Vector2(0, 2.6f), Words(s.Kind), 0.95f);
            Marks.Add(new(Circle(s.Foot.Middle, 0.45f), null, Alarm, 0.15f, Dashed: true));
        }
        // Ten metres, and where north is.
        var corner = new Vector2(left + 1, bottom + 1.6f);
        for (int i = 0; i < 2; i++) Box(new(corner.X + i * 5, corner.Y - 0.25f, corner.X + i * 5 + 5, corner.Y + 0.25f), i == 0 ? Ink : "#FFFFFF", default, Ink);
        Text(corner + new Vector2(12, 0.35f), "10 m", 1);
        Text(corner + new Vector2(22, 0.35f), $"seed {plan.Recipe.Seed}", 1);
    }

    private void Level(Plan plan, Style style, int level, Vector2 shift, bool props)
    {
        var rooms = plan.Rooms.Where(r => r.Reaches(level)).ToList();
        foreach (var r in rooms.OrderBy(r => r.Kind == RoomKind.Shaft ? 1 : 0))
        {
            string fill = r.Kind switch { RoomKind.Corridor => Paper, RoomKind.Vent => "#DDD8CC", RoomKind.Shaft => "#FFFFFF", _ => Blend(style.ColorOf(r.Department, plan.Recipe), 0.24f) };
            // A thick line around the room is its wall. The room itself is drawn on top once more, because half the line lies inside.
            if (!(level < r.Level && r.Job == "ladder_shaft")) Marks.Add(new(Outline(r, shift), Ink, Ink, 0.7f));
            Marks.Add(new(Outline(r, shift), fill, r.Job == "ladder_shaft" ? Ink : null, 0.1f));
        }
        // Of an atrium each storey shows its own balcony, and the lowest one what hangs right above it.
        bool Here(Fixture f) => !f.Room.Atrium || f.Machine || f.Room.Level - (int)MathF.Round(f.Above / Planner.Storey) == Math.Min(level, f.Room.Level - 1);
        foreach (var f in plan.Fixtures.Where(f => rooms.Contains(f.Room) && f.Kind != "landing" && Here(f)).OrderBy(f => f.Above + (f.Kind == "stairs" ? 0.1f : f.Machine ? 100 : 0)))
        {
            // On the upper storeys of an atrium the hole is dark, and what hangs across it is floor.
            bool over = f.Room.Atrium && level < f.Room.Level;
            string floor = Blend(style.ColorOf(f.Room.Department, plan.Recipe), 0.24f);
            if (f.Kind == "bridge")
            {
                float walk = plan.Fixtures.First(m => m.Room == f.Room && m.Machine).Core + 0.2f + Planner.WalkWidth;
                Marks.Add(new(Corners(f.Foot, shift), over ? floor : null, Steel, 0.12f, Dashed: !over));
                Marks.Add(new(Circle(f.Foot.Middle + shift, walk), over ? floor : null, Steel, 0.12f, Dashed: !over));
                continue;
            }
            if (f.Kind == "perch") { Marks.Add(new(Corners(f.Foot, shift), over ? floor : null, Steel, 0.12f, Dashed: !over)); continue; }
            if (f.Kind == "ring") { Marks.Add(new([.. f.Room.Edges.Select(e => f.Room.Middle + (e.From - f.Room.Middle) * ((f.Room.Radius - Planner.RingWidth) / f.Room.Radius) + shift)], over ? Hole : null, Steel, 0.12f, Dashed: !over)); continue; }
            if (f.Machine) { Marks.Add(new(Circle(f.Foot.Middle + shift, f.Foot.Width / 2), Steel, Ink, 0.1f)); continue; }
            if (f.Kind is "deck" or "slab") { Marks.Add(new(Corners(f.Foot, shift), null, Steel, 0.12f, Dashed: true)); continue; }
            Box(f.Foot, f.Kind switch { "generator" => Alarm, "stairs" => "#FFFFFF", "pillar" => Ink, _ => Steel }, shift, Ink);
            if (f.Kind != "stairs") continue;
            var way = Compass.Flat(f.Facing);
            float run = f.Facing % 2 == 0 ? f.Foot.Width : f.Foot.Length, half = (f.Facing % 2 == 0 ? f.Foot.Length : f.Foot.Width) / 2;
            for (float s = 0.4f; s < run; s += 0.4f) Line(f.Foot.Middle + way * (s - run / 2) - Compass.Flat(f.Facing + 1) * half, f.Foot.Middle + way * (s - run / 2) + Compass.Flat(f.Facing + 1) * half, Ink, 0.06f, shift);
        }
        if (props) foreach (var p in plan.Places.Where(p => p.Room.Level == level)) Marks.Add(new(Corners(p.Foot, shift), "#FFFFFF", Steel, 0.08f));

        foreach (var w in plan.Ways.Where(w => w.Level == level))
        {
            Vector2 along = Compass.Flat(w.Facing + 1), through = Compass.Flat(w.Facing);
            float half = w.Width / 2, thick = w.Thick / 2 + 0.06f;
            Marks.Add(new([.. new[] { along * half + through * thick, along * half - through * thick, -along * half - through * thick, -along * half + through * thick }.Select(p => p + w.At + shift)], w.Kind == WayKind.Window ? "#9CC7DC" : w.Kind == WayKind.Vent ? "#DDD8CC" : Paper));
            if (w.Kind == WayKind.Window) Line(w.At - along * half, w.At + along * half, "#2F6E8C", 0.12f, shift);
            if (!w.HasLeaves) continue;
            float slid = w.State switch { "open" => 1, "broken" => 0.85f, _ => 0 };
            string color = w.Circuit is not null ? Alarm : Ink;
            foreach (int side in new[] { -1, 1 }) Line(w.At + along * side * half * slid, w.At + along * side * half * (1 + slid), color, 0.2f, shift);
        }
        foreach (var c in plan.Climbs.Where(c => c.Lift ? c.Shaft!.Reaches(level) : c.From.Atrium ? MathF.Abs((plan.FloorBelow - c.Bottom.Y) / Planner.Storey + 1 - level) < 0.1f || MathF.Abs((plan.FloorBelow - c.Top.Y) / Planner.Storey + 1 - level) < 0.1f : c.From.Level == level || c.To.Level == level))
        {
            Vector2 at = new(c.Bottom.X, c.Bottom.Z), along = Compass.Flat(c.Facing + 1), back = -Compass.Flat(c.Facing);
            if (c.Lift) { var b = c.Shaft!.Bounds.Metres.Grow(-0.3f); Marks.Add(new(Corners(b, shift), null, Steel, 0.12f)); Line(new(b.X0, b.Z0), new(b.X1, b.Z1), Steel, 0.12f, shift); Line(new(b.X1, b.Z0), new(b.X0, b.Z1), Steel, 0.12f, shift); continue; }
            for (int i = 0; i < 2; i++) Line(at + along * (i - 0.5f) * 0.7f, at + along * (i - 0.5f) * 0.7f + back * 0.7f, Ink, 0.1f, shift);
            for (int i = 0; i < 3; i++) Line(at - along * 0.35f + back * (0.15f + i * 0.22f), at + along * 0.35f + back * (0.15f + i * 0.22f), Ink, 0.08f, shift);
        }
        foreach (var r in rooms.Where(r => r.Kind != RoomKind.Shaft && !(r.Kind == RoomKind.Corridor)))
        {
            float size = Math.Clamp(r.Bounds.Metres.Width / 8, 0.65f, 1.25f);
            var at = LabelSpot(plan, r, size * 0.62f * r.Job.Length, size * 2.2f);
            Text(at + shift, Words(r.Job), size, bold: true);
            if (r.Kind == RoomKind.Room) Text(at + shift + new Vector2(0, size * 1.05f), string.Create(CultureInfo.InvariantCulture, $"{r.Size:0} m², {r.Height:0.#} m high"), size * 0.72f);
        }
    }

    /// <summary>
    /// A free spot for a name of this size: not over a machine, not across a wall, and near the middle. An L has no floor in its middle.
    /// </summary>
    private static Vector2 LabelSpot(Plan plan, Room r, float wide, float high)
    {
        var things = plan.Fixtures.Where(f => f.Room == r && f.Kind is not ("deck" or "slab" or "ring" or "bridge" or "perch")).Select(f => f.Foot).Concat(plan.Places.Where(p => p.Room == r).Select(p => p.Foot)).ToList();
        // A machine is dark, so rather a prop behind the name than that.
        var machine = plan.Fixtures.FirstOrDefault(f => f.Room == r && f.Machine)?.Foot;
        if (r.Hole is { } hole) things.Add(hole.Bounds.Metres);
        float Trouble((int X, int Z) c)
        {
            Vector2 at = new(c.X * Compass.Square, c.Z * Compass.Square);
            var box = Area.Around(at + new Vector2(0, high * 0.1f), wide, high);
            float bad = things.Count(t => t.Touches(box)) * 6 + Vector2.Distance(at, r.Middle) * 0.3f + (machine?.Touches(box) == true ? 30 : 0);
            foreach (float x in new[] { box.X0, at.X, box.X1 }) foreach (float z in new[] { box.Z0, box.Z1 }) if (!r.Holds(new(x, z))) bad += 5;
            return bad;
        }
        var best = r.Cells.Keys.OrderBy(c => c.X).ThenBy(c => c.Z).MinBy(Trouble);
        return new(best.X * Compass.Square, best.Z * Compass.Square);
    }
}
