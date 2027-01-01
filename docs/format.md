# The files

Seven files and a manifest, following Noor Interchange v0.4: glTF, metres, +Y up, right-handed. The origin is on the ground, in the middle of the lift shaft. In a sunken station it is on the sea bed, in the middle of the dock building.
`Exporter.cs` writes them, and `godot/check.gd` reads them the way a game would.

| File | What |
| --- | --- |
| `name.glb` | Closest level, with collision, lamps and markers |
| `name.lod1.glb`, `name.lod2.glb` | The same parts, coarser, without collision. `badfacility.nodeDistances` in the manifest suggests changing at 16 m and 34 m, **for each part**, not for the whole station |
| `name.noor.json` | The manifest |
| `name.recipe.json` | Makes the same station again |
| `name.facility.json` | The plan as data |
| `name.walk.bin` | The walking map |
| `name.plan.svg` | Floor plans |

**Same recipe, same bytes.** That holds for one version of the tool on one kind of machine (`same_platform`), as sines may differ elsewhere. For the same reason `created`
in the manifest is **not** the time of the export: it is a fixed date that belongs to the version of the tool. The `id` is a UUID version 5 made from the recipe.

`gltf_validator` says `not_run`, because the Khronos validator isn't part of the tool.

## name.recipe.json

Every setting has a default, so `{ "seed": 7 }` is a recipe. `badfacility help` lists the choices. Two lists come from the app:

| Key | Contents |
| --- | --- |
| `locks` | Rooms that stay. `room` is the id, `x`, `z`, `width` and `length` count squares of 0.5 m from the middle of the lift shaft. `corners`: what is cut off, as a triangle or a `notch`. `dice` decides what stands in the room, and `moved` lists what had to make way for a door. `storeys` only stands in the lock of an atrium: how many it goes through, from its floor up |
| `ways` | Doors and corridors that stay because all their `rooms` are locked. A door ends at a room, or at `#0`, `#1` for the corridors of the same entry |

Both have a `state`. `held`: the station is planned around it. `new`: somebody has just locked it, so this station was made without it. `released`: somebody has just
unlocked it, but this station was made with it. So the file always gives the station that was on the screen. With the next change that moves walls (`seed`, `purpose`, `size`, `depth`,
`angles`, `loops`, `atrium`, `prizeFloor`, `prizeWalk`) the new ones count and the released ones go. In a file written by hand, leave `state` out.

`prizeFloor` (`first`, `deepest`, `any`) and `prizeWalk` (metres) came with 0.5. Without them a recipe gives the station it gave in 0.4.1.

`site` came with 0.6: `underground`, or `sunken` for a station on the sea bed. Only a sunken one reads `dock` (`pool`, `collar`), `boat` (`width`, `length`, `height` in metres) and
`water` (the share of buildings with water in them, 0 to 0.6). In turn it doesn't read `floorDepth` and `angles`, and it refuses locks, `prizeFloor`, `prizeWalk`, more than three
floors, and one floor in size `small`.

## Nodes in the model

| Node | Meaning |
| --- | --- |
| `room_<id>` | The walls, floor and ceiling of a room. Pipes, lamps and stairs are nodes of their own |
| `<part>-colonly` | Collision, below the part it belongs to. Godot makes static bodies from the name, others read `extras.noor.collision` |
| `hull_<id>`, `outside_stairs`, `outside_lamps` | Only in a sunken station: the concrete of a building or passage, seen from the sea. See below |
| with `extras.moves` | A moving part. `works` is the way it belongs to, `axis` its direction, `rest` where it stands in the file, `max` how far it goes. **`kind` `slide`: position = position in the file + axis × (wanted − rest), in metres. `kind` `turn`: turn it about `axis`, through its own origin, by wanted − rest in radians** (right-handed). The game moves it, collision included |
| with `extras.glows` | The bright part of a lamp or sign. Its lamp stands in `lamps` |
| with `extras.prop` | An empty node where a prop belongs. There is no model |
| `Dock`, `Water_<section>`, `Hide_<id>` | Only in a sunken station: empty nodes with `extras.badfacility`. See below |
| `Marker_...` | Interchange markers: `entrance`, `spawn.player`, `door`, `passage` in pairs, `nav.link`, `light` |

