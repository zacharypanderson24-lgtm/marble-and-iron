# Roadmap

Milestones follow master brief §66–76. Work packages for Milestone One are in the Milestone Zero doc, Overview §6.

## Milestone Zero: Project Foundation
- [x] Review brief, V63 generator and assets
- [x] Assess existing repository (Thornwick: no code reuse; algorithms worth porting)
- [x] Architecture, risks, simulation model, siege design, first-release scope (Milestone Zero doc)
- [x] Repository scaffold: assemblies, docs, CI
- [x] Automated testing: engine-free runner + Unity EditMode tests
- [x] Portrait core ported and verified against 1,310 V63 goldens (built early as a pipeline check; game integration is Milestone Three)
- [ ] Owner decisions: D5 camera rotation, D6 tile size, D7/D8 V63 quirks
- [x] First open in Unity: commit generated Packages/ and ProjectSettings/, run EditMode tests (Unity 6000.6.9f1, 2026-11-30: compiles clean after adding uGUI + Test Framework; 4/4 EditMode tests pass incl. V63 golden parity and lossless sprite import)

## Milestone One: Playable Settlement
1.0 Skeleton (scheduler, commands, Android build) · 1.1 Terrain · 1.2 Camera & touch · 1.3 Roads · 1.4 Placement & construction · 1.5 Housing · 1.6 Agriculture & food · 1.7 Employment · 1.8 Storage · 1.9 Save/load · 1.10 Mobile HUD · 1.11 Balance & soak test

## Later
2 Economy & urban development · 3 Characters & government · 4 Local defence & combat · 5 Siege warfare · 6 Regional world · 7 Diplomacy & campaigns · 8 Naval · 9 Civilization depth · 10 Balancing & release
