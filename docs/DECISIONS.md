# Design decisions

**APPROVED** = fixed by the master brief or the approved V63 assets. **PROPOSED** = recommended, awaiting confirmation. **PROVISIONAL** = to be settled by playtesting.

| # | Decision | Status | Notes |
|---|---|---|---|
| D1 | Engine: Unity 6, C#, mobile-first, landscape | APPROVED (engine), PROVISIONAL (landscape) | Owner confirmed Unity, 2026-11-30 |
| D2 | New repository `marble-and-iron`, separate from Thornwick | APPROVED | Owner, 2026-11-30 |
| D3 | V63 portraits are reproduced pixel for pixel; art unchanged | APPROVED | Verified: 1,310/1,310 goldens match |
| D4 | Simulation is pure C#, separate from Unity presentation | PROPOSED | See ARCHITECTURE.md |
| D5 | Fixed camera view (no 4-way rotation) to cut building art by 4× | PROPOSED | Terrain/simulation keep rotation possible |
| D6 | Iso tile 64×32, integer zoom | PROVISIONAL | Test on phone before committing |
| D7 | Jeweled diadem's two red gem tones follow the outfit colour, as V63 does | PROPOSED (copy V63) | Brief asks for fixed gem colours "according to V63"; V63 recolours them |
| D8 | Eyes not randomised (V63 behaviour); `RandomizeEyes` flag off | PROPOSED (copy V63) | |
| D9 | Age stages: young <25, adult 25–39, middle_aged 40–54, elderly 55–69, venerable 70+ | PROVISIONAL | `AgeStages` |
| D10 | Hair greying with age | PROPOSED, not implemented | Changes appearance; needs approval |
| D11 | Job change keeps identity; outfit/headwear re-rolled from seed + wardrobe revision; colour kept if valid | PROPOSED | `AppearanceGenerator.AssignRole` |
| D12 | Settlements simulated at three detail levels (L0 daily, L1 weekly, L2 monthly) over one shared state | PROPOSED | |
| D13 | Sieges use a combat view derived from the real city (nav grid + WallNetwork), formation-level units, flow fields | PROPOSED | See SIEGE.md |
| D14 | Milestone One resources: grain, timber, stone (+ water coverage) | PROVISIONAL | |
