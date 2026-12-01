# Roadmap

Milestones follow master brief §66–76. Work packages for Milestone One are in the Milestone Zero doc, Overview §6.

## Milestone Zero: Project Foundation
- [x] Review brief, V63 generator and assets
- [x] Assess existing repository (Thornwick: no code reuse; algorithms worth porting)
- [x] Architecture, risks, simulation model, siege design, first-release scope (Milestone Zero doc)
- [x] Repository scaffold: assemblies, docs, CI
- [x] Automated testing: engine-free runner + Unity EditMode tests
- [x] Portrait core ported and verified against 1,310 V63 goldens (built early as a pipeline check; game integration is Milestone Three)
- [x] Owner decisions: D5 camera rotation, D6 tile size, D7/D8 V63 quirks (owner, 2026-11-30: use the recommended defaults until told otherwise)
- [x] First open in Unity: commit generated Packages/ and ProjectSettings/, run EditMode tests (Unity 6000.6.9f1, 2026-11-30: compiles clean after adding uGUI + Test Framework; 4/4 EditMode tests pass incl. V63 golden parity and lossless sprite import)

## Milestone One: Playable Settlement
- [x] 1.0 Skeleton: `MI.Sim` (World, day-tick `Simulation`, every/offset `Scheduler`, validated `ICommand`s applied at tick boundaries), `GameDate`, `SimClock` speeds, `MI.Presentation` (`GameBootstrap`, dev overlay), main scene, project setup and build scripts. Done when "an empty world ticks; tests are green": an empty world ticks 50 years in tests and runs in a Windows development build.
  - Outstanding: the Android build hasn't been run because Android Build Support isn't installed in the editor (`BuildScripts.BuildAndroid` is ready). CI runs only the engine-free tests: a Unity build in CI needs a Unity licence secret (GameCI), which is the owner's call.
- [x] 1.1 Terrain: `TerrainGenerator` (integer corner heights −8…8 with slopes limited to 1 level per tile, a river and/or a coast, two fords per river, fertility, forest, stone, a scored start site), `TerrainMovement` (step costs; mountains, sea and rivers block; fords slow; cliffs block), chunked iso `TerrainView` with placeholder vertex colours. Done when "the same seed gives the same map (tested); mountains block movement": both tested, and the map hash is pinned and checked identical in dotnet and in Unity.
  - Outstanding: no lakes, marsh or desert yet (the brief's regional variety belongs with the regional map). Placeholder colours until terrain art. Rivers can only be crossed at fords until bridges arrive with roads (1.3).
- [ ] 1.2 Camera & touch · 1.3 Roads · 1.4 Placement & construction · 1.5 Housing · 1.6 Agriculture & food · 1.7 Employment · 1.8 Storage · 1.9 Save/load · 1.10 Mobile HUD · 1.11 Balance & soak test

## Later
2 Economy & urban development · 3 Characters & government · 4 Local defence & combat · 5 Siege warfare · 6 Regional world · 7 Diplomacy & campaigns · 8 Naval · 9 Civilization depth · 10 Balancing & release