Emergency lamps that burn are real glTF lights. All others are `light` markers with a `state`: `off` waits for the generator, `on` burns from the start, as in a
working station. The game makes lights of them, so without a game even a working station is dark.

A lift has a pair of `nav.link` for each two neighbouring stops. With two stops they are called `lift_a_top` and `lift_a_bottom`, with more `lift_a_1_top` and so
on, counted from the top.

**Missing in Interchange:** a marker for the place of a prop, and one for something to operate. BadFacility invents neither. Props are plain nodes with
`extras.prop`, and switches, buttons and handles stand only in `facility.json`. For a dock, standing water and a hiding place there is no marker either. So they are plain nodes too,
and `extras.badfacility` says what they are with `kind`:

| Node | Contents |
| --- | --- |
| `Dock` | `dock` (`pool`, `collar`) and `boat`, its size. The node stands in the middle of the docked boat and looks along it |
| `Water_<section>` | Stands at the height of the water. `section`, and the `pump` that empties it. **There is no water in the model**, the game draws it |
| `Hide_<id>` | `kind` `locker` or `niche`, and how many it `fits`. It looks into the room |

A sunken station has `spawn.player` where one steps out of the boat, and two `entrance` markers: `dock_entrance` (`main`) and `escape_entrance` (`service`), the diver's lock.

**Outside** every building and every passage has one node `hull_<id>` with its walls, legs, fins and pipes, and there are `outside_stairs`, `outside_lamps` and a node for the glowing part of each lamp. They
belong to no room, so a game draws them when somebody is in the sea or looks out of a window. Two things to know:

- They are large, so their coarser levels come later than those of rooms. The manifest has `badfacility.nodeDistances` for what is inside and `badfacility.hullDistances` for what is outside, in
  metres to the nearest point of the node.
- In level 2 the windows of the hull are closed with dark panes. Seen from so far away, the rooms need not be drawn.

There is no sea bed in the model. Legs, plinths and fins reach 2.5 m below height 0.

## name.facility.json

Points on the floor plan are `[x, z]`, points in space `[x, y, z]`. Ids are unique, and `index` is the number used by the walking map.

| Key | Contents |
| --- | --- |
| `floors` | Heights: the ground first, then downwards |
| `ground.level` | Outlines to level, with `height` and a `soft` edge |
| `ground.holes` | Outlines to leave out of the ground. Buildings cover at least `slack` metres more on each side |
| `ground.clear` | Outlines without rocks and plants |
| `rooms` | `kind` (room, corridor, vent, shaft, building), `job`, `department`, `floor`, `storeys`, `node`, box from `min` to `max`, `outline` (of a round hall too, with many corners), `roles` (an atrium has the role `atrium`), and `sees`: the rooms to draw while standing in this one |
| `ways` | Everything between two rooms. `between` has `null` for the open. `circuit`: needs that power. `opensByHandFrom`: from this room it opens without. `nodes`: its leaves |
| `ways` of kind `lift`, `ladder` | They come last. `bottom`, `top`, and `facing`, the direction in which one looks while climbing. Hang the body about 0.5 m in front. A lift has `stops`, the heights of its floors from the top down, and `rooms`, the room at each |
| `circuits` | `source`, whether it is `on` at first, and what it `feeds` |
| `controls` | `switch`, `button` and `handle`, with what each `works` |
| `lamps` | `state`: emergency, on, off or broken. Strength in `candela` |
| `signs` | What stands above ground because of what lies below |
| `buildings`, `fixtures` | Outlines and heights, for maps and for cover. The `ring` of a round hall is its balcony, and its outline that of the whole hall. An atrium has one for each storey but the lowest. A `bridge` there is two bridges and the walk around the machine between them, and a `perch` the platform a ladder begins on |
| `places` | Where props belong, in the words of `badprops slot`. `way` is the direction the prop faces |
| `walk` | Name of the map, its levels, and the bodies it was made for |
| `proof` | Every rule with its result. `mesh_prize` names the floor of the prize and the metres from the generator |

