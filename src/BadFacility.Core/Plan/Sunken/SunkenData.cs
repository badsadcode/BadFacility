using System.Numerics;
using System.Text.Json.Nodes;

namespace BadFacility.Core;

/// <summary>
/// name.facility.json for a sunken station. The keys it shares with a station in the ground mean the same; see docs/format.md. What needs the model,
/// such as nodes, lamps and the walking map, is missing if somebody asks only for the plans.
/// </summary>
public static class SunkenData
{
    /// <summary>The floor plans, the data and the recipe.</summary>
    public static List<(string Name, byte[] Bytes)> Files(Plan plan) =>
    [
        (plan.Recipe.FileName + ".plan.svg", Exporter.Text(new SunkenDrawing(plan).ToSvg())),
        (plan.Recipe.FileName + ".facility.json", Exporter.Text(About(plan))),
        (plan.Recipe.FileName + ".recipe.json", Exporter.Text(plan.Recipe.ToJson())),
    ];

    /// <param name="f">The finished model, or null if there is only a plan.</param>
    public static JsonObject About(Plan plan, Facility? f = null)
    {
        var (sea, r) = (plan.Sea!, plan.Recipe);
        JsonArray List<T>(IEnumerable<T> items, Func<T, JsonNode?> of) => new([.. items.Select(of)]);
        JsonArray Way(int facing) => Exporter.Numbers(Compass.Vector(facing));
        // On the plan a place is x and z. What stands on a floor lies at its height.
        JsonArray On(Room room, Vector2 at) => Exporter.Numbers(Geo.Flat(at, room.Floor));
        JsonArray Nodes(string works) => Exporter.Words(f!.Parts.Where(p => p.Move?.Works == works).Select(p => p.Name));
        var all = new JsonObject
        {
            ["format"] = "badfacility/1",
            ["site"] = r.Site, ["model"] = f is not null,
            ["purpose"] = r.Purpose, ["parts"] = r.Parts, ["style"] = r.Style, ["condition"] = r.Condition,
            // The sea bed under the dock lies at 0.
            ["floors"] = new JsonArray([0, .. Enumerable.Range(1, r.Depth).Select(l => (JsonNode)Exporter.Short(plan.Rooms.First(o => o.Level == l).Floor))]),
            ["rooms"] = List(plan.Rooms, o => new JsonObject
            {
                ["id"] = o.Id, ["index"] = o.Index, ["job"] = o.Job, ["kind"] = o.Kind.ToString().ToLowerInvariant(), ["department"] = o.Department, ["floor"] = o.Level, ["storeys"] = o.Span, ["node"] = f is null ? null : o.Node, ["section"] = sea.Of(o).Id,
                ["min"] = Exporter.Numbers(new(o.Bounds.Metres.X0, o.Floor, o.Bounds.Metres.Z0)), ["max"] = Exporter.Numbers(new(o.Bounds.Metres.X1, o.Ceiling, o.Bounds.Metres.Z1)),
                ["outline"] = List(o.Edges, e => Exporter.Pair(e.From)), ["roles"] = Exporter.Words(o.Roles), ["sees"] = List(o.Sees, i => plan.Rooms[i].Id),
            }),
            ["ways"] = new JsonArray([.. plan.Ways.Where(w => w.Kind != WayKind.Window).Select(w =>
            {
                var o = new JsonObject
                {
                    ["id"] = w.Id, ["index"] = w.Index, ["kind"] = w.Kind.ToString().ToLowerInvariant(), ["between"] = new JsonArray(w.A.Id, w.B?.Id), ["at"] = Exporter.Numbers(Geo.Flat(w.At, w.Bottom)), ["facing"] = Way(w.Facing),
                    ["width"] = Exporter.Short(w.Width), ["height"] = Exporter.Short(w.Height), ["state"] = w.State,
                };
                if (w.Circuit is { } c) o["circuit"] = c;
                if (w.Release is { } from) o["opensByHandFrom"] = from.Id;
                if (f is not null && w.HasLeaves) o["nodes"] = Nodes(w.Id);
                if (w.Kind == WayKind.Bulkhead) { o["turns"] = Sea.WheelTurns; o["seconds"] = Exporter.Short(Sea.WheelSeconds); o["heard"] = Exporter.Short(Sea.WheelHeard); }
                return (JsonNode)o;
            }), .. plan.Climbs.Select(c => (JsonNode)new JsonObject { ["id"] = c.Id, ["kind"] = "ladder", ["between"] = new JsonArray(c.From.Id, c.To.Id), ["bottom"] = Exporter.Numbers(c.Bottom), ["top"] = Exporter.Numbers(c.Top), ["facing"] = Way(c.Facing) })]),
            ["windows"] = List(plan.Ways.Where(w => w.Kind == WayKind.Window), w =>
            {
                var side = Compass.Flat(w.Facing + 1) * (w.Width / 2);
                return new JsonObject
                {
                    ["id"] = w.Id, ["room"] = w.A.Id, ["facing"] = Way(w.Facing),
                    ["outline"] = new JsonArray(Exporter.Numbers(Geo.Flat(w.At - side, w.Bottom)), Exporter.Numbers(Geo.Flat(w.At + side, w.Bottom)), Exporter.Numbers(Geo.Flat(w.At + side, w.Top)), Exporter.Numbers(Geo.Flat(w.At - side, w.Top))),
                };
            }),
            ["dock"] = new JsonObject
            {
                ["kind"] = sea.Dock.Kind, ["room"] = sea.Dock.Room.Id, ["opening"] = Exporter.Outline(sea.Dock.Opening), ["clear"] = Exporter.Outline(sea.Dock.Clear),
                ["arrival"] = Exporter.Numbers(Sea.Arrival(plan).At), ["boat"] = new JsonObject { ["at"] = Exporter.Numbers(sea.Dock.At), ["facing"] = Way(sea.Dock.Facing), ["size"] = Exporter.Numbers(new(r.Boat.Width, r.Boat.Height, r.Boat.Length)) },
            },
            ["blocks"] = List(sea.Blocks, b => new JsonObject { ["id"] = b.Id, ["theme"] = b.Theme, ["rooms"] = Exporter.Words(b.Rooms.Select(o => o.Id)) }),
            ["buttresses"] = List(sea.Buttresses, b => new JsonObject { ["block"] = b.Block.Id, ["outline"] = Exporter.Outline(b.Foot), ["upToFloor"] = b.Level }),
            ["sections"] = List(sea.Sections, s => About(plan, s)),
            ["airlocks"] = List(sea.Airlocks, a => new JsonObject { ["id"] = a.Id, ["room"] = a.Room.Id, ["doors"] = new JsonArray(a.Inner.Id, a.Outer.Id) }),
            ["hides"] = List(sea.Hides, h => new JsonObject { ["id"] = h.Id, ["kind"] = h.Kind, ["room"] = h.Room.Id, ["at"] = On(h.Room, h.At), ["facing"] = Way(h.Facing), ["fits"] = h.Fits, ["nodes"] = f is null ? null : Nodes(h.Id) }),
            ["circuits"] = List(plan.Circuits, c => new JsonObject { ["id"] = c.Id, ["source"] = c.Source, ["on"] = c.OnAtStart, ["feeds"] = Exporter.Words(c.Feeds) }),
            ["controls"] = List(plan.Controls, c => new JsonObject { ["id"] = c.Id, ["kind"] = c.Kind, ["works"] = c.Works, ["at"] = Exporter.Numbers(c.At), ["facing"] = Way(c.Facing) }),
            ["fixtures"] = List(plan.Fixtures, x => new JsonObject { ["id"] = x.Id, ["kind"] = x.Kind, ["room"] = x.Room.Id, ["outline"] = Exporter.Outline(x.Foot), ["bottom"] = Exporter.Short(x.Room.Floor + x.Above), ["height"] = Exporter.Short(x.Height) }),
            ["places"] = List(plan.Places, p => new JsonObject { ["id"] = p.Id, ["room"] = p.Room.Id, ["at"] = Exporter.Numbers(p.At), ["way"] = Way(p.Facing), ["prop"] = Exporter.Prop(p) }),
            ["proof"] = List(f?.Checks ?? plan.Checks, c => new JsonObject { ["id"] = c.Id, ["rule"] = c.Rule, ["passed"] = c.Passed, ["detail"] = c.Detail }),
        };
        if (f is null) return all;
        var hull = f.Hull!;
        all["outside"] = new JsonObject
        {
            // Nodes that stand in the sea. The first ones are the concrete of a building or of a passage.
            ["hulls"] = List(hull.Masses, m => new JsonObject { ["node"] = "hull_" + m.Id, ["belongsTo"] = m.Id, ["roof"] = m.Block is { } b ? Exporter.Short(hull.Roofs[b]) : Exporter.Short(m.Passage!.Ceiling + Hull.Below) }),
            ["nodes"] = Exporter.Words(f.Parts.Where(p => p.Room is null).Select(p => p.Name)),
            ["tower"] = hull.Tower is { } top ? Exporter.Numbers(top) : null,
            ["platform"] = Exporter.Outline(hull.Platform),
            ["stairs"] = hull.Stairs is { } s ? List(s.Line, p => Exporter.Numbers(p)) : null,
            // What has to stay free of rock for the boat, from where it docks out into the sea.
            ["lane"] = Exporter.Outline(sea.Lane()),
        };
        all["lamps"] = Exporter.Lamps(f);
        all["walk"] = Exporter.Walk(f);
        return all;
    }

