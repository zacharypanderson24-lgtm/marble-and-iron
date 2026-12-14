# Siege warfare (design summary)

Full design: the Milestone Zero doc, tab **Siege warfare design**. Status: PROPOSED; built in Milestones 4–5.

- **One city, two views.** `CityState` is the only source of truth. At battle start `CombatMap.Build(CityState)` derives a tile navigation grid (same movement-cost rule as normal play: mountains/steep slopes block, roads are cheaper), building obstacles with hit points, and a **WallNetwork** (wall segments = edges with HP and damage states, gates = portals, towers = occupiable nodes). `CombatResult.Apply` writes damage, breaches, losses and looting back; damage persists until repaired.
- **Formations, not soldiers.** 10–60 formation agents, each drawn as 6–16 pooled figures. Movement by shared Dijkstra flow fields per objective; per-tile capacity makes gates, streets and breaches real chokepoints.
- **Walls in pathfinding.** Intact segments block except at escalade points (ladders, siege towers); breached segments become slow, narrow rubble; closed gates block until rammed.
- **Phases.** Investment and blockade (supply flows only through routes the attacker doesn't hold; harbours keep supplying unless blockaded) → engineering (persistent siege works that cost time, labour and materials) → bombardment → tactical assault (real time with pause) → resolution (defence, withdrawal, negotiated surrender, occupation, annexation).
- **Auto-resolve** runs the same model headless, so layout matters even when the player isn't watching.
- **Budget (PROVISIONAL):** 512×512 city map (D31; sieges will play out in part of it), ≤ 60 formations, ≤ 8 active flow fields, formations updated at 10 Hz.
- **Test layouts:** ring wall, river city, harbour city, mountain pass, unwalled sprawl, maze with citadel, badly built wall with gaps.
