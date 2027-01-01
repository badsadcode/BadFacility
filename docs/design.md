# BadFacility

**A generator for places people dug into the ground, and for the base on top of them.**

Bad Ideas Works | Design document v0.2, 2026-12-31 | Step 1 is built as an app, nothing is in the game yet

This is the tool's own copy. It began in the folder of the first game that will use it. What concerns only that
game stays there, so section 9 is short here.
What step 1 really builds, and where it differs from this plan, stands in section 11 and in the README. The files are described in
[format.md](format.md).

**How to read it.** What Tom asked for is marked **(Tom)**. Everything else is Sage's proposal and stays open until Tom says yes. Numbers
are starting points for tests. The questions for Tom are in section 13.

| If you want to know | Read |
| --- | --- |
| What it makes | 1 to 3 |
| How the two halves belong together | 4 |
| How each half is built | 5 to 7 |
| What a game gets | 8 and 9 |
| What we build first | 11 |

---

## 1. In one minute

BadFacility makes underground complexes: military bases, laboratories, shelters, mines with offices, levels under levels **(Tom)**. If asked,
it also makes the base above ground that belongs to them, smaller than what is underground, or not that much smaller **(Tom)**.

Both halves come from **one plan**. The cooling tower stands there because a reactor is below it. The fan house stands over the shaft that
brings air down, and that shaft has a ladder. Someone who can read the surface knows what waits underneath.

The first game that uses it is not the only customer **(Tom: it should do a lot more than this game needs)**. The generator knows nothing about
any game's story or monsters. It knows rooms, doors, power, ladders and ways out.

**BadDepths** is a different, later generator, for underwater bases **(Tom)**. A station on the sea bed that one reaches by
submarine is a type of its own here in BadFacility (section 14).

## 2. What it is for

| Must be true | Means |
| --- | --- |
| **It looks finished** | Walls with panels, pipes, frames and lamps. Not a grey test map |
| **It makes sense** | Every room has a job, and stands near the rooms it works with |
| **It can always be played** | Every goal can be reached, and nobody can get trapped. Measured, not hoped |
| **Eight fit** | Wide enough for a squad with bots, with more than one way into a fight |
| **Enemies fit too** | The file says who can walk where, so no game has to guess |
| **It belongs in the ground** | It takes a piece of the game's own terrain and says what to cut and what to level |
| **Same recipe, same place** | Byte for byte, so that a game can send a seed instead of a level |

**What it doesn't do:** natural caves (BadCaves), props (BadProps), towns (BadVillages, Tecton), ships (BadDerelict), and the rules of any mission.

### What comes from BadLevel, and what doesn't

BadLevel is the inspiration for the **features only (Tom)**: no code and no solutions are taken over. For this document its documentation and
pictures were read, not its source.

| BadLevel can | BadFacility |
| --- | --- |
| Plan the mission first: goals, keys, loops, secrets | Keeps the idea. Plans departments, power and shafts in the same step |
| Prove that a level can be finished | Keeps the idea, for eight people and for enemies too, on the finished collision mesh |
| Give rooms a job, sorted into sectors | Keeps the idea. Jobs have neighbours they need, and things they show above ground |
| Lifts, ladders, stairs, vents, flooded rooms | All of them, some later (section 5) |
| One dial for each feeling, such as claustrophobia | Fewer dials with plainer names |
| Build on a grid of 1 m cells, where walls are what is left between rooms | Rooms are exact shapes with real walls of 0.3 to 0.6 m |
| Blockouts for an artist to finish | Finished rooms |
| Quake maps, dungeons, markets, arenas | No. BadLevel does that well and stays what it is |

## 3. What can be ordered

A **recipe** is a small file. Everything has a default, so `badfacility make --seed 7` already gives a place.

| Setting | Choices | Does |
| --- | --- | --- |
| `purpose` | `military`, `laboratory`, `power_station`, `mine_head`, `data_centre`, `shelter`, `prison`, `storage`, `black_site` | Which departments and rooms there are |
| `parts` | `underground`, `surface`, `both` | What is built. The plan is always made for both |
| `size` | `small` (6 to 10 rooms), `medium` (about 12), `large` (15 to 20) | Rooms on each storey of the underground half, without corridors |
| `share` | 0.15 to 0.9 | Floor area above ground compared with below. This is Tom's "not that much smaller" |
| `atrium` | `none`, `sometimes`, `always` | Whether the round hall is open through up to four storeys, with balconies and bridges |
| `prizeFloor` | `first`, `deepest`, `any` | On which floor the locked room with the prize lies |
| `prizeWalk` | 0 to 150 m | How far it is at least from the generator, on foot by the shortest way |
| `depth` | 1 to 6 floors | How many floors lie under each other |
| `style` | `industrial`, `bunker`, `clean`, and more later | Walls, floors, frames, lamps |
| `condition` | `working`, `abandoned`, `wrecked`, `burnt`, `overgrown` | Dirt, damage, how many lamps still burn |
| `owner` | A colour and a text | Stripes, signs, screens |
| `ways_in` | 2 to 6 | Lifts, stairs, ladders, ramps, hatches, a breach into a cave |
| `loops` | 0 to 1 | How often there is another way round |
| `ground` | A piece of terrain, or nothing for flat | What the surface half has to fit |
| `people` | Radius and height of the largest player and of each enemy | What has to fit through what (section 6) |
| `seed` | A whole number | Everything the other settings leave open |

