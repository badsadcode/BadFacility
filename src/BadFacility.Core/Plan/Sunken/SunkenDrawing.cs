using System.Globalization;
using System.Numerics;

namespace BadFacility.Core;

/// <summary>The floor plans of a sunken station, side by side, the highest floor first. North, which is -Z, is up.</summary>
public sealed class SunkenDrawing : Drawing
{
    private const string Deep = "#20414F", Concrete = "#8D8A82", Water = "#4F93B5", Glass = "#9CD8EE", Green = "#3C7A4E";

    public SunkenDrawing(Plan plan)
    {
        var sea = plan.Sea!;
        var style = Style.Get(plan.Recipe.Style);
        // All floors have the same frame, so one finds the same place on each.
        var frame = Around([.. plan.Rooms.Select(r => r.Bounds.Metres), sea.Dock.Clear]).Grow(5);
        bool across = frame.Width < frame.Length * 1.6f;
        float title = 5, step = across ? frame.Width + 3 : frame.Length + title;
        int floors = plan.Recipe.Depth;
        Bounds = new(frame.X0 - 1, frame.Z0 - 4, frame.X1 + 1 + (across ? step * (floors - 1) : 0), frame.Z1 + 10 + (across ? 0 : step * (floors - 1)));
        Shifts = [.. Enumerable.Range(0, floors + 1).Select(l => across ? new Vector2(step * Math.Max(l - 1, 0), 0) : new Vector2(0, step * Math.Max(l - 1, 0)))];
        for (int level = 1; level <= floors; level++)
        {
            var shift = Shifts[level];
            Box(frame, Deep, shift);
            var any = plan.Rooms.First(r => r.Level == level);
            Text(new Vector2(frame.Middle.X, frame.Z0 - 1.4f) + shift, string.Create(CultureInfo.InvariantCulture, $"Floor {level}, {any.Floor:0.0} m above the sea bed{(level == sea.Main ? ", with the dock" : "")}"), 1.9f);
            Level(plan, sea, style, level, shift);
        }
        // Ten metres, and what the colours mean.
        float y = Bounds.Z1 - 6.5f, x = frame.X0;
        for (int i = 0; i < 2; i++) Box(new(x + i * 5, y - 0.25f, x + i * 5 + 5, y + 0.25f), i == 0 ? Ink : "#FFFFFF", default, Ink);
        Text(new(x + 12, y + 0.4f), "10 m", 1.1f);
        Text(new(x + 20, y + 0.4f), $"seed {plan.Recipe.Seed}", 1.1f);
        (string Color, string Words)[] key = [(Ink, "pressure door"), (Alarm, "needs power"), (Glass, "window"), (Water, "under water"), ("#A9CBD8", "one can wade"), (Green, "hiding place"), ("#B03A8C", "pump panel")];
        x = frame.X0;
        foreach (var (color, words) in key)
        {
            Box(new(x, y + 1.8f, x + 1, y + 2.8f), color, default, Ink);
            float wide = words.Length * 0.58f;
            Text(new(x + 1.5f + wide / 2, y + 2.7f), words, 1.05f);
            x += wide + 3.2f;
        }
        if (sea.Order.Count > 0) { string pumps = "Pumps in order: " + string.Join(", ", sea.Order.Select((s, i) => $"{i + 1} empties {s.Id}")); Text(new(frame.X0 + pumps.Length * 0.29f, y + 5), pumps, 1.05f); }
    }

    /// <summary>A name in white on a dark ground, so that it can be read above passages too.</summary>
    private void Name(Vector2 at, string name)
    {
        float wide = name.Length * 0.58f;
        Box(Area.Around(at + new Vector2(wide / 2, 0), wide + 0.6f, 1.5f), Deep, default);
        Marks.Add(new([at + new Vector2(wide / 2, 0.4f)], "#FFFFFF", Text: name, Size: 1.1f));
    }

