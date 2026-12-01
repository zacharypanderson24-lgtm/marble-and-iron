# Design decisions

**APPROVED** = fixed by the master brief or the approved V63 assets. **PROPOSED** = recommended, awaiting confirmation. **PROVISIONAL** = to be settled by playtesting.

Owner instruction, 2026-11-30: use the recommended defaults below for every open decision unless the owner says otherwise. "Default in use" means the code does this now and it is still open to change.

| # | Decision | Status | Notes |
|---|---|---|---|
| D1 | Engine: Unity 6, C#, mobile-first, landscape | APPROVED (engine), PROVISIONAL (landscape) | Owner confirmed Unity, 2026-11-30 |
| D2 | New repository `marble-and-iron`, separate from Thornwick | APPROVED | Owner, 2026-11-30 |
| D3 | V63 portraits are reproduced pixel for pixel; art unchanged | APPROVED | Verified: 1,310/1,310 goldens match |
| D4 | Simulation is pure C#, separate from Unity presentation | PROPOSED | See ARCHITECTURE.md |
| D5 | Fixed camera view (no 4-way rotation) to cut building art by 4× | PROPOSED, default in use | Terrain/simulation keep rotation possible |
| D6 | Iso tile 64×32, integer zoom | PROVISIONAL, default in use | Test on phone before committing |
| D7 | Jeweled diadem's two red gem tones follow the outfit colour, as V63 does | PROPOSED (copy V63), default in use | Brief asks for fixed gem colours "according to V63"; V63 recolours them |
| D8 | Eyes not randomised (V63 behaviour); `RandomizeEyes` flag off | PROPOSED (copy V63), default in use | |
| D9 | Age stages: young <25, adult 25–39, middle_aged 40–54, elderly 55–69, venerable 70+ | PROVISIONAL | `AgeStages` |
| D10 | Hair greying with age | PROPOSED, not implemented | Changes appearance; needs approval |
| D11 | Job change keeps identity; outfit/headwear re-rolled from seed + wardrobe revision; colour kept if valid | PROPOSED | `AppearanceGenerator.AssignRole` |
| D12 | Settlements simulated at three detail levels (L0 daily, L1 weekly, L2 monthly) over one shared state | PROPOSED | |
| D13 | Sieges use a combat view derived from the real city (nav grid + WallNetwork), formation-level units, flow fields | PROPOSED | See SIEGE.md |
| D14 | Milestone One resources: grain, timber, stone (+ water coverage) | PROVISIONAL | |
| D15 | Calendar: 12 months × 30 days = 360-day year; one simulation tick = one day | PROVISIONAL, in use | `GameDate`. Fixed-length months keep monthly and yearly tasks exact |
| D16 | Game speeds: Normal 2 days/s (a year ≈ 3 min), Fast 6, Fastest 20; at most 4 ticks per frame | PROVISIONAL, in use | `SimClock` |
| D17 | Local settlement map 128×128 tiles (8×8 chunks of 16) | PROVISIONAL, in use | `TerrainSettings.Size`. Brief §4: don't fix world dimensions early; revisit with the regional map |
| D18 | Terrain rules: mountain = average corner height ≥ 4, impassable; sea and rivers impassable on foot, fords passable but slow; a step of 1¾ levels or more is a cliff; generated slopes ≤ 1 level per tile | PROPOSED, in use | Ported from Thornwick's `walkCost`. Gives sieges natural barriers and choke points (passes, fords) |
| D19 | Terrain is real 3D geometry under a fixed orthographic camera pitched 30° and turned 45°, which shows a 2:1 diamond; one height level ≈ 14 px at the 64×32 tile size | PROPOSED, in use | Correct depth for free; building sprites will be camera-facing quads (1.4) |
| D20 | World generation uses integer maths only (fixed-point noise), so maps are identical on every device | PROPOSED, in use | Float rounding can differ between IL2CPP/ARM and desktop. A pinned map hash is tested in dotnet and in Unity |
