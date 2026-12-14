using System.Collections.Generic;
using MarbleIron.Sim.Terrain;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Builds one 16×16-tile chunk of terrain as a mesh for the MarbleIron/TerrainVertexColor shader. Tile (x, y)
    /// spans world X x..x+1 and Z y..y+1; a height level is <see cref="LevelHeight"/> world units (about 14 px at
    /// the 64×32 tile size). Each tile has its own four vertices; the quad is split along the diagonal that follows
    /// the ground best.
    /// Land vertices carry the ground material weights of their corner (UV channel 2: grass, meadow, stony, rock,
    /// averaged over the land tiles that share the corner, so materials blend across tile edges) and a smooth
    /// slope shade in the vertex colour. Water and the start site stay flat colours (weights 0). UV channel 3 x is
    /// the tile's forest density, tinted by the shader only when trees are hidden at far zoom.
    /// </summary>
    public static class TerrainMeshBuilder
    {
        /// <summary>PROVISIONAL (with D6): world units per height level.</summary>
        public const float LevelHeight = 0.35f;
        public const int VerticesPerTile = 4;
        /// <summary>The shader multiplies land vertex colours by 1/this, so shading can brighten as well as darken.</summary>
        public const float ShadeScale = 0.8f;

        public static Vector3 WorldPosition(TerrainMap map, float x, float y)
        {
            int a = Mathf.Clamp(Mathf.RoundToInt(x), 0, map.Width), b = Mathf.Clamp(Mathf.RoundToInt(y), 0, map.Height);
            return new Vector3(x, map.VertexHeight(a, b) * LevelHeight, y);
        }

        /// <summary>Centre of a tile in world space, at the tile's average height.</summary>
        public static Vector3 TileCentre(TerrainMap map, int x, int y) =>
            new Vector3(x + 0.5f, map.Level4(x, y) * 0.25f * LevelHeight, y + 0.5f);

        public static Mesh BuildChunk(TerrainMap map, int cx, int cy, Mesh mesh = null)
        {
            int n = TerrainMap.ChunkSize;
            var verts = new List<Vector3>(n * n * 4);
            var colors = new List<Color32>(n * n * 4);
            var weights = new List<Vector4>(n * n * 4);
            var extra = new List<Vector2>(n * n * 4);
            var tris = new List<int>(n * n * 6);
            for (int y = cy * n; y < (cy + 1) * n; y++)
                for (int x = cx * n; x < (cx + 1) * n; x++)
                {
                    int h00 = map.VertexHeight(x, y), h10 = map.VertexHeight(x + 1, y);
                    int h01 = map.VertexHeight(x, y + 1), h11 = map.VertexHeight(x + 1, y + 1);
                    int i = verts.Count;
                    verts.Add(new Vector3(x, h00 * LevelHeight, y));
                    verts.Add(new Vector3(x + 1, h10 * LevelHeight, y));
                    verts.Add(new Vector3(x, h01 * LevelHeight, y + 1));
                    verts.Add(new Vector3(x + 1, h11 * LevelHeight, y + 1));
                    var forest = new Vector2(map.Trees(x, y) / (float)TerrainMap.MaxTrees, 0f);
                    if (IsFlatColoured(map, x, y))
                    {
                        var c = TileColor(map, x, y);
                        for (int k = 0; k < 4; k++) { colors.Add(c); weights.Add(Vector4.zero); extra.Add(Vector2.zero); }
                    }
                    else
                    {
                        for (int k = 0; k < 4; k++)
                        {
                            int a = x + (k & 1), b = y + (k >> 1);
                            colors.Add(CornerShade(map, a, b));
                            weights.Add(CornerWeights(map, a, b));
                            extra.Add(forest);
                        }
                    }
                    if (System.Math.Abs(h00 - h11) <= System.Math.Abs(h10 - h01))
                    { tris.Add(i); tris.Add(i + 3); tris.Add(i + 1); tris.Add(i); tris.Add(i + 2); tris.Add(i + 3); }
                    else
                    { tris.Add(i); tris.Add(i + 2); tris.Add(i + 1); tris.Add(i + 1); tris.Add(i + 2); tris.Add(i + 3); }
                }
            if (mesh == null) mesh = new Mesh { name = $"Terrain {cx},{cy}" };
            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetColors(colors);
            mesh.SetUVs(2, weights);
            mesh.SetUVs(3, extra);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();   // used by shadow casting's normal offset (no self-shadow speckle)
            mesh.RecalculateBounds();
            return mesh;
        }

        // ---- Ground materials ------------------------------------------------------------------------------

        /// <summary>
        /// Ground material weights of one land tile: grass where the soil is fertile, dry meadow where it is
        /// poor, stony ground on stone deposits, rock on steep slopes and mountains. They sum to 1.
        /// </summary>
        public static Vector4 TileWeights(TerrainMap map, int x, int y)
        {
            if (map.IsMountain(x, y)) return new Vector4(0f, 0f, 0f, 1f);
            float grass = Mathf.Clamp01((map.Fertility(x, y) / (float)TerrainMap.MaxFertility - 0.30f) / 0.20f);
            float stone = Mathf.Clamp01(map.Stone(x, y) / 60f);
            float steep = Mathf.Clamp01((map.Spread(x, y) - 1) / 2f) * 0.8f;
            float soil = (1f - stone) * (1f - steep);
            return new Vector4(grass * soil, (1f - grass) * soil, stone * (1f - steep), steep);
        }

        /// <summary>Average of the weights of the land tiles that share corner (a, b); zero if none is land.</summary>
        public static Vector4 CornerWeights(TerrainMap map, int a, int b)
        {
            var sum = Vector4.zero;
            int count = 0;
            for (int dy = -1; dy <= 0; dy++)
                for (int dx = -1; dx <= 0; dx++)
                {
                    int x = a + dx, y = b + dy;
                    if (!map.InBounds(x, y) || map.IsWater(x, y)) continue;
                    sum += TileWeights(map, x, y);
                    count++;
                }
            return count > 0 ? sum / count : Vector4.zero;
        }

        /// <summary>
        /// Smooth slope shading at a corner (light from the upper left of the screen, as the old per-tile
        /// shading), a little paler on high mountain ground, times <see cref="ShadeScale"/>.
        /// </summary>
        public static Color32 CornerShade(TerrainMap map, int a, int b)
        {
            int gx = map.VertexHeight(a + 1, b) - map.VertexHeight(a - 1, b);
            int gy = map.VertexHeight(a, b + 1) - map.VertexHeight(a, b - 1);
            float shade = 1f + 0.07f * gx - 0.07f * gy;
            float high = Mathf.Clamp01((map.VertexHeight(a, b) - TerrainMap.MountainLevel) / 4f);
            shade *= 1f + 0.12f * high;
            var tint = BiomeTint(map.Climate);
            float v = shade * ShadeScale * 255f;
            return new Color32(Scale(1, v * tint.r), Scale(1, v * tint.g), Scale(1, v * tint.b), 255);
        }

        /// <summary>
        /// A colour over the ground textures for the settlement's biome on the world map (D32): sandy in desert,
        /// sun-bleached in scrub, straw on grassland, deeper green in forest and wetland. White without a world map.
        /// </summary>
        public static Color BiomeTint(MarbleIron.Sim.Geography.LocalClimate climate)
        {
            if (climate == null) return Color.white;
            switch (climate.Biome)
            {
                case MarbleIron.Sim.Geography.MapTerrain.Desert: return new Color(1.10f, 0.98f, 0.74f);
                case MarbleIron.Sim.Geography.MapTerrain.Scrub: return new Color(1.06f, 0.98f, 0.82f);
                case MarbleIron.Sim.Geography.MapTerrain.Grassland: return new Color(1.04f, 1.00f, 0.86f);
                case MarbleIron.Sim.Geography.MapTerrain.Hills: return new Color(1.02f, 0.98f, 0.92f);
                case MarbleIron.Sim.Geography.MapTerrain.Forest: return new Color(0.90f, 1.00f, 0.90f);
                case MarbleIron.Sim.Geography.MapTerrain.Wetland: return new Color(0.90f, 1.00f, 0.95f);
                default: return Color.white;
            }
        }

        /// <summary>Water and the suggested start site keep a flat colour.</summary>
        public static bool IsFlatColoured(TerrainMap map, int x, int y)
        {
            if (map.IsWater(x, y)) return true;
            var s = map.StartSite;
            return System.Math.Abs(x - s.X) <= 1 && System.Math.Abs(y - s.Y) <= 1;
        }

        private static readonly Color32 Sea = new Color32(40, 78, 122, 255);
        private static readonly Color32 River = new Color32(56, 110, 156, 255);
        private static readonly Color32 Ford = new Color32(104, 148, 168, 255);
        private static readonly Color32 Lush = new Color32(92, 146, 66, 255);
        private static readonly Color32 Site = new Color32(236, 200, 96, 255);

        /// <summary>Flat colour of a water or start-site tile, with per-tile slope shading.</summary>
        public static Color32 TileColor(TerrainMap map, int x, int y)
        {
            Color32 c;
            switch (map.Water(x, y))
            {
                case WaterKind.Sea: c = Sea; break;
                case WaterKind.River: c = River; break;
                case WaterKind.Ford: c = Ford; break;
                default: c = Color32.Lerp(Lush, Site, 0.6f); break;
            }
            int gx = map.VertexHeight(x + 1, y) + map.VertexHeight(x + 1, y + 1) - map.VertexHeight(x, y) - map.VertexHeight(x, y + 1);
            int gy = map.VertexHeight(x, y + 1) + map.VertexHeight(x + 1, y + 1) - map.VertexHeight(x, y) - map.VertexHeight(x + 1, y);
            float shade = 1f + 0.07f * gx - 0.07f * gy;
            return new Color32(Scale(c.r, shade), Scale(c.g, shade), Scale(c.b, shade), 255);
        }

        private static byte Scale(byte v, float f) => (byte)Mathf.Clamp(Mathf.RoundToInt(v * f), 0, 255);
    }
}
