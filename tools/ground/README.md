# Ground textures

`texgen.py` paints the four tiling ground textures in `Assets/MarbleIron/Art/Terrain/` (grass, meadow, stony
ground, mountain rock) procedurally, in the style of the building atlas: soft pixel noise, a few tones per
material, stones lit from the sun's side. 512×512, one repeat per 4×4 tiles (128 texels per tile, the building
models' density). RGB is colour, A is a height map the terrain shader uses to blend materials with uneven borders.

```
python texgen.py ../../Assets/MarbleIron/Art/Terrain      # Python 3.10+, numpy, pillow
```

Seeds are fixed, so the output is the same every run. Import rules: `Editor/GroundTextureImportRules.cs`.
How the terrain uses them: `TerrainMeshBuilder` (material weights per corner) and `TerrainVertexColor.shader`.
Review in Unity with Marble & Iron > Dev > Capture Ground Close-ups (`Editor/GroundPreview.cs`).
