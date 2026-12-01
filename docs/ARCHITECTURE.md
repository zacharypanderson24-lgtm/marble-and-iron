# Technical architecture

Full rationale: the [Milestone Zero doc](https://claude.ai/artifact/3txVvUca3ggSsZnHEJgfap), Overview §3–4.

## Assemblies

| Assembly | Depends on | Holds | Status |
|---|---|---|---|
| `MI.Core` | — | PCG32 random streams, stable hashing; later game time, IDs, event log | started |
| `MI.Data` | Core | Content definitions (buildings, resources, recipes, units) + validator | Milestone 1 |
| `MI.Sim` | Core, Data | World, settlements, economy, population, characters, military, siege. **No UnityEngine.** | Milestone 1 |
| `MI.Portraits.Core` | Core | V63 composer, rules, generator. **No UnityEngine.** | done |
| `MI.Persistence` | Sim | Versioned saves, migrations, atomic writes, autosave | Milestone 1 |
| `MI.Portraits.Unity` | Portraits.Core | Sprite loading, portrait texture cache, `PortraitImage` | done |
| `MI.Presentation` | Sim (read-only) | Chunked iso terrain, pooled sprites, camera | Milestone 1 |
| `MI.UI` | Sim, Presentation | UI Toolkit screens, touch input, safe areas | Milestone 1 |
| `MI.Editor` | all | Import rules, Portrait Lab, dev tools | started |

## Rules

- The simulation advances in fixed **day ticks** through a scheduler (daily / monthly / yearly tasks).
- Presentation reads simulation state and change stamps; it never writes them.
- Player actions are command objects validated and applied at tick boundaries (testable, replayable).
- Derived data is runtime-only, rebuilt after load, and invalidated by dirty flags on 16×16 chunks.
- One random stream per subsystem (`RandomStreams`), so new features don't reshuffle old results.
- Engine-free assemblies compile under `tests/dotnet` (C# 9, no NuGet), so they are tested on every push without Unity.

## Mobile performance goals (PROVISIONAL)

30 fps stable on a ~4-year-old mid-range Android phone (60 fps where possible); ≤ 4 ms per day tick for the active city; < 700 MB memory; portrait cache ≤ 4 MB; autosave off the main thread.
