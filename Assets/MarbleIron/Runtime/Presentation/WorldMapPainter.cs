using MarbleIron.Core;
using MarbleIron.Sim.Geography;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>What the world map shows.</summary>
    public enum WorldMapLayer { Terrain, Realms, Regions, Fertility }

    /// <summary>
    /// Paints the world map (D32) into pixels: land cover with hill shading, rivers, coasts and region borders.
    /// Each cell is <c>scale</c>×<c>scale</c> pixels. Rows are bottom-up, as Texture2D.SetPixels32 expects.
    /// Placeholder colours until map art.
    /// </summary>
    public static class WorldMapPainter
    {
        public static readonly Color32 PlayerColor = new Color32(255, 214, 64, 255);

        private static readonly Color32[] TerrainColors =
        {
            new Color32(30, 56, 96, 255),    // ocean
            new Color32(48, 92, 142, 255),   // sea
            new Color32(72, 124, 172, 255),  // lake
            new Color32(150, 172, 92, 255),  // plains
            new Color32(180, 180, 112, 255), // grassland
            new Color32(176, 156, 104, 255), // scrub
            new Color32(72, 112, 62, 255),   // forest
            new Color32(146, 126, 90, 255),  // hills
            new Color32(128, 118, 112, 255), // mountains
            new Color32(222, 202, 148, 255), // desert
            new Color32(102, 134, 104, 255), // wetland
        };
        private static readonly Color32 River = new Color32(64, 118, 196, 255);
        private static readonly Color32 Border = new Color32(58, 40, 30, 255);

        public static Color32 TerrainColor(MapTerrain t) => TerrainColors[(int)t];

        /// <summary>A soft colour per region, gold for the player's.</summary>
        public static Color32 RegionColor(MapRegion r)
        {
            if (r == null) return TerrainColors[1];
            if (r.IsPlayer) return PlayerColor;
            ulong h = StableHash.Mix((ulong)r.Id * 7919UL);
            float hue = (h & 0xFFFF) / 65536f, sat = 0.28f + ((h >> 16) & 0xFF) / 255f * 0.2f;
            return (Color32)Color.HSVToRGB(hue, sat, 0.78f);
        }

        /// <summary>A colour per realm (by its capital), gold for the player's.</summary>
        public static Color32 RealmColor(WorldPolitics politics, MapSettlement capital)
        {
            if (capital == null) return new Color32(206, 198, 172, 255);
            if (politics.InPlayerRealm(capital)) return PlayerColor;
            ulong h = StableHash.Mix((ulong)capital.Id * 104729UL + 17UL);
            float hue = (h & 0xFFFF) / 65536f, sat = 0.35f + ((h >> 16) & 0xFF) / 255f * 0.25f;
            return (Color32)Color.HSVToRGB(hue, sat, 0.8f);
        }

        /// <param name="politics">Needed for the Realms layer: land is coloured by the realm holding it and lines join each settlement to its overlord.</param>
        public static Color32[] Paint(WorldMap map, WorldMapLayer layer, int scale, WorldPolitics politics = null)
        {
            int w = map.Width, h = map.Height, pw = w * scale, ph = h * scale;
            var px = new Color32[pw * ph];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var t = map.Terrain(x, y);
                    bool water = WorldMap.IsWaterKind(t);
                    Color32 c;
                    if (water)
                    {
                        c = TerrainColors[(int)t];
                        int depth = -map.Elevation(x, y);
                        if (t != MapTerrain.Lake) c = Shade(c, -Mathf.Min(depth, 3000) / 150);
                    }
                    else
                    {
                        c = layer switch
                        {
                            WorldMapLayer.Regions => Mix(RegionColor(map.RegionAt(x, y)), TerrainColors[(int)t], 0.25f),
                            WorldMapLayer.Fertility => Fertility(map.Fertility(x, y)),
                            WorldMapLayer.Realms when politics != null => Mix(RealmColorAt(politics, x, y), TerrainColors[(int)t], 0.3f),
                            _ => TerrainColors[(int)t],
                        };
                        // Hill shading: light from the north-west.
                        int nw = x > 0 && y > 0 && !map.IsWater(x - 1, y - 1) ? map.Elevation(x - 1, y - 1) : map.Elevation(x, y);
                        c = Shade(c, Mathf.Clamp((map.Elevation(x, y) - nw) / 25, -40, 40));
                    }
                    Fill(px, pw, ph, x * scale, y * scale, scale, scale, c);

                    if (water) continue;
                    // Region borders on the east and south edges of the cell.
                    int region = map.RegionId(x, y);
                    var bc = layer == WorldMapLayer.Regions ? Border : Mix(Border, c, 0.55f);
                    if (x + 1 < w && !map.IsWater(x + 1, y) && map.RegionId(x + 1, y) != region)
                        Fill(px, pw, ph, x * scale + scale - 1, y * scale, 1, scale, bc);
                    if (y + 1 < h && !map.IsWater(x, y + 1) && map.RegionId(x, y + 1) != region)
                        Fill(px, pw, ph, x * scale, y * scale + scale - 1, scale, 1, bc);
                }

            // Coasts: a dark line on land touching water, then rivers from each cell's middle to the next.
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (map.IsWater(x, y)) continue;
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = x + WorldMap.Dx[d], ny = y + WorldMap.Dy[d];
                        if (!map.InBounds(nx, ny) || !map.IsWater(nx, ny)) continue;
                        var cc = new Color32(40, 50, 60, 255);
                        if (d == 0) Fill(px, pw, ph, x * scale, y * scale, scale, 1, cc);
                        else if (d == 1) Fill(px, pw, ph, x * scale + scale - 1, y * scale, 1, scale, cc);
                        else if (d == 2) Fill(px, pw, ph, x * scale, y * scale + scale - 1, scale, 1, cc);
                        else Fill(px, pw, ph, x * scale, y * scale, 1, scale, cc);
                    }
                    int f = map.RiverFlow(x, y);
                    if (f == 0) continue;
                    int half = scale / 2, thick = Mathf.Max(1, scale / 3), cx = x * scale + half - thick / 2, cy = y * scale + half - thick / 2;
                    int dx = WorldMap.Dx[f - 1], dy = WorldMap.Dy[f - 1];
                    int rx = dx < 0 ? cx - scale : cx, ry = dy < 0 ? cy - scale : cy;
                    int rw = dx != 0 ? scale + thick : thick, rh = dy != 0 ? scale + thick : thick;
                    Fill(px, pw, ph, rx, ry, rw, rh, River);
                }
            if (layer == WorldMapLayer.Realms && politics != null)
                foreach (var st in politics.Settlements)
                {
                    if (st.OverlordId < 0) continue;
                    var o = politics.Settlements[st.OverlordId];
                    Line(px, pw, ph, st.Cell.X * scale + scale / 2, st.Cell.Y * scale + scale / 2, o.Cell.X * scale + scale / 2, o.Cell.Y * scale + scale / 2,
                        politics.InPlayerRealm(st) ? new Color32(120, 80, 0, 255) : new Color32(50, 36, 28, 255));
                }
            return px;
        }

        private static Color32 RealmColorAt(WorldPolitics politics, int x, int y)
        {
            var s = politics.TerritoryAt(x, y);
            return RealmColor(politics, s == null ? null : politics.RealmOf(s));
        }

        /// <summary>A 1-pixel line between two points given top-down.</summary>
        private static void Line(Color32[] px, int pw, int ph, int x0, int y0, int x1, int y1, Color32 c)
        {
            int dx = Mathf.Abs(x1 - x0), dy = -Mathf.Abs(y1 - y0), sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1, err = dx + dy;
            for (int guard = 0; guard < 4 * (pw + ph); guard++)
            {
                if (x0 >= 0 && y0 >= 0 && x0 < pw && y0 < ph) px[(ph - 1 - y0) * pw + x0] = c;
                if (x0 == x1 && y0 == y1) break;
                int e2 = 2 * err;
                if (e2 >= dy) { err += dy; x0 += sx; }
                if (e2 <= dx) { err += dx; y0 += sy; }
            }
        }

        private static Color32 Fertility(int f)
        {
            var poor = new Color32(196, 170, 120, 255);
            var rich = new Color32(40, 140, 50, 255);
            return Color32.Lerp(poor, rich, f / 100f);
        }

        private static Color32 Shade(Color32 c, int amount) =>
            new Color32((byte)Mathf.Clamp(c.r + amount, 0, 255), (byte)Mathf.Clamp(c.g + amount, 0, 255), (byte)Mathf.Clamp(c.b + amount, 0, 255), 255);

        private static Color32 Mix(Color32 a, Color32 b, float t) => Color32.Lerp(a, b, t);

        /// <summary>Fills a rectangle given top-down, into bottom-up pixel rows, clipped to the image.</summary>
        private static void Fill(Color32[] px, int pw, int ph, int x0, int y0, int w, int h, Color32 c)
        {
            for (int y = Mathf.Max(0, y0); y < Mathf.Min(ph, y0 + h); y++)
            {
                int row = (ph - 1 - y) * pw;
                for (int x = Mathf.Max(0, x0); x < Mathf.Min(pw, x0 + w); x++) px[row + x] = c;
            }
        }
    }
}