    private void Level(Plan plan, Sea sea, Style style, int level, Vector2 shift)
    {
        var rooms = plan.Rooms.Where(r => r.Reaches(level)).ToList();
        // What lies on the main floor, thin, so that overhangs can be seen.
        if (level != sea.Main) foreach (var r in plan.Rooms.Where(r => r.Reaches(sea.Main))) Marks.Add(new(Outline(r, shift), null, "#55798A", 0.12f, Dashed: true));
        foreach (var (_, foot, top) in sea.Buttresses) if (level >= top) Box(foot, Concrete, shift, Ink);
        foreach (var r in rooms) Marks.Add(new(Outline(r, shift), Concrete, Concrete, 1.0f));
        foreach (var r in rooms)
        {
            string plain = r.Kind == RoomKind.Corridor ? Paper : Blend(style.ColorOf(r.Department, plan.Recipe), 0.3f);
            // On its upper floor a stairwell is dry as long as the water stays below the landing.
            float deep = sea.Of(r).DepthIn(r) - (r.Level - level) * Sea.FloorToFloor;
            Marks.Add(new(Outline(r, shift), deep <= 0 ? plain : deep <= Sea.Wade ? "#A9CBD8" : Water, r.Roles.Contains("prize") ? Alarm : Ink, r.Roles.Contains("prize") ? 0.45f : 0.1f));
        }
        foreach (var f in plan.Fixtures.Where(f => rooms.Contains(f.Room)))
        {
            if (f.Kind == "tank") { Marks.Add(new(Circle(f.Foot.Middle + shift, f.Foot.Width / 2), Glass, Ink, 0.15f)); continue; }
            if (f.Kind == "slab") { Marks.Add(new(Corners(f.Foot, shift), null, Steel, 0.1f, Dashed: true)); continue; }
            if (f.Kind == "pool") { Box(f.Foot, Deep, shift, Ink); continue; }
            Box(f.Foot, f.Kind switch { "generator" => Alarm, "stairs" => "#FFFFFF", "pillar" or "screen" => Ink, "hatch" => Deep, _ => Steel }, shift, Ink);
            if (f.Kind != "stairs") continue;
            var way = Compass.Flat(f.Facing);
            float run = f.Facing % 2 == 0 ? f.Foot.Width : f.Foot.Length, half = (f.Facing % 2 == 0 ? f.Foot.Length : f.Foot.Width) / 2;
            for (float s = 0.4f; s < run; s += 0.4f) Line(f.Foot.Middle + way * (s - run / 2) - Compass.Flat(f.Facing + 1) * half, f.Foot.Middle + way * (s - run / 2) + Compass.Flat(f.Facing + 1) * half, Ink, 0.06f, shift);
        }
        foreach (var w in plan.Ways.Where(w => w.Level == level))
        {
            Vector2 along = Compass.Flat(w.Facing + 1), through = Compass.Flat(w.Facing);
            float half = w.Width / 2, thick = 0.33f;
            Marks.Add(new([.. new[] { along * half + through * thick, along * half - through * thick, -along * half - through * thick, -along * half + through * thick }.Select(p => p + w.At + shift)], w.Kind switch { WayKind.Window => Glass, WayKind.Vent => "#D8C48A", _ => Paper }));
            if (w.Kind is WayKind.Window or WayKind.Vent) continue;
            bool heavy = w.Kind is WayKind.Bulkhead or WayKind.Entrance;
            string color = w.Circuit is not null ? Alarm : Ink;
            float slid = w.State switch { "open" => 1, "broken" => 0.85f, _ => 0 };
            // A pressure door hangs on hinges and is one thick leaf; the others slide apart.
            if (heavy && slid > 0) Box(Sea.OpenLeaf(w), color, shift);
            else if (heavy) Line(w.At - along * half, w.At + along * half, color, 0.5f, shift);
            else foreach (int side in new[] { -1, 1 }) Line(w.At + along * side * half * slid, w.At + along * side * half * (1 + slid), color, 0.2f, shift);
        }
        foreach (var c in plan.Climbs.Where(c => c.From.Level == level || c.To.Level == level))
        {
            Vector2 at = new(c.Bottom.X, c.Bottom.Z), side = Compass.Flat(c.Facing + 1), back = -Compass.Flat(c.Facing);
            for (int i = 0; i < 2; i++) Line(at + side * (i - 0.5f) * 0.7f, at + side * (i - 0.5f) * 0.7f + back * 0.7f, c.To.Level == level ? Paper : Ink, 0.1f, shift);
            for (int i = 0; i < 3; i++) Line(at - side * 0.35f + back * (0.15f + i * 0.22f), at + side * 0.35f + back * (0.15f + i * 0.22f), c.To.Level == level ? Paper : Ink, 0.08f, shift);
        }
        foreach (var h in sea.Hides.Where(h => h.Room.Level == level)) Box(h.Foot, Green, shift, Ink);
        if (level == sea.Main)
        {
            var boat = plan.Recipe.Boat;
            var hull = Area.Around(new(sea.Dock.At.X, sea.Dock.At.Z), sea.Dock.Facing % 2 == 0 ? boat.Length : boat.Width, sea.Dock.Facing % 2 == 0 ? boat.Width : boat.Length);
            Marks.Add(new(Corners(hull, shift), "#C9D2D6", Ink, 0.2f));
            Text(hull.Middle + shift + new Vector2(0, 0.4f), "Boat", 1.1f);
        }
        foreach (var r in rooms.Where(r => r.Kind == RoomKind.Room))
        {
            var m = r.Bounds.Metres;
            string name = Words(r.Id);
            float size = Math.Clamp(m.Width / (name.Length * 0.6f), 0.5f, 1.1f);
            // Where the name covers the fewest things, and if possible in the middle.
            var things = plan.Fixtures.Where(f => f.Room == r && (f.Kind != "slab" || f.Above > 4)).Select(f => f.Foot).Concat(sea.Hides.Where(h => h.Room == r).Select(h => h.Foot))
                .Concat(plan.Climbs.Where(c => c.From == r || c.To == r).Select(c => Area.Around(new(c.Bottom.X, c.Bottom.Z), 1.6f, 1.6f))).ToList();
            var at = (from dx in Enumerable.Range(-6, 13) from dz in Enumerable.Range(-(int)m.Length, 2 * (int)m.Length + 1)
                      let p = m.Middle + new Vector2(dx, dz) * 0.5f let box = Area.Around(p, name.Length * 0.58f * size, size * 1.1f)
                      orderby (m.Holds(box) ? 0 : 20) + things.Count(t => t.Touches(box)) * 8 + Vector2.Distance(p, m.Middle) select p).First();
            Text(at + shift + new Vector2(0, size * 0.36f), name, size, bold: true);
        }
        foreach (var s in sea.Sections.Where(s => s.Pump is not null))
        {
            var p = s.Pump!;
            if (!rooms.Any(r => r.Level == level && r.Holds(new Vector2(p.At.X, p.At.Z) + Compass.Flat(p.Facing) * 0.3f) && p.At.Y > r.Floor && p.At.Y < r.Ceiling)) continue;
            var at = new Vector2(p.At.X, p.At.Z) + Compass.Flat(p.Facing) * 0.6f;
            Box(Area.Before(new(p.At.X, p.At.Z), p.Facing, 1, 0.5f), "#B03A8C", shift, Ink);
            Marks.Add(new(Circle(at + shift + Compass.Flat(p.Facing) * 0.5f, 0.55f), "#FFFFFF", "#B03A8C", 0.12f));
            Text(at + shift + Compass.Flat(p.Facing) * 0.5f + new Vector2(0, 0.3f), $"{sea.Order.IndexOf(s) + 1}", 0.8f, bold: true);
        }
        // Which building is which, beside its upper left corner.
        foreach (var b in sea.Blocks.Where(b => b.On(level).Any())) { var a = Around(b.On(level).Select(r => r.Bounds.Metres)); Name(new Vector2(a.X0, a.Z0 - 1.4f) + shift, $"{b.Id}, {b.Theme}"); }
    }
}
