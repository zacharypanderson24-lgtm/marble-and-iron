# Marble & Iron

*Build cities. Shape civilization. Forge an empire.*

A single-player classical-antiquity civilization simulator for mobile (with desktop support), built in Unity. Isometric pixel art, real persistent cities, and sieges fought over the cities you actually built.

- **Vision and full design:** [docs/MASTER_BRIEF.md](docs/MASTER_BRIEF.md)
- **Milestone Zero foundation** (architecture, risks, plans): [Milestone Zero doc](https://claude.ai/artifact/3txVvUca3ggSsZnHEJgfap), with a summary in [docs/](docs/)
- **Current milestone:** Milestone One (Playable Settlement). See [docs/ROADMAP.md](docs/ROADMAP.md).

## Open the project

1. Install a **Unity 6** editor through Unity Hub, with the Android Build Support module.
2. In Unity Hub, choose **Add → Add project from disk** and select this folder.
3. On first open Unity generates `Packages/` and `ProjectSettings/`. Commit them once they appear.
4. Open `Assets/MarbleIron/Scenes/Main.unity` and press Play.
5. Menu **Marble & Iron → Portrait Lab** shows generated characters and runs the V63 parity check. **Marble & Iron → Build** makes Android and Windows development builds.

## Layout

```
Assets/MarbleIron/
  Runtime/Core/                 MI.Core: seeded random (PCG32), stable hashing. No UnityEngine.
  Runtime/Portraits/Core/       MI.Portraits.Core: V63 portrait composer, rules, generator. No UnityEngine.
  Runtime/Portraits/Unity/      MI.Portraits.Unity: sprite loading, texture cache, PortraitImage UI component
  Runtime/Sim/                  MI.Sim: world, day-tick simulation, scheduler, commands, game clock,
                                Terrain/ (generator, movement rules). No UnityEngine.
  Runtime/Presentation/         MI.Presentation: GameBootstrap (runs the simulation), iso camera, terrain view, dev overlay
  Art/                          Shaders and materials (terrain)
  Scenes/Main.unity             The game scene (rebuilt by Marble & Iron → Setup)
  Editor/                       Import rules, Portrait Lab, project setup, build scripts
  Tests/EditMode/               Unity Test Runner tests
  Resources/Portraits/V63/      Approved V63 sprites (154) + appearance_data.json. Do not edit.
reference/v63/                  The original V63 HTML generator: the portrait reference implementation
tests/goldens/portraits/        1,310 reference portraits rendered by the V63 HTML, plus manifest.json
tests/dotnet/                   Engine-free test runner (no Unity, no NuGet packages)
tools/golden/                   Re-exports the goldens from the V63 HTML in headless Chrome
docs/                           Design and technical documentation
```

## Running tests

- **Without Unity:** `dotnet run -c Release --project tests/dotnet` (needs the .NET 8 SDK). Add a word to run only matching tests, e.g. `... tests/dotnet golden`. GitHub Actions runs this on every push.
- **In Unity:** Window → General → Test Runner → EditMode → Run All. This also proves that Unity's texture import is lossless.

## Rules of the road

- Simulation code never references `UnityEngine` and never uses `UnityEngine.Random` or `System.Random`. Use `Pcg32` with a named stream from `RandomStreams`.
- Approved assets (the V63 portrait art) are never redesigned or edited.
- Design decisions are marked **APPROVED**, **PROPOSED** or **PROVISIONAL** in [docs/DECISIONS.md](docs/DECISIONS.md). Don't change an approved decision silently.
- A feature isn't done because it compiles. It's done when it is in gameplay, tested and documented (master brief §79).
