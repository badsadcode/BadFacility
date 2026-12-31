# BadFacility

Makes underground stations from a seed, with the lift house, ladder hut and exhaust stack that stand above them: one to three storeys, a generator hall,
laboratories, big staircases, open halls, warehouses, octagonal rooms and diagonal corridors. A game gets glTF models, collision, a walking map and the plan as data.

A Bad Ideas Works tool. This is version 0.1, the first step of [the design](docs/design.md).

## Running it

It needs the .NET 10 SDK and Windows with OpenGL 3.3.

```
dotnet run -c Release --project src/BadFacility.App
```

- **Floor plan:** double-click a room to stand in it. Double-click a ladder shaft to climb.
- **Cut open, All storeys, Outside:** drag to turn, right-drag to move, wheel to zoom.
- **Walk:** W A S D, drag to look, E to use, Shift to run, C to crouch. On a ladder W and S climb. The first ride down uses up the batteries. The generator
  brings light, lift and laboratory back; the ladders never need power.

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

Results of 2026-12-31: seeds 1 to 200 with two storeys all pass and all differ, 0.9 s each on 32 threads. With three storeys,
seeds 1 to 60 pass and differ, 4.7 s each. In Godot, five stations with one to three storeys were walked through completely.

## What is missing

- **The surface base.** The plan has a place for it and dice of its own, but only lift house, ladder hut and stack are built.
- One purpose (laboratory), one style (industrial), one condition (abandoned), one size.
- Truly round rooms and curved tunnels. Angles are always 45 degrees.
- The lift stops at the ground and the first floor only.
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
