# Technical architecture

Full rationale: the [Milestone Zero doc](https://claude.ai/artifact/3txVvUca3ggSsZnHEJgfap), Overview §3–4.

## Assemblies

| Assembly | Depends on | Holds | Status |
|---|---|---|---|
| `MI.Core` | — | PCG32 random streams, stable hashing, `GameDate`; later IDs, event log | started |
| `MI.Data` | Core | Content definitions (buildings, resources, recipes, units) + validator | Milestone 1 |
| `MI.Sim` | Core, Portraits.Core (Data later) | `World`, `Simulation` tick loop, `Scheduler`, commands, `SimClock`, `Terrain/` (map, generator, movement), `Geography/` (the greater world map, D32); `People/` (characters, council, governors, generals: D42); later settlements, economy, population, military, siege. **No UnityEngine.** | started (1.0) |
| `MI.Portraits.Core` | Core | V63 composer, rules, generator. **No UnityEngine.** | done |
| `MI.Persistence` | Sim | Versioned saves, migrations, atomic writes, autosave | Milestone 1 |
| `MI.Portraits.Unity` | Portraits.Core | Sprite loading, portrait texture cache, `PortraitImage` | done |
| `MI.Presentation` | Sim (read-only) | `GameBootstrap` (drives ticks from real time), dev overlay, `IsoCamera` projection, `CameraController` (pan, pinch, four views), chunked `TerrainView`; later building views | started |
| `MI.UI` | Sim, Presentation | UI Toolkit screens, touch input, safe areas | Milestone 1 |
| `MI.Editor` | all | Import rules, Portrait Lab, `.mimesh` building importer, Building Gallery, dev tools | started |

## Rules

- The simulation advances in fixed **day ticks** through a scheduler (daily / monthly / yearly tasks). A tick applies queued commands, runs the tasks due that day in registration order, then advances the date. `GameBootstrap` is the only Unity code that calls `Tick()`.
- Presentation reads simulation state and change stamps; it never writes them.
- Player actions are `ICommand` objects: validated on `Submit` (instant feedback, with a reason when rejected), then re-validated and applied at the next tick boundary, in order, and recorded in `Simulation.History`.
- Derived data is runtime-only, rebuilt after load, and invalidated by dirty flags on 16×16 chunks.
- One random stream per subsystem (`RandomStreams`), so new features don't reshuffle old results.
- Procedural generation uses integer maths only (D20). Terrain is regenerated from the seed plus `TerrainGenerator.Version`; any change to generated output bumps the version and the pinned hash test.
- World map (D32): `WorldMapGenerator` runs after the local terrain in `WorldFactory.Create`, on its own stream, and takes the local map's layout to place the settlement. Read-only after generation; `WorldMapWindow` paints it once per layer into a texture (`WorldMapPainter`, 4 px a cell).
- Terrain: corner heights on a (W+1)×(H+1) vertex grid; per-tile water, fertility (0–100), trees (0–4), stone (0–100). Edits call `TerrainMap.Touch`, which bumps the 16×16 chunk stamp, and `TerrainView` rebuilds only stamped chunks.
- Engine-free assemblies compile under `tests/dotnet` (C# 9, no NuGet), so they are tested on every push without Unity.

## Builds

`Marble & Iron → Setup` (or `-executeMethod MarbleIron.Editor.ProjectSetup.Run`) applies the player settings and rebuilds `Assets/MarbleIron/Scenes/Main.unity`. `Marble & Iron → Build` makes development players in `Builds/` (`BuildScripts.BuildAndroid`, `BuildScripts.BuildWindows`). `Marble & Iron → Dev → Capture Terrain Previews` (or `-executeMethod MarbleIron.Editor.TerrainPreview.CaptureBatch -seeds 1,2,3`, without `-nographics`) renders maps to `Logs/terrain/`.

## Mobile performance goals (PROVISIONAL)

30 fps stable on a ~4-year-old mid-range Android phone (60 fps where possible); ≤ 4 ms per day tick for the active city; < 700 MB memory; portrait cache ≤ 4 MB; autosave off the main thread.