**It is meant for other games too.** The same tool gives a horror game a dark laboratory without a surface, a stealth game a guarded base without a
basement, and a survival game a shelter with a hatch in the woods. None of that needs new code, only another recipe.

## 4. One plan for both halves

This is the heart of the tool. Neither half is generated alone. First comes a plan of the whole place, then each half is built from it.

### 4.1 What is in the plan

| In the plan | Example |
| --- | --- |
| **Rooms**, with job, department, size and floor | Generator hall, energy, 14 x 12 m, floor -1 |
| **Shafts**: whatever goes through the ground | Lift from floor 0 to -3, air shaft with a ladder, stairs, ramp, cable duct |
| **Ways**: doors, corridors, vents, ladders, lifts | With width, height, and what they need: power, a key, a charge |
| **Circuits**: what feeds what | Generator → distribution room → lamps and doors of the laboratory |
| **Signs**: what the surface shows of the rooms below | Reactor → cooling tower |
| **Roles**: what a place is good for in a mission | "Can be defended", "heavy things fit out from here" |

Each thing has one id. A lift is **one** thing with a stop upstairs and stops downstairs, not two lifts that happen to match.

### 4.2 The order of work

1. **Read the recipe** and the piece of terrain.
2. **Choose the departments and rooms** for this purpose and size.
3. **Place the shafts.** They come first, because a shaft has to suit the terrain above and the rooms below at the same time.
4. **Connect** departments, circuits and ways. Add loops and locks.
5. **Lay out the underground half**, floor by floor, around the shafts.
6. **Lay out the surface half** around the same shafts, with the signs over their rooms.
7. **Prove it** (section 6). If something fails, only the step that caused it is tried again.
8. **Build** walls, openings, stairs, collision and coarser levels.
9. **Dress it**: pipes, lamps, signs, places for props, damage.
10. **Prove it again** on the finished collision mesh, then write the files.

### 4.3 What the surface tells

| Below | Above |
| --- | --- |
| Reactor or large generator | Cooling tower or exhaust stack, transformer yard |
| Laboratories | Filter house, many small vents, gas tanks behind a fence |
| Main lift | Lift house with a wheel tower, loading yard, road to the gate |
| Quarters | Air intakes, water tank, a sad bench where people went to smoke |
| Command centre | Masts, dishes, the best fence |
| Storage | Ramp wide enough for vehicles, containers |
| Prison or black site | Far too many guards for such a small building |

- **The signs don't lie.** A tower without a reactor would teach players to stop looking. A recipe can ask for a decoy, and the file then says so.
- **They work both ways.** Destroy the transformer yard and the lamps below go out. Blow the intake and a department fills with smoke. The file holds
  the connection; the game decides what it means.

### 4.4 The rule that keeps it honest

The plan is always made for both halves, even if only one is built. Each half then draws from its own random numbers. So **switching the surface on
doesn't change a single wall below**, and a test compares the files to prove it.

With `parts: underground`, each shaft ends in a hatch, a small hut or a portal, whatever the terrain allows. With `parts: surface`, the shafts end
behind a locked door or a dead lift.

## 5. The underground half

### 5.1 Departments and rooms

A department is a group of rooms with a common job, a colour and usually its own circuit and door. Between departments lie checkpoints.

| Department | Rooms |
| --- | --- |
| Entrance | Lift lobby, guard post, changing room, decontamination |
| Energy | Generator hall, reactor, distribution, battery room, fuel |
| Research | Laboratory, test chamber, sample store, observation room, containment cells |
| Command | Control room, server room, briefing room, radio room |
| Military | Armoury, barracks, shooting range, vehicle hall |
| Living | Quarters, mess hall, kitchen, washroom, sickbay |
| Technical | Workshop, pumps, air plant, storage, maintenance tunnels |
| Cells | Cell block, interrogation, guard gallery |

