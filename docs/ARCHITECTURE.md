# Technical architecture

Full rationale: the [Milestone Zero doc](https://claude.ai/artifact/3txVvUca3ggSsZnHEJgfap), Overview §3–4.

## Assemblies

| Assembly | Depends on | Holds | Status |
|---|---|---|---|
| `MI.Core` | — | PCG32 random streams, stable hashing, `GameDate`; later IDs, event log | started |
| `MI.Data` | Core | Content definitions (buildings, resources, recipes, units) + validator | Milestone 1 |
| `MI.Sim` | Core (Data later) | `World`, `Simulation` tick loop, `Scheduler`, commands, `SimClock`; later settlements, economy, population, characters, military, siege. **No UnityEngine.** | started (1.0) |
| `MI.Portraits.Core` | Core | V63 composer, rules, generator. **No UnityEngine.** | done |
| `MI.Persistence` | Sim | Versioned saves, migrations, atomic writes, autosave | Milestone 1 |
| `MI.Portraits.Unity` | Portraits.Core | Sprite loading, portrait texture cache, `PortraitImage` | done |
| `MI.Presentation` | Sim (read-only) | `GameBootstrap` (drives ticks from real time), dev overlay; later chunked iso terrain, pooled sprites, camera | started (1.0) |
| `MI.UI` | Sim, Presentation | UI Toolkit screens, touch input, safe areas | Milestone 1 |
| `MI.Editor` | all | Import rules, Portrait Lab, dev tools | started |

## Rules

- The simulation advances in fixed **day ticks** through a scheduler (daily / monthly / yearly tasks). A tick applies queued commands, runs the tasks due that day in registration order, then advances the date. `GameBootstrap` is the only Unity code that calls `Tick()`.
- Presentation reads simulation state and change stamps; it never writes them.
- Player actions are `ICommand` objects: validated on `Submit` (instant feedback, with a reason when rejected), then re-validated and applied at the next tick boundary, in order, and recorded in `Simulation.History`.
- Derived data is runtime-only, rebuilt after load, and invalidated by dirty flags on 16×16 chunks.
- One random stream per subsystem (`RandomStreams`), so new features don't reshuffle old results.
- Engine-free assemblies compile under `tests/dotnet` (C# 9, no NuGet), so they are tested on every push without Unity.

## Builds

`Marble & Iron → Setup` (or `-executeMethod MarbleIron.Editor.ProjectSetup.Run`) applies the player settings and rebuilds `Assets/MarbleIron/Scenes/Main.unity`. `Marble & Iron → Build` makes development players in `Builds/` (`BuildScripts.BuildAndroid`, `BuildScripts.BuildWindows`).

## Mobile performance goals (PROVISIONAL)

30 fps stable on a ~4-year-old mid-range Android phone (60 fps where possible); ≤ 4 ms per day tick for the active city; < 700 MB memory; portrait cache ≤ 4 MB; autosave off the main thread.
