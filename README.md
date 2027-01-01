# BadFacility

Makes underground stations from a seed, with the lift house, ladder hut and exhaust stack that stand above them: one to six storeys, small, medium or large, a generator hall,
big staircases, open halls, halls full of racks, and a round hall with a machine in its middle, which can be an atrium: open through up to four storeys. Rooms can be octagons and
corridors diagonal. A game gets glTF models, collision, a walking map and the plan as data.

**Sunken stations** are a complex of concrete buildings on the sea bed, reached by submarine and partly under water, with pressure doors, airlocks, pumps
and hiding places. **New in 0.8: the outside,** brutalist concrete on legs, with fins, deep windows, pipes, lamps and a tower, and divers who swim around it. [Section 14 of the design](docs/design.md) tells how they work.

![A sunken station on the sea bed](docs/images/badfacility-outside.png)

![The dock of a sunken station](docs/images/badfacility-dock.png)

![Floor plans of a sunken station](docs/images/badfacility-sunken.svg)

A Bad Ideas Works tool. This is version 0.8 of [the design](docs/design.md).

| Purpose | Its prize | In its round hall |
| --- | --- | --- |
| `laboratory` | Laboratory | A glass tank, with or without its inhabitant |
| `military` | Armoury | A missile and its tower |
| `shelter` | Seed vault | A water tank |
| `power_station` | Switch room | A reactor |

A storey has 6 to 10 rooms in a small station, about one and a half times as many in a medium one and twice as many in a large one. There are three styles, `industrial`, `bunker` and `clean`, and two conditions: `abandoned` begins in emergency light, in a `working` station the generator runs.

**Atrium** is `none`, `sometimes` (the seed decides) or `always`. Instead of the plain round hall, which is two storeys high with one balcony, the station then has one that is open
through three or four storeys, or two if there are no more. Every storey has a balcony with one to three doors. Bridges lead to a walk around the machine, which is as high as the hall, and
ladders join the balconies, each on the other side than the one before. Planning takes up to two and a half times as long.

**The prize** is the room whose door waits for the generator. It lies on the `first` floor, on the `deepest`, or on `any`, which leaves it to the seed. On the first floor it is often next
door to the generator; on the second one walks 70 to 110 m. `prizeWalk` asks for a shortest walk in metres, up to 40 on the first floor, 90 on
the second, 120 on the third and 150 further down. Close to these limits planning takes up to 45 seconds, and some seeds find no layout.

## Running it

It needs the .NET 10 SDK and Windows with OpenGL 3.3.

```
dotnet run -c Release --project src/BadFacility.App
```

- **Where it lies:** underground, or under water with a choice of dock, the size of the boat and how many buildings have water in them. Rooms of a sunken station cannot be locked.
- **Floor plan:** click a room to choose it, double-click to stand in it. Double-click a ladder shaft to climb.
- **Locking:** choose a room on the floor plan and press Lock, or L. Shuffle then keeps its place, shape and contents and plans everything else anew. Doors and corridors between
  locked rooms stay too. Furniture only moves where a new door needs the space. Shafts, stairs and corridors cannot be locked by themselves. The control room brings the
  generator hall along, because its window looks into it. The more is locked, the more seeds find no way to fit the rest; Shuffle then tries up to four others.
- **Cut open, All storeys, Outside:** drag to turn, right-drag to move, wheel to zoom.
- **Walk:** W A S D, drag to look, E to use, Q to ride up, Shift to run, C to crouch. On a ladder W and S climb. The first ride down uses up the batteries. The generator
  brings light, lift and locked doors back; the ladders never need power. In a sunken station one begins beside the boat in the dark. Wheels turn slowly, only one door of an airlock opens at a time, and deep water keeps
  one out until its pump has run. Through the hatch of the divers' lock, or by stepping into the pool, one gets out into the sea: W swims where you look, Q up, C down, Shift faster, and E at
  the hatch or under the pool goes back in.

The command line does the same without a window, `badfacility help` lists everything:

```
dotnet run -c Release --project src/BadFacility.Cli -- make 3 out
dotnet run -c Release --project src/BadFacility.Cli -- survey 1 200
dotnet run -c Release --project src/BadFacility.Cli -- make my.recipe.json out --seed 8
```

`--site sunken` makes a sunken station, with `--dock`, `--boat` and `--water`:

```
dotnet run -c Release --project src/BadFacility.Cli -- make 3 out --site sunken
```

The recipe file in the third line above keeps the rooms that are locked in the recipe. `survey 1 100 --lock 3` locks three rooms of each station, plans the rest anew and proves the result.

## Checks

- Every station has to pass 19 rules, and one more each if rooms are locked or a walk to the prize is asked for (one of them, for heavy cargo, has nothing to check yet) before it can be exported, among them: a way out without power from every place, no gap in the collision, stairs that can be walked from the floor to their upper end, and a body of
  0.70 x 1.86 m that walks into every room.
- `dotnet test tests/BadFacility.Core.Tests -c Release`
- In Godot 4.8, with the exported files only:

```
dotnet run -c Release --project src/BadFacility.Cli -- make 3 godot/stations
godot --path godot --headless --import
godot --path godot --headless --fixed-fps 60
```

Results of 2027-01-01 for version 0.4.1, over all purposes, styles and conditions, though not every combination of them, on 32 threads. Without a note, the atrium is on `sometimes`:

| Stations | Passed | Time each |
| --- | --- | --- |
| 560 with two storeys, small to large | all | 1.0 to 2.6 s |
| 70 with three storeys, medium and large | all | 3.1 to 4.1 s |
| 30 with six storeys, small and large | all | 6.5 and 15.3 s, the longest 22.7 s |
| 30 with one storey, large | all | 0.9 s |
| 165 with an atrium for certain, two to six storeys | all | 1.1 to 10.5 s, the longest 32.6 s |
| 220 planned anew around three or five locked rooms | all | 1.8 to 4.0 s with the first plan, the longest 12.0 s |
| 30 planned anew around three locked rooms, with an atrium | 29, no layout found for the other | 5.4 s |
| 30 planned anew around all their rooms | 27, no layout found for the others | 3.3 s |

Around three to five locked rooms, 64 to 77 % of the furniture in them stayed exactly where it was. The rest made way for new doors. In Godot, five stations with one to six
storeys, three of them with an atrium, were walked through completely, the largest with 153 rooms. In two of three runs Godot warned once that its physics ran out of jobs.

New in 0.5, surveyed on the same day. With the prize on the first floor and no walk asked for, models, walking map and floor plans of five tried recipes are those of 0.4.1, apart
from the version number in them.

| Stations of 0.5 | Passed | Time each |
| --- | --- | --- |
| 160 with the old settings | all | 1.0 to 3.5 s |
| 285 with the prize on the deepest or any floor, two to six storeys | all | 1.0 to 15.3 s |
| 60 planned anew around three locked rooms, prize on the deepest floor | all | 2.0 s |
| 90 with a walk of 30 m, on the first or any floor | all | 1.3 and 2.1 s |
| 30 with 40 m on the first floor | 21, no layout found for the others | 2.3 s |
| 40 with 90 m on the second floor | all | 11.0 s, the longest 44.3 s |
| 12 with 120 m on the third | 11, no layout found for the other | 23.1 s |
| 8 with 150 m on the fourth | all | 16.9 s |

Three more stations with a deep prize, one of them with an atrium, were walked through in Godot without a problem.

Stations in the ground did not change in 0.6: five tried recipes give the same models, walking maps and floor plans. Sunken stations have 12 rules of their own, on the plan only. 840 of
them, over all purposes, both docks, seven mixes of size and floors, and water from 0.2 to 0.6, all passed in at most 2 s each.

**New in 0.7:** sunken stations are proved on the finished mesh too, and one body walks through each: to the generator in the dark, from pump to pump, into every room and out by the diver's
lock. 400 stations with settings picked at random (size, floors, purpose, dock, boat, water, style, condition, ways round) all passed, in 2.0 s each and 8.1 s at most. In Godot four of
them, with 37 to 106 rooms, were walked through completely with every door open and no water. Five tried recipes for stations in the ground still give the models of 0.4.1.

**New in 0.8:** the concrete around a sunken station has a proof of its own: no gap to be seen from the sea, a free way for the boat, a view from every window, legs under every building,
and nothing that sticks out into a room. 400 stations with
settings picked at random passed everything, with four running at once in 5.0 s each and 16.0 s at most. In Godot the concrete stopped every ray, the boat's way was free, and a body walked down the stair outside. Five tried
recipes for stations in the ground still give the models of 0.4.1. Some fins and windows of sunken stations are in other places than in 0.7.

## What is missing

- **Outside a sunken station** there is only a flat sea bed, and the app draws some sand around it. Rocks, plants, wrecks and the submarine belong to the game.
- **The surface base.** The plan has a place for it and dice of its own, but only lift house, ladder hut and stack are built.
- More tools to change what was generated: moving rooms, or swapping one for another. Rooms can be locked, corridors and stairs not by themselves.
- More purposes, and the conditions wrecked, burnt and overgrown.
- Curved tunnels, and round rooms other than the big hall.
- In about one of five stations the lift ends at the first floor, on purpose.
- Ramps, collapses, breakable walls, keys, decontamination, a way into BadCaves, heavy cargo.
- Props. The places are in the files; the plain figures in the app are not. BadProps makes the real ones.

## What was not tested

- In any game: nobody has ridden this lift over a network, and no bot or monster has used the walking map. For larger bodies the map is only checked by calculation.
- The Khronos glTF validator. Godot reads the files, which is not the same.
- How fast a whole station draws in a game, and how the coarser levels look when they change.
- Same bytes on another computer or processor.
- The buttons Open, Save and Export of the app, which lead to Windows' file windows. The code behind Export is that of `make`.
- Anything but Windows.

## Where things are

| Folder | What |
| --- | --- |
| `src/BadFacility.Core/Plan` | Rooms, shafts, corridors, circuits, and the proof on the plan |
| `src/BadFacility.Core/Build` | The plan as meshes, textures and glTF |
| `src/BadFacility.Core/Walk` | Collision, walking map, and `Visit`: somebody who walks, rides and climbs |
| `src/BadFacility.Core/Styles` | A style is data |
| `src/BadFacility.Rendering`, `.App`, `.Cli` | Pictures, window, command line |
| `godot` | The check in Godot, also an example of how to read the files |
| [docs/format.md](docs/format.md) | Every file, byte by byte |

For tests, `BADFACILITY_QUIET=4` opens the app on view 4 (0 to 4) without taking the focus, and `"4 ladder_shaft"` puts the visitor into that room.