Rooms ask for neighbours. A control room wants a window onto what it controls. A kitchen stands beside the mess hall. Nothing loud lies beside the
quarters, except in the cheap ones.

### 5.2 Shapes

- Rooms are rectangles, L-shapes, or rectangles with cut corners. Round halls for reactors and silos come in step 2.
- Outlines lie on a grid of 0.5 m, so that props, doors and panels line up. Floors can be at any height.
- **Halls are tall.** Each complex gets at least one space over 8 m high, with catwalks. After ten corridors, somebody should say "oh".
- Floors overlap: one looks from a gallery into the hall below, or drops through a broken floor.

### 5.3 Ways up and down

| Way | Clear size | Needs power | Notes |
| --- | --- | --- | --- |
| **Lift** | Car of 4.5 x 4.5 x 3 m | Yes | Eight people and one heavy thing |
| **Ladder** | Shaft of 2 x 2 m | No | One behind the other. Landing after 15 m at most |
| **Stairs** | 2.4 m wide | No | Collision is a slope, because game characters stumble on steps |
| **Ramp** | 5 m wide, up to 12 degrees | Its gate | For vehicles. Long, so only in medium and large ones |
| **Vent** | 1.3 x 1.3 m, or 2.2 m wide and 1.5 m high where swarm monsters should fit | No | Crouching. A short cut between two rooms, never the only way |
| **Hole** | 2 m or wider | No | A collapsed floor. One way down |
| **Breach** | 3 m or wider | No | Where a cave meets the facility (9.3) |

**The golden rule for ladders:** from every floor there is always a way out that needs no power.

### 5.4 Looks

- **Real walls.** Skirting, panels, a cable tray at the top, frames around doors, columns where the span asks for them.
- **A style is data:** profiles, panel widths, materials, lamps, colours. A new style shouldn't need new code.
- **One set of textures for each style**, shared by all its rooms. Shade in corners lies in the vertices, as in BadCaves.
- **Pipes and cables go somewhere.** They follow the circuits of the plan, so one can follow the cable from a dark lamp to the generator.
- **Signs help.** Department colour on the walls, arrows to the exit, a floor plan in the lobby that is drawn from the real one.
- **Props are places, not models.** BadFacility leaves a place with type, size, mount, tags and seed, in the words that `badprops slot` already reads.

### 5.5 What can break or change

| Thing | States in the file |
| --- | --- |
| Door | Open, shut, locked, broken |
| Lamp | On, emergency, off, broken |
| Lift | Where it stops, how fast, and what it does without power: stays where it is |
| Marked wall panel | Whole or blown open. The way behind it is already known to the walking map |
| Glass | Whole or gone |
| Collapse | A ceiling that can come down and close a way. Never the last one out |

## 6. The proof

A level that fails one of these isn't written. The numbers assume the first game's person, a capsule 0.70 m wide and 1.86 m tall, who can pull
himself up edges of about 2.6 m. The recipe can change them.

| Check | Rule |
| --- | --- |
| **Everything can be reached** | From each way in to every room and every goal, on foot |
| **Nobody gets trapped** | From every place one can reach, there is a way out without power, keys or help |
| **Keys come before their doors** | And no lock can be closed for good |
| **The squad fits** | Main corridors at least 4 m wide, side corridors 2.8 m, doors 2.2 m, ceilings 3.2 m |
| **Rooms to defend can be defended** | Two to four ways in, cover on the inside, and one quiet way out |
| **Heavy things get out** | A way of at least 2.5 m wide, without ladders, from each place for heavy cargo to the surface |
| **Enemies have their own ways** | For each enemy size: which ways fit, and at least two different routes to each room to defend |
| **No long shooting gallery** | A line of sight over 45 m only where the plan wants it |
| **The surface sits on the ground** | No floating corner, no buried door, nothing steeper than 35 degrees on a path |
| **The files are sound** | No gaps between rooms, collision closed, glTF valid |

The largest swarm monster of the first game is almost 2 m wide and 1.3 m high, which is why doors are 2.2 m wide and not 1 m as in a real office.

Then the tool **walks**: a body of the real size goes through the finished collision mesh to every room and back, as BadCaves and BadDerelict already do.

**Roles.** The proof also tells what each place is good for, and writes it down. Missions pick from these, so the generator never needs to know a mission:

| Role | Promise |
| --- | --- |
| `power_source` | Feeds at least two departments, and can be reached without power |
| `hold` | A room to defend, as above |
| `prize` | At the far end, behind at least one lock or danger |
| `heavy` | Heavy cargo fits out from here |
| `nest` | Large, low light, at least one way that enemies fit through and people don't |
| `overlook` | One sees another important place from here |
| `escape` | A second way out, far from the first |