    private static JsonObject About(Plan plan, Section s)
    {
        var sea = plan.Sea!;
        // What leads out of it: pressure doors, hatches, and the pool.
        var ways = plan.Ways.Where(w => w.Walkable && s.Rooms.Contains(w.A) != (w.B is not null && s.Rooms.Contains(w.B))).ToList();
        var sills = ways.Select(w => w.Bottom).ToList();
        if (sea.Dock.Kind == "pool" && s.Rooms.Contains(sea.Dock.Room)) sills.Add(sea.Dock.Room.Floor);
        var levels = new JsonArray();
        for (float h = s.Bottom + 0.5f; h < s.Top + 0.49f; h += 0.5f) levels.Add((JsonNode)new JsonArray(Exporter.Short(MathF.Min(h, s.Top)), Math.Round((decimal)s.VolumeBelow(MathF.Min(h, s.Top)), 1)));
        return new()
        {
            ["id"] = s.Id, ["rooms"] = Exporter.Words(s.Rooms.Select(r => r.Id)), ["ways"] = Exporter.Words(ways.Select(w => w.Id)), ["state"] = s.State,
            ["water"] = s.Water is { } w ? Exporter.Short(w) : null, ["volume"] = Math.Round((decimal)s.VolumeBelow(s.Top), 1), ["spill"] = Exporter.Short(sills.Min()), ["pump"] = s.Pump?.Id, ["levels"] = levels,
        };
    }
}
