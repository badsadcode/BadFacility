# The files

Seven files and a manifest, following Noor Interchange v0.4: glTF, metres, +Y up, right-handed. The origin is on the ground, in the middle of the lift shaft.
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
`angles`, `loops`, `atrium`) the new ones count and the released ones go. In a file written by hand, leave `state` out.

## Nodes in the model

| Node | Meaning |
| --- | --- |
| `room_<id>` | The walls, floor and ceiling of a room. Pipes, lamps and stairs are nodes of their own |
| `<part>-colonly` | Collision, below the part it belongs to. Godot makes static bodies from the name, others read `extras.noor.collision` |
| with `extras.moves` | A moving part. `works` is the way it belongs to, `axis` its direction, `rest` where it stands in the file, `max` how far it goes. **Position = position in the file + axis × (wanted − rest).** The game moves it, collision included |
| with `extras.glows` | The bright part of a lamp or sign. Its lamp stands in `lamps` |
| with `extras.prop` | An empty node where a prop belongs. There is no model |
| `Marker_...` | Interchange markers: `entrance`, `spawn.player`, `door`, `passage` in pairs, `nav.link`, `light` |

Emergency lamps that burn are real glTF lights. All others are `light` markers with a `state`: `off` waits for the generator, `on` burns from the start, as in a
working station. The game makes lights of them, so without a game even a working station is dark.

A lift has a pair of `nav.link` for each two neighbouring stops. With two stops they are called `lift_a_top` and `lift_a_bottom`, with more `lift_a_1_top` and so
on, counted from the top.

**Missing in Interchange:** a marker for the place of a prop, and one for something to operate. BadFacility invents neither. Props are plain nodes with
`extras.prop`, and switches, buttons and handles stand only in `facility.json`.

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
| `proof` | Every rule with its result |

A ride that has begun should be finished. The walk mode does that. A game that cuts the power while the car is between floors leaves people in the shaft.

## name.walk.bin

Little-endian. Square number k has its **middle** at k × 0.5 m. The map was measured on the finished collision mesh, with every door open.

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
