using System.Collections.Generic;

namespace MarbleIron.Sim.Terrain
{
    /// <summary>
    /// Movement over open terrain, for walkers, armies and later siege pathfinding (ported from Thornwick's
    /// walkCost). You cannot walk onto a mountain, the sea or a river; fords are slow; slopes cost more the
    /// steeper they are, and a step up or down of 1¾ levels or more is a cliff. Costs are integers in eighths
    /// of a flat step, so pathfinding stays exact and deterministic.
    /// </summary>
    public static class TerrainMovement
    {
        public const int Impassable = int.MaxValue;
        /// <summary>Cost of one step between two flat land tiles.</summary>
        public const int FlatStep = 8;
        /// <summary>Extra cost of stepping into a ford (wading).</summary>
        public const int FordPenalty = 16;
        /// <summary>Level difference, in quarter levels, at which a step becomes a cliff (1¾ levels).</summary>
        public const int CliffLevel4 = 7;

        public static bool IsPassable(TerrainMap map, int x, int y)
        {
            if (!map.InBounds(x, y) || map.IsMountain(x, y)) return false;
            var w = map.Water(x, y);
            return w == WaterKind.None || w == WaterKind.Ford;
        }

        /// <summary>Cost of a step between orthogonal neighbours, or <see cref="Impassable"/>.</summary>
        public static int StepCost(TerrainMap map, int x, int y, int nx, int ny)
        {
            if (!IsPassable(map, x, y) || !IsPassable(map, nx, ny)) return Impassable;
            int d4 = map.Level4(nx, ny) - map.Level4(x, y);
            if (d4 < 0) d4 = -d4;
            if (d4 >= CliffLevel4) return Impassable;
            int cost = FlatStep + 3 * d4;
            if (map.Water(nx, ny) == WaterKind.Ford) cost += FordPenalty;
            return cost;
        }

        private static readonly int[] DX = { 1, -1, 0, 0 };
        private static readonly int[] DY = { 0, 0, 1, -1 };

        /// <summary>
        /// Labels each tile with the id of the walkable region it belongs to (-1 when impassable).
        /// Regions are numbered from 0 in scan order. Returns the number of regions.
        /// </summary>
        public static int LabelRegions(TerrainMap map, int[] labels, List<int> sizes = null)
        {
            int w = map.Width, h = map.Height;
            for (int i = 0; i < labels.Length; i++) labels[i] = -1;
            sizes?.Clear();
            var queue = new Queue<int>();
            int next = 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (labels[y * w + x] >= 0 || !IsPassable(map, x, y)) continue;
                    int id = next++, count = 0;
                    labels[y * w + x] = id;
                    queue.Enqueue(y * w + x);
                    while (queue.Count > 0)
                    {
                        int k = queue.Dequeue(), cx = k % w, cy = k / w;
                        count++;
                        for (int d = 0; d < 4; d++)
                        {
                            int nx = cx + DX[d], ny = cy + DY[d];
                            if (!map.InBounds(nx, ny) || labels[ny * w + nx] >= 0) continue;
                            if (StepCost(map, cx, cy, nx, ny) == Impassable) continue;
                            labels[ny * w + nx] = id;
                            queue.Enqueue(ny * w + nx);
                        }
                    }
                    sizes?.Add(count);
                }
            return next;
        }

        /// <summary>Number of tiles reachable on foot from (x, y), including itself; 0 when it is impassable.</summary>
        public static int ReachableCount(TerrainMap map, int x, int y)
        {
            var labels = new int[map.Width * map.Height];
            var sizes = new List<int>();
            LabelRegions(map, labels, sizes);
            int id = map.InBounds(x, y) ? labels[y * map.Width + x] : -1;
            return id < 0 ? 0 : sizes[id];
        }
    }
}
