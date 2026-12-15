# Tree models

`make_trees.py` makes the forest's 36 tree models (6 species × 3 variants × LOD0/LOD1) as `.mimesh` files in the
building art's format and frame, replacing `Assets/MarbleIron/Art/Buildings/Models/tree_*.mimesh` under the same
names (so the catalogue entries and Unity GUIDs stay), and updates their entries in `catalog.json`.

    python make_trees.py                 # writes into the project (numpy only)
    python make_trees.py <folder>        # writes into <folder>/Models and <folder>/catalog.json instead

- Canopies are clusters of lumpy leaf clumps, smooth-shaded from the crown's centre and darker low and inside.
- Foliage uses the atlas's pale mottled slot (472, 408, 48, 48 px), tinted per species by vertex colour, so it
  reads as dappled leaves at the building art's texel density; `leaf(rgb)` turns a wanted colour into a tint.
- Bark uses the light brown slot, tinted grey-brown.
- Output is deterministic (own SplitMix hash, no global random).
- Budget: under 2,200 triangles per tree (BuildingEditModeTests allows 4,000); tree size is checked there too.
