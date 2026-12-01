using System.Collections.Generic;
using MarbleIron.Core;
using MarbleIron.Sim.Terrain;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Builds one 16×16-tile chunk of terrain as a vertex-coloured mesh. Tile (x, y) spans world X x..x+1
    /// and Z y..y+1; a height level is <see cref="LevelHeight"/> world units (about 14 px at the 64×32 tile
    /// size). Each tile has its own four vertices so it keeps a flat colour; the quad is split along the
    /// diagonal that follows the ground best.
    /// </summary>
    public static class TerrainMeshBuilder
    {
        /// <summary>PROVISIONAL (with D6): world units per height level.</summary>
        public const float LevelHeight = 0.35f;
        public const int VerticesPerTile = 4;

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
                    var c = TileColor(map, x, y);
                    colors.Add(c); colors.Add(c); colors.Add(c); colors.Add(c);
                    if (System.Math.Abs(h00 - h11) <= System.Math.Abs(h10 - h01))
                    { tris.Add(i); tris.Add(i + 3); tris.Add(i + 1); tris.Add(i); tris.Add(i + 2); tris.Add(i + 3); }
                    else
                    { tris.Add(i); tris.Add(i + 2); tris.Add(i + 1); tris.Add(i + 1); tris.Add(i + 2); tris.Add(i + 3); }
                }
            if (mesh == null) mesh = new Mesh { name = $"Terrain {cx},{cy}" };
            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static readonly Color32 Sea = new Color32(40, 78, 122, 255);
        private static readonly Color32 River = new Color32(56, 110, 156, 255);
        private static readonly Color32 Ford = new Color32(104, 148, 168, 255);
        private static readonly Color32 Dry = new Color32(182, 166, 110, 255);
        private static readonly Color32 Lush = new Color32(92, 146, 66, 255);
        private static readonly Color32 Woods = new Color32(38, 82, 44, 255);
        private static readonly Color32 Quarry = new Color32(158, 152, 142, 255);
        private static readonly Color32 RockLow = new Color32(120, 110, 98, 255);
        private static readonly Color32 RockHigh = new Color32(196, 190, 184, 255);
        private static readonly Color32 Site = new Color32(236, 200, 96, 255);

        /// <summary>Placeholder colouring that makes every simulation layer readable at a glance.</summary>
        public static Color32 TileColor(TerrainMap map, int x, int y)
        {
            Color32 c;
            switch (map.Water(x, y))
            {
                case WaterKind.Sea: c = Sea; break;
                case WaterKind.River: c = River; break;
                case WaterKind.Ford: c = Ford; break;
                default:
                    if (map.IsMountain(x, y))
                        c = Color32.Lerp(RockLow, RockHigh, (map.Level4(x, y) - 16) / 16f);
                    else
                    {
                        c = Color32.Lerp(Dry, Lush, map.Fertility(x, y) / 100f);
                        if (map.Stone(x, y) > 0) c = Color32.Lerp(c, Quarry, 0.25f + map.Stone(x, y) / 250f);
                        if (map.Trees(x, y) > 0) c = Color32.Lerp(c, Woods, 0.35f + map.Trees(x, y) * 0.15f);
                    }
                    break;
            }
            var s = map.StartSite;
            if (System.Math.Abs(x - s.X) <= 1 && System.Math.Abs(y - s.Y) <= 1) c = Color32.Lerp(c, Site, 0.6f);

            // Light from the upper left of the screen: slopes facing it are brighter. Plus a little per-tile grain.
            int gx = map.VertexHeight(x + 1, y) + map.VertexHeight(x + 1, y + 1) - map.VertexHeight(x, y) - map.VertexHeight(x, y + 1);
            int gy = map.VertexHeight(x, y + 1) + map.VertexHeight(x + 1, y + 1) - map.VertexHeight(x, y) - map.VertexHeight(x + 1, y);
            float shade = 1f + 0.07f * gx - 0.07f * gy;
            shade += ((int)(StableHash.Combine((ulong)x, (ulong)y) & 7) - 3.5f) * 0.008f;
            return new Color32(Scale(c.r, shade), Scale(c.g, shade), Scale(c.b, shade), 255);
        }

        private static byte Scale(byte v, float f) => (byte)Mathf.Clamp(Mathf.RoundToInt(v * f), 0, 255);
    }
}