## 7. The surface half

### 7.1 What it builds

- **Plot:** a fence or wall with one main gate and at least one weak spot, a yard, roads between what has to be reached by vehicle.
- **Buildings** of one to three floors: lift house, guard house, barracks, garage, workshop, office, filter house, control tower.
- **Machines:** cooling towers, stacks, tanks, transformers, masts, landing pad.
- **Cover** where people fight: containers, barriers, walls, placed so that no yard is empty and none is a maze.
- **Roofs one can climb.** Someone will. So they get ladders, edges and something to hide behind.

### 7.2 Closed and open buildings

A building is **open** (rooms inside, windows, doors) or **closed** (a shell). Every building over a shaft is open, and so is at least every
third one of the others. A closed one looks closed: shutters, no handle. Nobody should run along twelve doors to find the real one.

### 7.3 Fitting the ground

The game hands over a piece of its terrain. BadFacility answers with four things:

| Answer | Means |
| --- | --- |
| `level` | Areas the game must level, with height and a soft edge |
| `holes` | Outlines where the ground must be left out, drawn and for walking |
| `clear` | Areas without rocks, trees and grass |
| `roads` | Lines with a width, for the game's own ground texture |

It chooses a plot with little slope, builds on two or three terraces if there is none, and on a steep hill it uses a **portal** into the slope
instead of a hole. Buildings have foundations that go 1.5 m deeper than the ground needs.

### 7.4 Why this half is the expensive one

Underground, walls hide everything beyond the next door. Above ground everything is seen at once, from 300 m and from every side. So the surface
half needs coarser levels for whole buildings, and one simple shape for the entire base from far away. That's why it comes last (section 11).

## 8. The files

