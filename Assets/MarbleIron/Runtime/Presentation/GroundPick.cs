using MarbleIron.Sim.Terrain;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>Finds the terrain under a screen point, and the ground height anywhere on the map.</summary>
    public static class GroundPick
    {
        /// <summary>
        /// The point on the terrain under <paramref name="screen"/> (pixels, origin bottom left). Walks the view
        /// ray down onto the height field, so hills in front of lower ground are hit first.
        /// </summary>
        public static bool ScreenToGround(Camera cam, TerrainMap map, Vector2 screen, out Vector3 point)
        {
            point = default;
            if (cam == null || map == null) return false;
            var ray = cam.ScreenPointToRay(screen);
            if (ray.direction.y > -0.01f) return false;
            float top = TerrainMap.MaxHeight * TerrainMeshBuilder.LevelHeight + TerrainRelief.MaxUplift;
            float bottom = TerrainMap.MinHeight * TerrainMeshBuilder.LevelHeight;
            // Start where the ray crosses the highest possible ground and step down it in small steps.
            float tStart = (top - ray.origin.y) / ray.direction.y, tEnd = (bottom - ray.origin.y) / ray.direction.y;
            const float step = 0.25f;
            float prevT = tStart;
            for (float t = tStart; t <= tEnd + step; t += step)
            {
                var p = ray.GetPoint(t);
                if (p.y <= HeightAt(map, p.x, p.z))
                {
                    // Refine between the last point above ground and this one.
                    float lo = prevT, hi = t;
                    for (int i = 0; i < 12; i++)
                    {
                        float mid = (lo + hi) * 0.5f;
                        var m = ray.GetPoint(mid);
                        if (m.y <= HeightAt(map, m.x, m.z)) hi = mid; else lo = mid;
                    }
                    point = ray.GetPoint(hi);
                    return point.x >= 0f && point.z >= 0f && point.x < map.Width && point.z < map.Height;
                }
                prevT = t;
            }
            return false;
        }

        public static bool ScreenToTile(Camera cam, TerrainMap map, Vector2 screen, out TileCoord tile)
        {
            tile = default;
            if (!ScreenToGround(cam, map, screen, out var p)) return false;
            tile = new TileCoord(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.z));
            return map.InBounds(tile.X, tile.Y);
        }

        /// <summary>Ground height in world units at (x, z), on the drawn terrain triangles (mountain relief included).</summary>
        public static float HeightAt(TerrainMap map, float x, float z) => TerrainRelief.Of(map).HeightAt(x, z);
    }
}
