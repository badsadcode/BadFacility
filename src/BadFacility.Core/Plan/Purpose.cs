namespace BadFacility.Core;

/// <summary>A kind of room as the planner wants it: its size in squares of 0.5 m, along the way one comes in and across it.</summary>
public sealed record RoomWish(string Job, string Department, (int Min, int Max) Along, (int Min, int Max) Across, float Height = 3.6f);

/// <summary>
/// What a station is for. Every purpose has the same bones, so the same proof holds for all: a lift, a generator hall with its control room,
/// a store and a ladder on the first floor. It decides which room is the prize, what the big halls below are, and what stands in the round one.
/// A new purpose is a new entry here, furniture for its rooms in Furnisher, and a machine in Builder.Machines if it wants one of its own.
/// </summary>
/// <param name="Prize">The room on the first floor whose door waits for the generator.</param>
/// <param name="Extras">One or two of these stand on the first floor.</param>
/// <param name="Hall">The big open hall below.</param>
/// <param name="HallHolds">What fills it: pillars or turbines.</param>
/// <param name="Racks">The hall with the high racks.</param>
/// <param name="Round">The round hall, two storeys high. Only its job and department count.</param>
/// <param name="Machine">What stands in its middle.</param>
/// <param name="MachineWidth">In metres.</param>
/// <param name="Sides">Two or three of these on each lower storey.</param>
public sealed record Purpose(string Id, string About, RoomWish Prize, RoomWish[] Extras, RoomWish Hall, string HallHolds, RoomWish Racks, RoomWish Round, string Machine, float MachineWidth, RoomWish[] Sides)
{
    private static readonly (int, int) HallAlong = (36, 50), HallAcross = (31, 43), RackAcross = (29, 39), None = (0, 0);

    // Rooms that several purposes share.
    private static readonly RoomWish
        Barracks = new("barracks", "living", (12, 17), (15, 23)), Workshop = new("workshop", "technical", (12, 17), (14, 21), 4.0f), Archive = new("archive", "command", (11, 15), (13, 19)),
        Pumps = new("pump_room", "energy", (11, 15), (12, 17), 4.0f), Servers = new("server_room", "command", (11, 15), (13, 19)), Infirmary = new("infirmary", "living", (11, 15), (14, 20)),
        Mess = new("mess_hall", "living", (13, 18), (17, 25), 4.0f), Kitchen = new("kitchen", "living", (10, 13), (13, 18)), Washroom = new("washroom", "living", (10, 13), (12, 16)),
        Radio = new("radio_room", "command", (9, 12), (11, 14)), Office = new("office", "command", (10, 13), (11, 15)), Cells = new("cell_block", "cells", (13, 16), (17, 25));

    public static readonly Purpose[] All =
    [
        new("laboratory", "Benches, samples, and one tank that is better left alone",
            new("laboratory", "research", (13, 18), (15, 22)), [Office, Servers, new("cold_store", "research", (9, 12), (11, 15))],
            new("great_hall", "living", HallAlong, HallAcross), "pillars", new("warehouse", "technical", HallAlong, RackAcross),
            new("containment_hall", "research", None, None), "tank", 5.0f,
            [Barracks, Workshop, Archive, Pumps, Servers, Infirmary]),
        new("military", "Armoury, barracks, cells, and a silo that still has its missile",
            new("armoury", "military", (12, 16), (14, 20)), [Radio, Barracks, new("briefing_room", "command", (12, 15), (13, 18))],
            new("vehicle_hall", "military", HallAlong, HallAcross), "pillars", new("munitions_store", "military", HallAlong, RackAcross),
            new("missile_silo", "military", None, None), "missile", 5.6f,
            [Barracks, Mess, Infirmary, Cells, Workshop, Pumps]),
        new("shelter", "Built for people who meant to stay: bunks, a kitchen, a school, and water for years",
            new("seed_vault", "research", (12, 16), (14, 20)), [Radio, Washroom, Infirmary],
            new("assembly_hall", "living", HallAlong, HallAcross), "pillars", new("food_store", "technical", HallAlong, RackAcross),
            new("water_hall", "energy", None, None), "cistern", 7.0f,
            [new("dormitory", "living", (13, 18), (18, 26)), Mess, Kitchen, Infirmary, new("school_room", "living", (12, 15), (14, 20)), Pumps, Washroom]),
        new("power_station", "Turbines, switchgear, and a reactor nobody has visited for a while",
            new("switch_room", "energy", (12, 16), (14, 20)), [Office, Workshop, Washroom],
            new("turbine_hall", "energy", HallAlong, HallAcross), "turbines", new("parts_store", "technical", HallAlong, RackAcross),
            new("reactor_hall", "energy", None, None), "reactor", 6.4f,
            [Workshop, Pumps, Servers, Archive, Barracks, new("battery_room", "energy", (11, 14), (13, 18))]),
    ];

    public static Purpose Get(string id) => All.FirstOrDefault(p => p.Id == id) ?? throw new ArgumentException($"There is no purpose '{id}'. There is: {string.Join(", ", All.Select(p => p.Id))}.");
}