A ride that has begun should be finished. The walk mode does that. A game that cuts the power while the car is between floors leaves people in the shaft.

### Of a sunken station

`"site": "sunken"`. **Height 0 is the sea bed**, and there is no `ground`. `badfacility plan` writes the same data from the plan alone, without lamps, places and walking map, and says `"model": false`.
`floors` begins with the sea bed, then come the floors from the top down. What is not listed here means the same as above.

| Key | Contents |
| --- | --- |
| `dock` | `kind`, `room`, `opening` (the pool, or the hatch in the wall), `clear` (to be kept free of rock), and `arrival`, where one stands after stepping out, and the docked `boat`: `at` is its middle, `facing` the direction it lies in, `size` its width, height and length |
| `blocks` | The buildings: `theme` and `rooms` |
| `buttresses` | Fins on the outside, from the sea bed up to the ceiling of the floor `upToFloor` |
| `outside.hulls` | For each building and passage its `node`, what it `belongsTo`, and the height of its `roof` |
| `outside.nodes` | All nodes that stand in the sea |
| `outside.tower` | The top of the tower, a landmark. `null` if there is none |
| `outside.platform`, `outside.stairs` | In front of the divers' hatch. The stair is a line of points from its upper end to the sea bed, or `null` where there is no space for one |
| `outside.lane` | The way of the boat to the dock, 25 m out into the sea. Keep it free of rock |
| `lamps` outside | Their `room` is `null`. The circuits feed them as `outside_lamps` and `outside_emergency_lamps` |
| `sections` | What fills with water as one. `rooms`; `ways` that lead out of it; `state` (`dry`, `part`, `flooded`); `water`, the height at the start, or `null`; `volume` in m³; `spill`, the lowest edge of its openings; `pump`, a control |
| `sections.levels` | Pairs of height and volume below it, every half metre. Between two of them one may interpolate. What stands in the rooms is not taken off |
| `airlocks` | `room`, and its two `doors`, the inner one first. They may never be open together |
| `ways` of kind `bulkhead` | A pressure door. `turns` of its wheel, the `seconds` that takes, and how many metres away it is `heard` |
| `ways` of kind `ladder` | Also `between`, the lower room first |
| `windows` | `outline` of the glass in space, and `facing`, the direction one looks out. They are not among the `ways` |
| `hides` | `kind` (`locker`, `niche`), `at` the foot of the wall, `facing` into the room, and how many it `fits` |
| `controls` of kind `pump` | `works` is the section it empties. It needs the circuit `main` |
| `rooms` | Also `section` |

## name.walk.bin

Little-endian. Square number k has its **middle** at k × 0.5 m. The map was measured on the finished collision mesh, with every door open. In a sunken station the hatches to the sea are shut, broken doors stand as they are, and **water is left out**: a game has to check its depth itself.

| Part | Contents |
| --- | --- |
| Head | `BFWM`, int version (2), float size of a square (0.5), int number of levels L, int number of links K |
| L times | float from, float to (heights), int x0, int z0, int nx, int nz |
| For each level, nz × nx squares of 8 bytes, x fastest | See below |
| K times | int number of the climb, counted among the ways of kind `lift` and `ladder`; int 1 for a lift; bottom as int level, x, z; top likewise; float width, float height of who fits |

| Byte | Contents of a square |
| --- | --- |
| 0, 1 | short, height of the floor in centimetres. -32768: nobody can stand here, ignore the rest |
| 2 | The lower 8 bits of the `index` of the room |
| 3 | The lower 8 bits of the `index` of the way whose opening this is |
| 4 | Free width here, in twentieths of a metre |
| 5 | Free height here, in twentieths of a metre |
| 6 | Bits 0 to 3: one can go to +X, +Z, -X, -Z. Bit 4: only crouching |
| 7 | The upper bits: 0 to 3 for the room, 4 to 7 for the way. All 12 bits set, 4095, means none |

The neighbour of a square may lie on another level, on stairs for example: take the one whose height is nearest, at most 0.62 m away.
Bytes 4 and 5 tell whether something larger than a person fits. The bits in byte 6 were measured for the person.
