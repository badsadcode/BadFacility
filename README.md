# BadFacility

Makes underground stations from a seed, with the lift house, ladder hut and exhaust stack that stand above them: one to six storeys, small, medium or large, a generator hall,
big staircases, open halls, halls full of racks, and a round hall with a machine in its middle, which can be an atrium: open through up to four storeys. Rooms can be octagons and
corridors diagonal. A game gets glTF models, collision, a walking map and the plan as data.

A Bad Ideas Works tool. This is version 0.4.1 of [the design](docs/design.md).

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

## Running it

It needs the .NET 10 SDK and Windows with OpenGL 3.3.

```
dotnet run -c Release --project src/BadFacility.App
```

- **Floor plan:** click a room to choose it, double-click to stand in it. Double-click a ladder shaft to climb.
- **Locking:** choose a room on the floor plan and press Lock, or L. Shuffle then keeps its place, shape and contents and plans everything else anew. Doors and corridors between
  locked rooms stay too. Furniture only moves where a new door needs the space. Shafts, stairs and corridors cannot be locked by themselves. The control room brings the
  generator hall along, because its window looks into it. The more is locked, the more seeds find no way to fit the rest; Shuffle then tries up to four others.
- **Cut open, All storeys, Outside:** drag to turn, right-drag to move, wheel to zoom.
- **Walk:** W A S D, drag to look, E to use, Q to ride up, Shift to run, C to crouch. On a ladder W and S climb. The first ride down uses up the batteries. The generator
  brings light, lift and locked doors back; the ladders never need power.

The command line does the same without a window, `badfacility help` lists everything:

```
dotnet run -c Release --project src/BadFacility.Cli -- make 3 out
dotnet run -c Release --project src/BadFacility.Cli -- survey 1 200
dotnet run -c Release --project src/BadFacility.Cli -- make my.recipe.json out --seed 8
```

The last one keeps the rooms that are locked in the recipe. `survey 1 100 --lock 3` locks three rooms of each station, plans the rest anew and proves the result.

## Checks

- Every station has to pass 18 rules, and one more if rooms are locked (one of them, for heavy cargo, has nothing to check yet) before it can be exported, among them: a way out without power from every place, no gap in the collision, stairs that can be walked from the floor to their upper end, and a body of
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

## What is missing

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
