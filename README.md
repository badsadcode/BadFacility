# BadFacility

Makes underground stations from a seed, with the lift house, ladder hut and exhaust stack that stand above them: one to three storeys, a generator hall,
big staircases, open halls, halls full of racks, and a round hall two storeys high with a balcony and a machine in its middle. Rooms can be octagons and
corridors diagonal. A game gets glTF models, collision, a walking map and the plan as data.

A Bad Ideas Works tool. This is version 0.2 of [the design](docs/design.md).

| Purpose | Its prize | In its round hall |
| --- | --- | --- |
| `laboratory` | Laboratory | A glass tank, with or without its inhabitant |
| `military` | Armoury | A missile and its tower |
| `shelter` | Seed vault | A water tank |
| `power_station` | Switch room | A reactor |

There are three styles, `industrial`, `bunker` and `clean`, and two conditions: `abandoned` begins in emergency light, in a `working` station the generator runs.

## Running it

It needs the .NET 10 SDK and Windows with OpenGL 3.3.

```
dotnet run -c Release --project src/BadFacility.App
```

- **Floor plan:** double-click a room to stand in it. Double-click a ladder shaft to climb.
- **Cut open, All storeys, Outside:** drag to turn, right-drag to move, wheel to zoom.
- **Walk:** W A S D, drag to look, E to use, Q to ride up, Shift to run, C to crouch. On a ladder W and S climb. The first ride down uses up the batteries. The generator
  brings light, lift and locked doors back; the ladders never need power.

The command line does the same without a window, `badfacility help` lists everything:

```
dotnet run -c Release --project src/BadFacility.Cli -- make 3 out
dotnet run -c Release --project src/BadFacility.Cli -- survey 1 200
```

## Checks

- Every station has to pass 17 rules (one of them, for heavy cargo, has nothing to check yet) before it can be exported, among them: a way out without power from every place, no gap in the collision, and a body of
  0.70 x 1.86 m that walks into every room.
- `dotnet test tests/BadFacility.Core.Tests -c Release`
- In Godot 4.8, with the exported files only:

```
dotnet run -c Release --project src/BadFacility.Cli -- make 3 godot/stations
godot --path godot --headless --import
godot --path godot --headless --fixed-fps 60
```

Results of 2026-12-31 for version 0.2, over all purposes, styles and conditions, though not every combination of them: 600 stations with two storeys pass and
differ, 1.5 to 1.8 s each on 32 threads; 160 with three storeys, 2.6 to 3.0 s each; 40 with one storey, 0.5 s each. In Godot, five stations with one to three storeys were walked through completely.

## What is missing

- **The surface base.** The plan has a place for it and dice of its own, but only lift house, ladder hut and stack are built.
- Tools to change what was generated: choosing, moving or locking rooms by hand.
- Sizes medium and large, more purposes, and the conditions wrecked, burnt and overgrown.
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
