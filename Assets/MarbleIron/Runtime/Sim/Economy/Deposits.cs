using System;
using System.Collections.Generic;
using MarbleIron.Core;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim.Economy
{
    /// <summary>
    /// What lies in the ground under each tile (D27): at most one resource per tile and how many units of
    /// it are left. Ores (iron, copper, gold) lie hidden inside mountains and are dug by mines (the overlay
    /// never shows them: the player learns what a mountain holds from what its mines bring out);
    /// stone, marble, clay and salt lie in ordinary ground and are dug by quarries. Deposits run out.
    /// <para>A layer of its own beside the terrain, generated after it from its own random stream, so the
    /// terrain generator and its pinned map hash are untouched. It has its own version and pinned hash.</para>
    /// </summary>
    public sealed class DepositMap
    {
        public int Width { get; }
        public int Height { get; }

        private readonly byte[] _kind;
        private readonly int[] _units;

        /// <summary>Bumped whenever a tile's deposit changes kind (found or exhausted), for the overlay.</summary>
        public int Revision { get; private set; }

        public DepositMap(int width, int height)
        {
            Width = width; Height = height;
            _kind = new byte[width * height];
            _units = new int[width * height];
        }

        public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

        public ResourceKind KindAt(int x, int y) => InBounds(x, y) ? (ResourceKind)_kind[y * Width + x] : ResourceKind.None;

        /// <summary>Units left in the tile; 0 where there is nothing.</summary>
        public int UnitsAt(int x, int y) => InBounds(x, y) ? _units[y * Width + x] : 0;

        /// <summary>Units of a kind left on the whole map.</summary>
        public int TotalUnits(ResourceKind kind)
        {
            int sum = 0;
            for (int i = 0; i < _kind.Length; i++) if (_kind[i] == (byte)kind) sum += _units[i];
            return sum;
        }

        /// <summary>Tiles holding a kind.</summary>
        public int TileCount(ResourceKind kind)
        {
            int n = 0;
            foreach (var k in _kind) if (k == (byte)kind) n++;
            return n;
        }

        internal void Set(int x, int y, ResourceKind kind, int units)
        {
            int i = y * Width + x;
            if (kind == ResourceKind.None || units <= 0) { kind = ResourceKind.None; units = 0; }
            if (_kind[i] != (byte)kind) Revision++;
            _kind[i] = (byte)kind;
            _units[i] = units;
        }

        /// <summary>Digs up to <paramref name="units"/> from the tile and returns how many came out.</summary>
        internal int Dig(int x, int y, int units)
        {
            int i = y * Width + x;
            int taken = Math.Min(units, _units[i]);
            if (taken <= 0) return 0;
            _units[i] -= taken;
            if (_units[i] == 0) { _kind[i] = 0; Revision++; }
            return taken;
        }

        public ulong ComputeHash()
        {
            ulong h = StableHash.Combine((ulong)Width, (ulong)Height);
            for (int i = 0; i < _kind.Length; i++) h = StableHash.Combine(h, (ulong)_kind[i] << 32 | (uint)_units[i]);
            return h;
        }
    }

    /// <summary>
    /// Places deposits on a generated map, by rarity. Integer maths and its own random stream only, so the
    /// same seed gives the same deposits everywhere (D20). Bump <see cref="Version"/> on any change to its
    /// output; a pinned-hash test catches accidental changes.
    /// <para>PROVISIONAL amounts and counts (marked "guess" below) until the economy is balanced.</para>
    /// </summary>
    public static class DepositGenerator
    {
        /// <summary>Version 2 (D29): marble, clay and salt vein counts scale with map area; a 128-tile map is unchanged.</summary>
        public const int Version = 2;

        private sealed class Kind
        {
            public ResourceKind Resource;
            public int Veins, Radius, UnitsPerTile;
            public Kind(ResourceKind r, int veins, int radius, int units) { Resource = r; Veins = veins; Radius = radius; UnitsPerTile = units; }
        }

        public static DepositMap Generate(ulong seed, TerrainMap map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            var d = new DepositMap(map.Width, map.Height);
            var rng = new Pcg32(seed, RandomStreams.Deposits);
            int w = map.Width, h = map.Height;
            // Vein counts below are per 128×128 tiles of map, so larger maps keep the same density (D29).
            int area = Math.Max(1, w * h / (TerrainSettings.Scale * TerrainSettings.Scale));

            // 1. Stone: the terrain's own stone layer, off the mountains (mountain tiles are ore country and
            //    can't be zoned). Guess: 10 units per point of stone, so a rich tile holds 1,000.
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (!map.IsWater(x, y) && !map.IsMountain(x, y) && map.Stone(x, y) > 0)
                        d.Set(x, y, ResourceKind.Stone, map.Stone(x, y) * 10);

            // Candidate ground for each kind.
            var oreGround = new List<TileCoord>();      // inside the mountain, within a mine's reach of its foot
            var hillGround = new List<TileCoord>();     // stony or high ground off the mountain
            var bankGround = new List<TileCoord>();     // flat land beside rivers
            var shoreGround = new List<TileCoord>();    // low land beside the sea
            var lowGround = new List<TileCoord>();      // any low flat land (inland salt springs)
            var landDist = DistanceTo(map, (x, y) => !map.IsMountain(x, y) && !map.IsWater(x, y), 8);
            var freshDist = DistanceTo(map, (x, y) => map.IsFreshWater(x, y), 3);
            var seaDist = DistanceTo(map, (x, y) => map.Water(x, y) == WaterKind.Sea, 3);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (map.IsWater(x, y)) continue;
                    int k = y * w + x;
                    bool mountain = map.IsMountain(x, y);
                    // Ore lies hidden inside the mountain, in the outer 6 tiles a mine at its foot can reach.
                    // It isn't shown on the map; players learn of it from what their mines dig out.
                    if (mountain && landDist[k] <= 6) oreGround.Add(new TileCoord(x, y));
                    if (mountain) continue;
                    if (map.Stone(x, y) > 0 || map.Level4(x, y) >= 8) hillGround.Add(new TileCoord(x, y));
                    if (freshDist[k] <= 2 && map.Spread(x, y) <= 1) bankGround.Add(new TileCoord(x, y));
                    if (seaDist[k] <= 2 && map.Level4(x, y) <= 4) shoreGround.Add(new TileCoord(x, y));
                    if (map.Level4(x, y) <= 4 && map.Spread(x, y) == 0) lowGround.Add(new TileCoord(x, y));
                }

            // 2. Ores, by rarity. Guesses: iron one vein per 120 candidate tiles (at least 3), copper a third
            //    as many (at least 1), gold a single small vein on about 60% of maps that have mountains.
            // A map with no real mountain range (fewer than 40 reachable mountain tiles) hides its ore under its hills instead.
            bool inMountains = oreGround.Count >= 40;
            if (!inMountains) { oreGround.AddRange(hillGround); }
            int ironVeins = Math.Max(3, oreGround.Count / 120);
            var ores = new[]
            {
                new Kind(ResourceKind.Iron, ironVeins, 2, 600),
                new Kind(ResourceKind.Copper, Math.Max(1, ironVeins / 3), 2, 400),
                new Kind(ResourceKind.Gold, rng.NextInt(100) < 60 ? 1 : 0, 1, 250),
            };
            foreach (var kind in ores) Veins(d, map, rng, oreGround, kind, overwrite: true, mountainOnly: inMountains);

            // 3. Quarried kinds, per 128×128 tiles. Marble: uncommon, 2 veins in stony or high ground. Clay: 4 veins
            //    on river banks (the sea shore if there is no river). Salt: 3 salt pans on the shore, or one inland
            //    salt spring if there is no sea. All guesses. Gold stays one roll per map: rare (D27, approved).
            Veins(d, map, rng, hillGround, new Kind(ResourceKind.Marble, 2 * area, 2, 500), overwrite: true);
            Veins(d, map, rng, bankGround.Count > 0 ? bankGround : shoreGround, new Kind(ResourceKind.Clay, 4 * area, 2, 800), overwrite: false);
            if (shoreGround.Count > 0) Veins(d, map, rng, shoreGround, new Kind(ResourceKind.Salt, 3 * area, 2, 500), overwrite: false);
            else Veins(d, map, rng, lowGround, new Kind(ResourceKind.Salt, area, 1, 500), overwrite: false);
            return d;
        }

        /// <summary>
        /// Lays veins of one kind: each a rough blob of the given radius round a random candidate tile,
        /// richest in the middle. Tiles holding a rarer kind are never overwritten.
        /// </summary>
        private static void Veins(DepositMap d, TerrainMap map, Pcg32 rng, List<TileCoord> ground, Kind kind, bool overwrite, bool mountainOnly = false)
        {
            if (ground.Count == 0) return;
            for (int v = 0; v < kind.Veins; v++)
            {
                var c = ground[rng.NextInt(ground.Count)];
                int r = kind.Radius;
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        int x = c.X + dx, y = c.Y + dy;
                        if (!map.InBounds(x, y) || map.IsWater(x, y)) continue;
                        int dist = Math.Abs(dx) + Math.Abs(dy);
                        if (dist > r + 1) continue;
                        // Ragged edge: outer tiles are kept half the time.
                        if (dist > r / 2 + 1 && rng.NextInt(2) == 0) continue;
                        if (kind.Resource.IsQuarried() && map.IsMountain(x, y)) continue;   // quarries can't reach mountain tiles
                        if (mountainOnly && !map.IsMountain(x, y)) continue;                // ore stays inside the mountain
                        var here = d.KindAt(x, y);
                        if (here != ResourceKind.None && (!overwrite || Rarer(here, kind.Resource))) continue;
                        int units = kind.UnitsPerTile * (2 * (r + 1) - dist) / (2 * (r + 1));
                        d.Set(x, y, kind.Resource, Math.Max(units, kind.UnitsPerTile / 4));
                    }
            }
        }

        /// <summary>Whether <paramref name="a"/> is rarer than <paramref name="b"/> (gold beats copper beats iron; marble beats stone).</summary>
        private static bool Rarer(ResourceKind a, ResourceKind b) => Rank(a) > Rank(b);

        private static int Rank(ResourceKind k) => k switch
        {
            ResourceKind.Gold => 4, ResourceKind.Copper => 3, ResourceKind.Marble => 2, ResourceKind.Iron => 1, _ => 0,
        };

        /// <summary>Chebyshev distance in tiles to the nearest tile matching, capped at <paramref name="cap"/>.</summary>
        private static int[] DistanceTo(TerrainMap map, Func<int, int, bool> match, int cap)
        {
            int w = map.Width, h = map.Height;
            var dist = new int[w * h];
            var queue = new Queue<int>();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int k = y * w + x;
                    if (match(x, y)) { dist[k] = 0; queue.Enqueue(k); }
                    else dist[k] = cap;
                }
            while (queue.Count > 0)
            {
                int k = queue.Dequeue();
                int x = k % w, y = k / w, nd = dist[k] + 1;
                if (nd >= cap) continue;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                        int nk = ny * w + nx;
                        if (nd < dist[nk]) { dist[nk] = nd; queue.Enqueue(nk); }
                    }
            }
            return dist;
        }
    }
}
