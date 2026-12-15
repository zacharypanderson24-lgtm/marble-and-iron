# Building model pipeline

Turns the master GLBs from the art archive (buildings, apartments, forum, industry, farmhouse, field tiles,
trees) into the optimised `.mimesh` models, shared atlas and catalog in
`Assets/MarbleIron/Art/Buildings/`. See decision D21. Unity imports `.mimesh` with
`Editor/BuildingModelImporter.cs`; the shader is `Art/Shaders/BuildingAtlas.shader`.

## Run

Python 3.10+ with: `numpy scipy pillow pygltflib trimesh rtree pyfqmr shapely mapbox_earcut`

```
python batch.py  <archive>/workspace  reduced     # step 1: reduce every model (cached per model)
python export.py reduced  unity                   # step 2: atlas, .mimesh files, catalog.json
```

Copy `unity/Models`, `unity/BuildingAtlas.png` and `unity/catalog.json` into
`Assets/MarbleIron/Art/Buildings/`. Delete a model's `.pkl` in `reduced/` to redo it.

## What the reduction does (look unchanged, far fewer triangles)

The source models were generated from primitives (boxes, spheres, cylinders, tile strips) and their UVs follow
one rule: drop the face's dominant normal axis, scale by a per-material factor (`uvrule.py`). So new geometry
gets textures that line up exactly. Per material:

- **Ivy and flowers**: each 80-triangle sphere becomes an 8-triangle octahedron of the same size.
- **Other spheres**: 20-triangle icosahedra. **Cylinders**: 6-sided prisms.
- **Boxes** (found in the original triangle order): faces that no preset view can see (pointing down) and faces
  buried flush inside another box are removed; the remaining coplanar faces are merged exactly
  (polygon union + re-triangulation, `planar.py`), so ground plates and walls collapse with no visible change.
- **Roofs and other meshes**: quadric simplification, accepted only if the result stays within 0.004 units
  (under half a pixel at normal zoom) of the original and open edges don't move (`reduce.faithful`).
- **Field crops**: wheat ears become 4-triangle spindles (`small_pieces`).

Budget (checked by `BuildingEditModeTests`): 4,000 triangles per tile; field tiles 10,500.

## Format and frame

`.mimesh` is gzip: header `MIM2`, version, vertex/index counts, index width, slot count, bounds, the atlas slot
table, then per vertex: position float3, normal sbyte4, tiling UV float2, slot ushort, colour rgba8; then indices.

Unity frame: y up, origin at the footprint centre on the ground. Source z-up `(x, y, z)` → Unity `(-y, z, -x)`,
a rotation, which reproduces the art exactly. The camera's preset view 0 is the art's `view_1`; views 1, 2, 3 are
the art's `view_4`, `view_3`, `view_2`.

The atlas packs the 70 unique textures with a wrapped margin around each, so the shader can repeat a texture
inside its slot with point sampling and mipmaps. Verified: 2 million sample points give exactly the same pixel
as the original textures.

`render_unity.py` renders a `.mimesh` the way the Unity camera and shader would, for checking without Unity.

## Adding models (2026-12-14)

New models are made the same way as the archive's: Python scripts that build the model from coloured primitives
and export a textured GLB with the archive's own `materials` folders. The first new set is
`public_works_v1` (well, granary, warehouse, temple, and the timber defences: palisade, wall tower, gatehouse,
watchtower; stone wall, stone tower, stone gatehouse; ditch, rampart, ballista emplacement, armory, military granary, harbour tower, headquarters; food set: livestock farm, fishing hut, hunting lodge, gatherer hut, pasture pieces, herds, vineyard and olive grove), kept beside the archive's workspace folders. To add them without re-reducing everything:

```
python batch.py   <workspace with public_works_v1>  new_reduced     # reduces whatever has no .pkl yet
python add_models.py <workspace>  new_reduced  ../../Assets/MarbleIron/Art/Buildings
```

`add_models.py` checks that the atlas would come out byte-identical, then writes only the new `.mimesh` files and
merges them into `catalog.json`. Category `def` = `defence`.

Palisade, wall-tower, stone wall, stone tower, ditch, rampart and pasture pieces come in 16 versions (pasture: a fence on each edge with no neighbouring pasture), `_00` to `_15`, by which neighbours they join, using the
road set's mask: 1 = +x, 2 = +y, 4 = -x, 8 = -y in the source frame, which is 1 = Unity -Z, 2 = Unity -X,
4 = Unity +Z, 8 = Unity +X. Walls run through tile centres and meet each edge at its midpoint, so palisades,
towers and the gatehouse join any neighbour. The gatehouse carries the wall along source x (Unity Z) and the road
through it along source y (Unity X); turn it a quarter for the other direction.

## No baked ground (owner rule, 2026-12-14)
Unless a building has a real foundation (podium, platform, plinth, quay), the ground under and around it is the
terrain. New models are rendered without a ground plate (`render_overlay`). For the archive's town models,
which have a paved plate built in, `strip_ground.py` removes every triangle lying entirely below 0.03 units
after export (run after `export.py`):
```
python strip_ground.py ../../Assets/MarbleIron/Art/Buildings/Models ../../Assets/MarbleIron/Art/Buildings/catalog.json res_ apt_ civ_3x3_Forum agr_2x2_Farmhouse
```

## Adding models without the archive (2026-12-15)
`add_models.py` needs the whole art archive to prove the atlas is unchanged. `add_models_local.py` does without it:
it finds every texture a new model uses in the committed `BuildingAtlas.png`, at a slot a committed model already
uses, and refuses if one is missing. Checked by regenerating the well and temple: both came out byte-identical.
```
python generators/public_works_v1/build_town.py           # healer, tax office, baths, theatre, pottery, weaver, wine press, olive press
# copy each <kind>/<kind>.glb into an empty <ws>/public_works_v1/<kind>/
python batch.py <ws> new_reduced
python add_models_local.py new_reduced ../../Assets/MarbleIron/Art/Buildings
```
Water supply (D50): `python generators/public_works_v1/build_water.py` writes `water/aqueduct/mask_00..15`, `water/springhouse`,
`water/fountain` and `water/cistern`; copy the `water` folder (GLBs only) to `<ws>/public_works_v1/water/` and run the same two
steps. Aqueduct masks use the wall set's bits (1 = −y, 2 = −x, 4 = +y, 8 = +x); `AqueductsView.ModelMask` converts.
