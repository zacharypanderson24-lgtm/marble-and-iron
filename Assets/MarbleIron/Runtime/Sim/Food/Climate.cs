using System;
using System.Collections.Generic;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim.Food
{
    /// <summary>
    /// Climate and fertility by region (D28): how well each crop and herd does on each tile, as a percentage
    /// (10–150, 100 is a normal yield). Read from the generated map only, so different parts of a map favour
    /// different crops: wheat on fertile lowland, barley anywhere, vegetables and flax by fresh water, grapes on
    /// warm slopes and hills, olives near the sea and on poor dry soil. Integer maths, computed once per map.
    /// PROVISIONAL: the weights are first guesses.
    /// </summary>
    public sealed class Climate
    {
        public const int Min = 10, Max = 150;
        /// <summary>Distances are counted up to this many tiles.</summary>
        public const int Reach = 16;

        private readonly TerrainMap _map;
        private readonly byte[] _toFresh, _toSea;

        public Climate(TerrainMap map)
        {
            _map = map ?? throw new ArgumentNullException(nameof(map));
            _toFresh = Distances(map, (x, y) => map.IsFreshWater(x, y));
            _toSea = Distances(map, (x, y) => map.Water(x, y) == WaterKind.Sea);
        }

        /// <summary>Tiles (4-way steps) to the nearest fresh water, capped at <see cref="Reach"/>.</summary>
        public int ToFreshWater(int x, int y) => _toFresh[y * _map.Width + x];
        /// <summary>Tiles (4-way steps) to the sea, capped at <see cref="Reach"/>.</summary>
        public int ToSea(int x, int y) => _toSea[y * _map.Width + x];

        /// <summary>How well <paramref name="crop"/> grows on the tile, 10–150 (percent of the normal yield).</summary>
        public int Suitability(Crop crop, int x, int y)
        {
            if (!_map.InBounds(x, y)) return 0;
            int fert = _map.Fertility(x, y);                       // 0–100
            int elev = Math.Max(0, _map.Level4(x, y));             // quarter levels above the plain, 0–15 below the mountains
            int slope = _map.Spread(x, y);                         // 0 flat, 1 gentle
            int fresh = ToFreshWater(x, y), sea = ToSea(x, y);
            int s;
            switch (crop)
            {
                case Crop.Wheat: s = 30 + fert * 9 / 10 - Math.Max(0, elev - 8) * 4 - slope * 10; break;
                case Crop.Barley: s = 55 + fert / 2; break;
                case Crop.Vegetables: s = 20 + fert * 7 / 10 + (fresh <= 4 ? 35 : fresh <= 8 ? 15 : 0); break;
                case Crop.Grapes: s = 45 + Math.Min(elev, 12) * 4 + slope * 15 - (fresh <= 2 ? 15 : 0); break;
                case Crop.Olives: s = 45 + (sea <= 10 ? 35 : 0) + Math.Min(elev, 8) * 2 + (100 - fert) / 5; break;
                case Crop.Flax: s = 15 + fert / 2 + (fresh <= 3 ? 50 : fresh <= 6 ? 25 : 0); break;
                default: return 0;
            }
            return Clamp(s + RegionalCrop(crop, fresh));
        }

        /// <summary>
        /// The settlement's regional climate from the world map (D32): warmth favours grapes and olives, rain favours
        /// wheat, vegetables and flax, and barley copes with drought. Zero without a world map. PROVISIONAL weights.
        /// </summary>
        private int RegionalCrop(Crop crop, int fresh)
        {
            var c = _map.Climate;
            if (c == null) return 0;
            int t = c.Temperature, m = c.Moisture;
            switch (crop)
            {
                case Crop.Wheat: return Math.Max(-20, Math.Min(15, (m - 45) / 3)) - Math.Max(0, t - 65) / 2;
                case Crop.Barley: return -Math.Max(0, 35 - m) / 4;
                case Crop.Vegetables: return fresh <= 4 ? 0 : Math.Max(-20, Math.Min(10, (m - 50) / 3));
                case Crop.Grapes: return Math.Max(-20, Math.Min(20, (t - 50) / 2));
                case Crop.Olives: return Math.Max(-35, Math.Min(25, (t - 50) * 3 / 4));
                case Crop.Flax: return Math.Max(-20, Math.Min(10, (m - 50) / 3));
                default: return 0;
            }
        }

        /// <summary>Grazing on the tile for a herd, 10–150. Horses like flat open ground, sheep and goats don't mind hills.</summary>
        public int Grazing(Livestock animal, int x, int y)
        {
            if (!_map.InBounds(x, y)) return 0;
            int fert = _map.Fertility(x, y), slope = _map.Spread(x, y), elev = Math.Max(0, _map.Level4(x, y));
            int s = 40 + fert * 6 / 10;
            if (animal == Livestock.Sheep) s += Math.Min(elev, 10) * 2;
            if (animal == Livestock.Horses) s += slope == 0 ? 15 : -10;
            if (animal == Livestock.Cattle && ToFreshWater(x, y) <= 6) s += 15;
            var c = _map.Climate; // the regional biome (D32): open grassland for horses, dry hills for sheep, woods for pigs
            if (c != null)
            {
                if (animal == Livestock.Horses && c.Biome == Geography.MapTerrain.Grassland) s += 12;
                if (animal == Livestock.Sheep && (c.Biome == Geography.MapTerrain.Scrub || c.Biome == Geography.MapTerrain.Hills)) s += 12;
                if (animal == Livestock.Pigs && c.Biome == Geography.MapTerrain.Forest) s += 12;
                if (animal == Livestock.Cattle) s += Math.Max(-15, Math.Min(10, (c.Moisture - 50) / 3));
            }
            return Clamp(s);
        }

        /// <summary>The crop that does best on this tile among those allowed by <paramref name="stage"/>, for the zoning hint.</summary>
        public Crop BestCrop(int x, int y, SettlementStage stage)
        {
            Crop best = Crop.None;
            int bestScore = -1;
            foreach (var c in Agriculture.Crops)
            {
                if (Agriculture.Unlocks(c) > stage) continue;
                int s = Suitability(c, x, y);
                if (s > bestScore) { best = c; bestScore = s; }
            }
            return best;
        }

        /// <summary>A word for a suitability, for the player.</summary>
        public static string Describe(int suitability) =>
            suitability >= 115 ? "excellent" : suitability >= 90 ? "good" : suitability >= 65 ? "fair" : "poor";

        private static int Clamp(int s) => s < Min ? Min : s > Max ? Max : s;

        private static byte[] Distances(TerrainMap map, Func<int, int, bool> source)
        {
            int w = map.Width, h = map.Height;
            var d = new byte[w * h];
            var queue = new Queue<int>();
            for (int i = 0; i < d.Length; i++)
            {
                if (source(i % w, i / w)) { d[i] = 0; queue.Enqueue(i); }
                else d[i] = Reach;
            }
            while (queue.Count > 0)
            {
                int i = queue.Dequeue(), x = i % w, y = i / w, next = d[i] + 1;
                if (next >= Reach) continue;
                if (x > 0 && d[i - 1] > next) { d[i - 1] = (byte)next; queue.Enqueue(i - 1); }
                if (x < w - 1 && d[i + 1] > next) { d[i + 1] = (byte)next; queue.Enqueue(i + 1); }
                if (y > 0 && d[i - w] > next) { d[i - w] = (byte)next; queue.Enqueue(i - w); }
                if (y < h - 1 && d[i + w] > next) { d[i + w] = (byte)next; queue.Enqueue(i + w); }
            }
            return d;
        }
    }
}