BadFacility follows [Noor Interchange](https://github.com/badsadcode/NoorEngine/blob/main/docs/interchange/NOOR_INTERCHANGE.md): glTF, metres, +Y up,
right-handed, forward +Z.

| File | What |
|---|---|
| `name.glb` | Closest level. One node for each room, corridor, building and moving part, plus collision, lamps and markers |
| `name.lod1.glb`, `name.lod2.glb` | The same nodes, coarser |
| `name.noor.json` | The manifest: size, seed, files, counts |
| `name.recipe.json` | Makes the same place again |
| `name.facility.json` | The plan as data: everything in 8.1 |
| `name.walk.bin` | The walking map (8.2) |
| `name.plan.svg` | Floor plans, for people and for a map in the game |

**The origin is on the ground, in the middle of the main way in.** Underground lies below y = 0.

### 8.1 `name.facility.json`

Shortened, to show the idea:

```json
{
  "format": "badfacility/1",
  "purpose": "laboratory", "parts": "both", "floors": [0, -14],
  "ground": {
    "level": [ { "outline": [[-9, -7], [9, -7], [9, 7], [-9, 7]], "height": 0, "soft": 6 } ],
    "holes": [ { "outline": [[-2.5, -2.5], [2.5, -2.5], [2.5, 2.5], [-2.5, 2.5]], "slack": 1.0 } ]
  },
  "rooms": [ { "id": "generator_hall", "department": "energy", "floor": 1, "node": "room_generator_hall",
    "min": [12, -14, -6], "max": [26, -5, 6], "roles": ["power_source", "hold"], "sees": ["guard_post", "laboratory"] } ],
  "ways": [
    { "id": "lift_a", "kind": "lift", "stops": [0, -14], "speed": 2, "circuit": "main", "node": "lift_a_car" },
    { "id": "ladder_a", "kind": "ladder", "bottom": [44, -14, 0], "top": [44, 0, 0], "facing": [0, 0, 1] },
    { "id": "door_4", "kind": "door", "between": ["guard_post", "generator_hall"], "width": 2.4, "height": 2.6, "circuit": "main" }
  ],
  "circuits": [ { "id": "main", "source": "generator_1", "feeds": ["lift_a", "door_4", "lamps_laboratory"] } ],
  "signs": [ { "below": "generator_hall", "above": "stack_1" } ],
  "places": [ { "at": [3, -14, 2], "way": [0, 0, 1],
    "prop": { "type": "weapon_locker", "size": [1, 2, 0.5], "mount": "floor", "tags": ["scifi"], "seed": 5 } } ]
}
```

- `sees`: draw these rooms while standing in this one, hide the rest. A shut door hides what is behind it.
- Moving parts are nodes with their movement as data. **The game moves them**, as with BadDerelict's doors and lifts.

### 8.2 The walking map

For each floor a grid of 0.5 m squares: can one stand here, how high is it, how wide is the space, which room is it. Between floors there are links for
ladders, lifts, drops and vents, with the size of who fits. Broken panels are links that are closed until the game opens them.

A plain grid, because every game can read one, and because bots of the first game already find their way with a grid of distances.

### 8.3 Where it touches the studio's rules

- Interchange knows `door`, `entrance`, `passage`, `nav.link`, `trigger`, `spawn.enemy` and `pickup`. BadFacility uses those as they are.
- **Missing there:** a marker for a prop's place, and one for something to operate, such as a switch. NoorLevel has already written a proposal
  with `prop` and `interact`. BadFacility needs the same two and should support that proposal instead of inventing others.
- The newer Bad generators write their own `.json` instead of the manifest. See question 3.

## 9. Around it

### 9.1 What a game has to bring

- A ground that can have holes. **Tested on 2026-12-31 in Godot 4.8 with Jolt:** a height map with missing points lets a ray through, and the ground around it
  stays solid. The edge follows the grid of 1 m, so the building must cover up to a metre on each side. The drawn ground needs the same hole.
- Somebody who can climb a ladder, and a lift that carries people. Over a network its height should follow from a shared clock.
- Bots and monsters that find their way on several floors, for example with the walking map from 8.2.
- Sun, fog, wind and grass that fade out below ground.

### 9.2 Missions

They belong to the game. BadFacility only promises roles (section 6), and a mission picks from them.

### 9.3 Together with the other generators

| Tool | Part |
| --- | --- |
| **BadCaves** | The cave behind a breach. BadFacility leaves an opening of known size and asks for a cave mouth that fits. BadCaves expects its mouth in a hillside today, so this needs a change there |
| **BadProps** | Everything that stands in a room. It already has generators, lockers, cabinets, pipes and tanks. Lab benches, server racks and lift controls are missing |
| **BadDerelict** | Vehicles in the garage and the yard |
| **BadMonsters** | Whoever moved in |
| **BadSFX** | Hum, drip, lift, alarm. Tom approves them, as always |

## 10. The tool itself

- **C# and .NET 10**, like the newer generators, without other libraries in the core.
- **App:** a cutaway view with a slider for the floor, the plan as a drawing, both halves on and off, and a walk mode with working lift, doors and ladders.
- **Command line:** `make`, `plan` (drawing only, fast), `check`, `survey` (many seeds, one table), `help`.
- **Tests:** the proof over many seeds, the same bytes twice, both halves switched on and off (4.4), and a check in Godot that walks through a real export.
- **Everywhere the same:** own mathematics for sine and the like, so that a seed gives the same bytes on every computer.

| Budget, to be measured in step 1 | At most |
| --- | --- |
| Time for a small one | 5 seconds |
| Triangles in view underground, close up, with props | 250,000 |
| Lamps with shadows in view | 4 |
| A small one on disk, all files | 30 MB |

**How a game gets its facilities.** At first from a **bank**: twenty finished ones come with the game, and a mission says which. Making them while the
players sit in the dropship is possible later. The game would start the command line program for that, so files stay the only connection.

## 11. The steps

### Step 1: one hole, one lift, one ladder

![Step 1 in cross-section](images/badfacility-step1.svg)

**The place:** a small abandoned research station, 14 m below the ground.

| Part | Contents |
| --- | --- |
| **Above** | Lift house (about 14 x 10 m), ladder hut (3 x 3 m) about 40 m away, one exhaust stack over the generator hall |
| **Shafts** | One lift, one ladder with a landing halfway |
| **Seven rooms** | Lift lobby, guard post, generator hall (9 m high, with a catwalk), control room with a window into the hall, store, laboratory, shaft room |
| **Ways** | One loop, one shut door that needs power, one vent wide enough for swarm monsters |
| **Style** | `industrial`, `abandoned`. One style, done properly |
| **Circuits** | Emergency light at first. The generator brings lamps, the door and the lift |
| **Variation** | At least ten seeds that differ in layout, not only in props |

**The walk that tries everything.** Ride down. The power dies, and the lift with it. Get to the generator hall and start the machine. With light back, the
laboratory opens. Leave by lift or by ladder. It can't be done without testing hole, lift, power, walking map, and a ladder that works when nothing else does.

**The order of work.** The app comes first **(Tom)**. The first draft of this document began with a grey-box test in the game; that was turned around.

1. **The plan:** recipe, seed, rooms, shafts, circuits, ways, roles, planned for both halves. Floor plan as a drawing, and the proof on the plan.
2. **The app:** settings, seed, floor plan, the station cut open, and the command line.
3. **The rooms:** walls, doors, tall hall, shafts, vent, collision, walking map, and a walk mode with working lift, ladders and doors.
4. **The look:** the industrial style, lamps, pipes, dirt, places for props.
5. **The files** of section 8, tried in Godot.
6. **The game, later and in its own project:** first a hole, a lift and a ladder that host, guests, bots and monsters can use together, then the mission. The risk
   that the first draft wanted out of the way early is still there: nobody has yet ridden this lift over a network.

**Added while it was built (Tom):** a few storeys, open halls, big staircases, warehouses, and rooms and corridors that are not only square. So step 1 has taken
some of step 2 with it.

| Planned | Built |
| --- | --- |
| One floor | One to three, 8 m apart, two unless the recipe says otherwise. The lift serves only the ground and floor 1; stairs and ladders lead further down |
| Seven rooms | Those seven on floor 1. Below it a stairwell, a great hall, a warehouse, and smaller rooms such as workshop, archive, pump room and barracks |
| Rectangles, L-shapes, cut corners | Also octagons and diagonal corridors, always at 45 degrees. **Nothing is truly round yet** |
| Lift house 14 x 10 m, ladder hut 3 x 3 m | About 12 x 10 m and 5.3 x 6.3 m. The hut has to cover the hole in a ground with points 1 m apart |
| Ladder shaft 2 x 2 m, landing halfway | 2.5 x 2.5 m without a landing, because one storey is less than 15 m |
| Vent 2.2 x 1.5 m | 2.3 x 1.5 m |
| Main corridors 4 m wide | Every corridor is at least 2.8 m wide; the proof asks for no more |
| Heavy cargo | The check is there, but no place promises it, so it proves nothing yet |

**Done when**, for the tool

- [x] One can choose a seed, look at a station cut open, and walk through it, riding the lift and climbing the ladder.
- [x] Ten seeds differ in layout, not only in props.
- [x] 200 seeds in a row pass the proof, and `survey` says why any fail.
- [x] The same recipe gives the same bytes twice.
- [x] A real export loads in Godot 4.8, and a body of 0.70 x 1.86 m reaches every room and leaves by the ladder. Tried with 5 stations.
- [ ] Tom walked down there, and it was creepy, or funny, or both. If it was neither, step 2 waits.

**Not in step 1:** a surface base, more styles, caves, flooding, heavy cargo, collapses, damage to walls, keys, making facilities while the game runs.

### Step 2: a real complex

Medium and large sizes, a ramp, a lift to every floor, and truly round halls. All departments, two more styles, breakable walls, collapses, keys, the breach into
BadCaves. 

**Built so far (0.6):**

- [x] A lift to every floor, in about four of five stations. The rest keep their stairs and ladders for it.
- [x] Round halls: one per station with two or more storeys, two storeys high, 16.5 to 19.5 m across, with a balcony. A door leads to it from the storey above where a
  corridor finds a way, otherwise two ladders from below. A hall with doors on all sides has none; 34 of 60 had one.
- [x] Four purposes, each with its own rooms, prize, big hall and machine. They are data in `Plan/Purpose.cs`.
- [x] Two more styles, and the condition `working`.
- [x] Locked rooms (0.3): one keeps the rooms one likes and plans the rest anew. They keep place, shape and contents, and the ways between them stay too.
- [x] Medium and large sizes (0.3), and up to six storeys. The heart, as large as a small station, is planned first on all storeys. Then each gets wings: a corridor
  with rooms on its sides, and more big halls below.
- [x] Atriums (0.4): a round hall 19.5 to 22.5 m across and two to four storeys high. Its place is drawn before any room is planned and then treated like a locked room, so
  every storey is planned around it. Four storeys is the limit: from one balcony through the door of another one never sees farther than the 45 m of section 6.
- [x] The prize on the deepest floor, or wherever the seed wants it, and a shortest walk from the generator to it (0.5).
- [x] Sunken stations, section 14: floor plans, data and proof (0.6), the inside (0.7), the outside (0.8).
- [ ] Open stairs from balcony to balcony, and windows from the rooms beside an atrium.
- [ ] A ramp, collapses, breakable walls, keys, decontamination, the way into BadCaves.

### Step 3: the surface base

The whole of section 7, `share` as a slider, `parts: surface` for bases without a basement. In the game these can replace the one outpost
that is placed by hand today.

### Later

Up to six floors, more purposes and styles, flooding, facilities made during the flight, silos with rockets.

## 12. Risks

| Risk | What we do about it |
| --- | --- |
| **We build generators instead of the game.** DESIGN.md already warns of this | Step 1 is small. Step 2 only starts once a station from step 1 has been in the game and was fun |
| The game's one-height world is deeper in the code than it looks | Not found out yet, because the app came first. It should be the first thing tried in the game |
| Bots and ladders | They only need to climb straight and one after the other. No fighting on ladders |
| The lift jitters over the network | Everybody computes its height from the same clock. Tested with delay and lost packets from the first day |
| All rooms look alike | One style done well, tall halls, department colours. Tom sees pictures of ten seeds before more rooms are made |
| Dark corridors get boring | Loops, windows between rooms, one great hall, and an end in sight. A mission takes 15 to 20 minutes, not an hour |
| The surface half is a second generator | It comes last, and the first two steps are worth having without it |
| Too many rules, and no seed passes | `survey` counts why seeds fail. A rule that rejects more than a third gets looked at |

## 13. Questions for Tom

1. ~~Is the name BadFacility final?~~ Yes **(Tom, 2026-12-31)**.
2. **Who lived there?** Step 1 is an abandoned research station.
3. **Noor Interchange or not?** The studio's rules ask for it, the newer Bad generators don't follow it. This document follows the rules. If you have dropped it, sections 8 and
   8.3 get shorter.
4. **May the lift trap people for a moment?** Riding when the power dies is a great scene once. Proposal: only in the lobby in step 1, in the car later.
5. ~~Is the sunken station a new type in BadFacility, or BadDepths?~~ A new type in BadFacility (Tom). See 14.7.

## 14. A sunken station

A complex of concrete buildings **on the sea bed** instead of rooms in the ground. One arrives by submarine, and part of it is under water. The mood is the opposite of the big
halls: dark, cut off, and every sound counts. `"site": "sunken"` in the recipe asks for one.

**Built: the plan (0.6), the whole inside (0.7)** with collision, walking map, lamps and places for props, **and the outside (0.8).** One can walk through it and swim around it in the app.

![Floor plans of a sunken station](images/badfacility-sunken.svg)

### 14.1 What is different

| | In the ground | On the sea bed |
| --- | --- | --- |
| **Way in** | Lift house | A dock: a moon pool, or a docking collar in the wall, behind an airlock |
| **Way out without power** | Ladder hut | A diver's lock, at least 24 m from the dock |
| **Shape** | Rooms anywhere in the rock | **Brutalist concrete buildings (Tom):** blocks with one to three floors, overhangs, fins, deep windows, joined by passages. No capsules and no domes |
| **Floors** | 8 m apart, one to six | 4.5 m apart, one to three |
| **Large rooms** | Several halls and a round one | One great hall, 8.1 m high, with pillars, a tank and large windows |
| **Lines of sight** | Up to 45 m | Up to 25 m, or 35 m through the great hall or the dock |
| **Danger** | The dark | The dark and the water |

### 14.2 How it is planned

`SunkenPlanner` and everything else about it lies in `Plan/Sunken`. It shares rooms, openings, ladders, circuits, lines of sight and random numbers with the planner for the ground.

1. **Which buildings.** They stand on a coarse chequerboard, four or eight of them in a ring, so one can always walk around. The dock and the escape hang on the outside. There are
   6 in a small station, 7 or 8 in a medium one, 10 or 11 in a large one.
2. **Which of them are wet.** A flooded building may not cut off any other, and the one with the generator never floods on its main floor.
3. **Rooms.** A building is a **wing** (rooms along a corridor with a bend, and stairs), a **cluster** (rooms that open into each other), or the **great hall**. Each has a theme:
   energy, living, command, or the purpose of the station. Floors above reach out over the walls below, and the lowest ones stand back.
4. **Passages** join them, all on one floor, with a pressure door at each end. Each has two bends, so one never looks from one building through it into the next.
5. **Ladders and doors.** Rooms without a door to each other often get a crawl way.
6. **The prize** lies in the building that is pumped out last, behind a door that also waits for the generator.
7. **Screens.** Where a line of sight is still too long, a concrete screen goes into it. That is cover too.
8. **Pumps, windows, hiding places, fins.** The panel of each pump hangs where one gets to before it is needed, if possible in rooms that the last pump has made free.

### 14.3 Water

**A building is one watertight section**, and so is each passage and each airlock. Only pressure doors join sections. They are worked by a wheel: 6 turns, 8 seconds, heard 30 m away,
no power. Those with water behind them begin shut.

A section is `dry`, `part` or `flooded`. Through up to 1.0 m one can wade. The file says how high the water stands and how much of it there is below each half metre, and the game
draws it: **there is no water mesh.** What stands in the rooms is not taken off the volume.

**About a moon pool:** it only stays open because the air inside presses as hard as the sea outside. A game that lets the dock lose its air floods the dock.

### 14.4 What the proof asks

| Check | Rule |
| --- | --- |
| `dry_start` | From the dock one gets to the generator without power and without swimming |
| `pumps` | With the generator running, pump after pump, every room can be reached. No pump needs itself |
| `water` | The water shuts something off, if water was asked for |
| `trapped` | From every place one can get to, the dock and the diver's lock can both be reached without power, at the beginning and when all is pumped out |
| `escape` | They are at least 24 m apart |
| `airlocks` | Two doors each, both shut, and no way around. Only pressure doors join sections, and none stands open in the water |
| `stalker` | A body of 1.2 x 2.4 m can walk around through at least three buildings, past everything that stands there |
| `hide` | On that way round a hiding place is at most 22 m away on foot |
| `crawl` | At least two crawl ways |
| `sight` | The lines of sight of 14.1 |
| `ground` | No room touches the sea bed, and nothing is in the way of the boat |
| `whole` | In every room one gets from each door, ladder, switch and hiding place to all others. A hatch and a locker can cut a room in two |
| `size` | At least 15, 20 or 28 rooms, by size, and every floor that was ordered |

These are measured on the plan. On the finished mesh, with collision and furniture, the same questions are asked again:

| Check | Rule |
| --- | --- |
| `mesh_reach` | Every room can be reached from the dock once the pumps have run |
| `mesh_trapped` | From every square one gets to both ways out without power |
| `mesh_stairs` | All stairs can be walked |
| `mesh_stalker` | The large body gets through its whole round. Where two rounds only meet in a room that is part of neither, each counts for itself |
| `mesh_hide` | One can walk up to every hiding place, and a body fits in |
| `mesh_closed` | No gap in the collision |
| `walked` | A body of 0.70 x 1.86 m walks into every room, opening the heavy doors on its way |

`Furnisher` takes away furniture that stands in the way of the large body, of a switch, a pump or a hiding place.

### 14.5 The outside

`Build/Hull.cs` decides where there is concrete, and `Builder.Hull.cs` makes faces and details from it.

The hull is a grid like the plan: squares of half a metre, with a layer wherever the height of something changes. Each building and each passage fills its squares: one around every room, thicker roofs,
ledges where floors meet, parapets, and a tower on the building with the great hall. Equal neighbours become one large face, and where two bodies of concrete touch there is none. So there are no
gaps, no matter how the rooms lie, and few triangles.

- **Kept free:** the view from each window, the space in front of a hatch, and the way of the boat. Every other piece asks first whether its place is free.
- **Standing:** a building close to the sea bed stands on a plinth, all others on legs or slabs. Their feet go 2.5 m into the ground, so the ground of a game may be uneven.
- **Fins** run from the sea bed up the walls. Where an upper floor reaches out, they carry it.
- **The divers' hatch** has a platform, and a stair down to the sea bed where there is space for one.
- **Lamps:** red ones on batteries at the hatches and on the tower burn without power, white ones wait for the generator.
- **Far away:** the second level leaves out the small things, the third one the window frames as well, and it closes the windows with dark panes, because the rooms behind them are not drawn then.

| Check | Rule |
| --- | --- |
| `hull_closed` | Seen from the sea there is no gap. 60 rays into every room |
| `hull_boat` | Nothing stands in the way of the boat |
| `hull_inside` | Nothing from outside sticks out into a room |
| `hull_windows` | From every window one looks at least 3 m into the sea |
| `hull_stands` | Every building stands on something |
| `hull_stairs` | A body can go from the hatch over platform and stair to the sea bed |

### 14.6 The order of work

1. ~~Plan and proof~~ (0.6)
2. ~~Inside: rooms, pressure doors, windows, crawl ways, hiding places, props, the app~~ (0.7)
3. ~~Outside: concrete in large forms, fins, stairs, pipes, legs, lamps, coarser levels, swimming in the app~~ (0.8)

### 14.7 Name and place

**Decided (Tom, 2027-01-01): a new type in BadFacility,** not a tool of its own. One walking map, one proof, one app and one file format serve both.

### 14.8 Other kinds, one line each

- **Mine:** rough tunnels, a shaft with a cage, rails, collapsed galleries, a way into BadCaves.
- **Overrun:** walls broken through between rooms, growth, nests. Better a condition than a type, so that any station can have it.
- **Small bunker:** one floor, 6 to 10 rooms. Nearly there: `depth` 1 and `size` small, but without the generator hall.
- **Conditions** `overgrown` and `burnt`.
