using System;
using System.Collections.Generic;
using MarbleIron.Core;

namespace MarbleIron.Sim.Terrain
{
    public sealed class TerrainSettings
    {
        /// <summary>
        /// PROVISIONAL (D17, D29): 512×512 tiles of 8 m (4.1 km a side, 32×32 chunks). Any positive multiple of
        /// <see cref="Scale"/> tiles works; water features grow with the map (see <see cref="TerrainGenerator"/>).
        /// </summary>
        public int Size = 512;

        /// <summary>The map size the generator was first tuned at. A map of this size is generated exactly as version 1 did.</summary>
        public const int Scale = 128;
    }

    /// <summary>
    /// Generates a settlement's local terrain from a seed: integer corner heights, a river and/or a coast,
    /// fords, soil fertility, forest and stone, and a suggested founding site.
    /// <para>Only integer arithmetic is used (fixed-point value noise), so the same seed gives the same map
    /// on every device, compiler and CPU. Any change to the output must bump <see cref="Version"/>; a
    /// pinned-hash test catches accidental changes.</para>
    /// </summary>
    public static class TerrainGenerator
    {
        /// <summary>Bump whenever generated maps change. Saves will store it next to the seed (work package 1.9).
        /// Version 2 (D29): settlement maps are 512 tiles a side and the sea, the river's meanders and width and the
        /// number of fords grow with the map, and larger maps get long mountain ranges; a 128-tile map is still
        /// identical to version 1.</summary>
        public const int Version = 2;

        private const int SeaFloor = -2, RiverBed = -1;

        /// <summary>The layout <see cref="Generate"/> will pick for this seed, without generating the map.</summary>
        public static TerrainLayout LayoutFor(ulong seed) => LayoutFromRoll(new Pcg32(seed, RandomStreams.WorldGen).NextInt(100));

        private static TerrainLayout LayoutFromRoll(int roll) =>
            roll < 35 ? TerrainLayout.River : roll < 75 ? TerrainLayout.River | TerrainLayout.Coast : TerrainLayout.Coast;

        /// <param name="climate">The settlement's climate from the world map (D32), or null for the plain generator.
        /// It changes only soil, forest and stone, never the shape of the land.</param>
        public static TerrainMap Generate(ulong seed, TerrainSettings settings = null, Geography.LocalClimate climate = null)
        {
            settings ??= new TerrainSettings();
            int s = settings.Size;
            if (s < TerrainSettings.Scale || s % TerrainSettings.Scale != 0)
                throw new ArgumentException($"Map size must be a positive multiple of {TerrainSettings.Scale}", nameof(settings));
            int scale = s / TerrainSettings.Scale;           // 1 at 128 tiles, 4 at 512
            var map = new TerrainMap(s, s) { Climate = climate };
            ulong gen = StableHash.Combine(seed, RandomStreams.WorldGen);
            var rng = new Pcg32(seed, RandomStreams.WorldGen);

            // 1. Layout: 35% river only, 40% river reaching the sea, 25% coast only. Rotation picks the coast's side.
            map.Layout = LayoutFromRoll(rng.NextInt(100));
            int rotation = rng.NextInt(4);
            int coastBase = (12 + rng.NextInt(9)) * scale; // 12–20 tiles of sea per 128 tiles of map (100–160 m at 128)
            int riverBaseV = s * 3 / 10 + rng.NextInt(s * 4 / 10);
            int meanderAmp = (8 + rng.NextInt(9)) * scale; // 8–16 tiles either side per 128 tiles of map

            // 2. Water masks, laid out in canonical (u, v) space: sea at high u, river flowing towards +u.
            if ((map.Layout & TerrainLayout.Coast) != 0)
                for (int v = 0; v < s; v++)
                {
                    int width = coastBase + Signed(Noise1(Sub(gen, 1), v, 20 * scale), 5 * scale) + Signed(Noise1(Sub(gen, 2), v, 6), 2);
                    for (int u = s - width; u < s; u++) SetWater(map, rotation, u, v, WaterKind.Sea);
                }
            if ((map.Layout & TerrainLayout.River) != 0)
                CarveRiver(map, gen, rotation, riverBaseV, meanderAmp, scale);

            // 3. Heights: rolling lowland noise plus mountain massifs, then water carved in, then slopes limited.
            //    Maps larger than 128 tiles also get long mountain ranges across them (owner, 2026-12-14), and
            //    fewer stray massifs.
            int[] ranges = scale > 1 ? MountainRanges(s, gen) : null;
            int massifFrom = scale > 1 ? 47000 : 40000;
            for (int b = 0; b <= s; b++)
                for (int a = 0; a <= s; a++)
                {
                    int n = Fractal(Sub(gen, 10), a, b, 32, 3);
                    int h = Math.Max(0, (n * 5 >> 16) - 1);                  // 0–3
                    int m = Fractal(Sub(gen, 11), a, b, 56, 2);
                    if (m > massifFrom) h += (m - massifFrom) * 12 / (65536 - massifFrom); // massifs up to +12
                    if (ranges != null) h += ranges[b * (s + 1) + a];
                    map.SetVertexHeight(a, b, TerrainMap.Clamp(h, 0, TerrainMap.MaxHeight));
                }
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    var w = map.Water(x, y);
                    if (w != WaterKind.None) LowerCorners(map, x, y, w == WaterKind.Sea ? SeaFloor : RiverBed);
                }
            LimitSlopes(map);

            // 4. Soil, forest and stone.
            var freshDist = DistanceTo(map, (x, y) => map.IsFreshWater(x, y), 20);
            var seaDist = DistanceTo(map, (x, y) => map.Water(x, y) == WaterKind.Sea, 20);
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    if (map.IsWater(x, y)) continue;
                    int k = y * s + x;
                    if (map.IsMountain(x, y)) { map.SetStone(x, y, TerrainMap.MaxStone); continue; }

                    int fert = 30 + (Fractal(Sub(gen, 20), x, y, 16, 2) * 40 >> 16);
                    fert += Math.Max(0, 36 - 4 * freshDist[k]);
                    if (seaDist[k] <= 2) fert -= 10;
                    fert -= map.Spread(x, y) * 10;
                    if (map.Level4(x, y) >= 12) fert -= 15;
                    if (climate != null) fert += climate.FertilityOffset;
                    map.SetFertility(x, y, fert);

                    int trees = (Fractal(Sub(gen, 21), x, y, 12, 3) - 34000) * 6 / (65536 - 34000);
                    if (map.Level4(x, y) >= 8) trees++;
                    if (climate != null) trees = climate.AdjustTrees(trees, freshDist[k]);
                    map.SetTrees(x, y, trees);

                    int stoneNoise = Fractal(Sub(gen, 22), x, y, 10, 2);
                    if (NextToMountain(map, x, y) && stoneNoise > 30000) map.SetStone(x, y, 40 + (stoneNoise * 40 >> 16));
                    else if (map.Level4(x, y) >= 10 && stoneNoise > 45000) map.SetStone(x, y, 20 + (stoneNoise * 40 >> 16));
                    else if (climate != null && climate.Stony && stoneNoise > 47000) map.SetStone(x, y, 15 + (stoneNoise * 30 >> 16)); // stony ground of dry or hilly land
                }

            map.StartSite = ChooseStartSite(map, freshDist);
            return map;
        }

        // ---- Mountain ranges ----------------------------------------------------------------

        // cos and sin × 1024 for 32 headings, so the ranges are laid out with integers only (D20).
        private static readonly int[] Cos32 = { 1024, 1004, 946, 851, 724, 569, 392, 200, 0, -200, -392, -569, -724, -851, -946, -1004, -1024, -1004, -946, -851, -724, -569, -392, -200, 0, 200, 392, 569, 724, 851, 946, 1004 };
        private static readonly int[] Sin32 = { 0, 200, 392, 569, 724, 851, 946, 1004, 1024, 1004, 946, 851, 724, 569, 392, 200, 0, -200, -392, -569, -724, -851, -946, -1004, -1024, -1004, -946, -851, -724, -569, -392, -200 };

        /// <summary>
        /// Extra height per vertex from long mountain ranges: 2–3 ridges on a 512-tile map, each a winding line
        /// 55–95% of the map long, with a rounded, ragged cross-section about 40–70 tiles of mountain wide, a crest
        /// that rises and falls, and 1–2 passes (low saddles) so the land on either side stays connected.
        /// Rivers cut through them later (water is carved after heights), which makes further passes.
        /// </summary>
        private static int[] MountainRanges(int s, ulong gen)
        {
            var rng = new Pcg32(Sub(gen, 40), RandomStreams.WorldGen);
            var ridge = new int[(s + 1) * (s + 1)];
            var one = new int[ridge.Length];
            // Noise shared by every range, worked out once per vertex: edge raggedness and slope roughness.
            var widthPct = new byte[ridge.Length];
            var rough = new sbyte[ridge.Length];
            for (int b = 0; b <= s; b++)
                for (int a = 0; a <= s; a++)
                {
                    widthPct[b * (s + 1) + a] = (byte)(65 + (Fractal(Sub(gen, 45), a, b, 32, 3) * 70 >> 16));
                    rough[b * (s + 1) + a] = (sbyte)Signed(Fractal(Sub(gen, 46), a, b, 10, 2), 3);
                }
            int count = 2 + rng.NextInt(2) + (s >= 1024 ? 1 : 0);
            const int Step = 8, One = 1024;
            var px = new List<long>(); var py = new List<long>(); var ph = new List<int>(); var pd = new List<int>();
            for (int r = 0; r < count; r++)
            {
                // Centre somewhere in the middle 70% of the map; the range runs both ways from it.
                long cx = (s * 15 / 100 + rng.NextInt(s * 70 / 100)) * (long)One, cy = (s * 15 / 100 + rng.NextInt(s * 70 / 100)) * (long)One;
                int heading = rng.NextInt(32);
                int length = s * (55 + rng.NextInt(41)) / 100;
                int steps = Math.Max(2, length / Step);
                int halfWidth = 34 + rng.NextInt(16) + s / 64;      // tiles: 42–57 at 512
                int crest = 5 + rng.NextInt(3);                      // levels above the lowland (heights stop at 8)
                px.Clear(); py.Clear(); ph.Clear(); pd.Clear();
                Array.Clear(one, 0, one.Length);
                // Walk from the centre backwards for half the steps, then lay the line out forwards from there.
                long x = cx, y = cy; int dir = (heading + 16) % 32;
                for (int i = 0; i < steps / 2; i++)
                {
                    dir = (dir + Wobble(rng) + 32) % 32;
                    x += Cos32[dir] * Step; y += Sin32[dir] * Step;
                }
                dir = (dir + 16) % 32;
                for (int i = 0; i <= steps; i++)
                {
                    px.Add(x); py.Add(y); pd.Add(dir);
                    // The crest rises and falls along the range.
                    ph.Add(crest + Signed(Noise1(Sub(gen, 41 + (ulong)r), i * Step, 40), 2));
                    dir = (dir + Wobble(rng) + 32) % 32;
                    x += Cos32[dir] * Step; y += Sin32[dir] * Step;
                }
                for (int i = 0; i < steps; i++)
                    RidgeSegment(one, s, widthPct, rough, px[i], py[i], ph[i], px[i + 1], py[i + 1], ph[i + 1], halfWidth);
                // Passes: 1–2 narrow saddles cut straight across the range.
                int passes = 1 + rng.NextInt(2);
                for (int p = 0; p < passes; p++)
                {
                    int at = TerrainMap.Clamp((steps * (p * 2 + 1)) / (passes * 2) + rng.NextInt(5) - 2, 1, steps - 1);
                    CutPass(one, s, gen, px[at], py[at], pd[at], halfWidth * 5 / 4 + 2);
                }
                for (int k = 0; k < ridge.Length; k++) if (one[k] > ridge[k]) ridge[k] = one[k];
            }
            return ridge;
        }

        /// <summary>
        /// A pass across a range at (cx, cy) (fixed point) whose line runs along heading <paramref name="dir"/>:
        /// within <paramref name="reach"/> tiles to either side, the ridge is scaled by (along / 7)², where
        /// along is the distance in tiles along the range from the pass (wandering up to 5 tiles), so it falls to
    /// nothing on a narrow, winding saddle.
        /// </summary>
        private static void CutPass(int[] ridge, int s, ulong gen, long cx, long cy, int dir, int reach)
        {
            const int One = 1024, R = 7;
            int x0 = (int)Math.Max(0, cx / One - reach), x1 = (int)Math.Min(s, cx / One + reach);
            int y0 = (int)Math.Max(0, cy / One - reach), y1 = (int)Math.Min(s, cy / One + reach);
            for (int b = y0; b <= y1; b++)
                for (int a = x0; a <= x1; a++)
                {
                    long qx = (long)a * One - cx, qy = (long)b * One - cy;
                    long across = (-qx * Sin32[dir] + qy * Cos32[dir]) / (One * One);   // tiles to the side
                    // The pass winds a little as it crosses the range.
                    long along = Math.Abs((qx * Cos32[dir] + qy * Sin32[dir]) / One + Signed(Noise1(Sub(gen, 47), (int)across + 1000, 16), 5) * One);
                    if (along >= R * One) continue;
                    int k = b * (s + 1) + a;
                    ridge[k] = (int)(ridge[k] * along * along / ((long)R * R * One * One));
                }
        }

        /// <summary>Heading change per step: mostly straight on, sometimes a 1/32 turn either way.</summary>
        private static int Wobble(Pcg32 rng)
        {
            int r = rng.NextInt(10);
            return r < 2 ? -1 : r < 4 ? 1 : 0;
        }

        /// <summary>
        /// Raises vertices near one segment of a ridge line (fixed point, 1024 per tile) to a rounded profile:
        /// the crest height (interpolated along the segment) times (1 − (d / w)²), where the half width w is
        /// varied −35%…+35% by noise so the range's edge is ragged, with small peaks and gullies on its slopes. Keeps the highest value where segments overlap.
        /// </summary>
        private static void RidgeSegment(int[] ridge, int s, byte[] widthPct, sbyte[] rough, long ax, long ay, int ha, long bx, long by, int hb, int halfWidth)
        {
            const int One = 1024;
            int reach = halfWidth * 5 / 4 + 1;
            int x0 = (int)Math.Max(0, Math.Min(ax, bx) / One - reach), x1 = (int)Math.Min(s, Math.Max(ax, bx) / One + reach);
            int y0 = (int)Math.Max(0, Math.Min(ay, by) / One - reach), y1 = (int)Math.Min(s, Math.Max(ay, by) / One + reach);
            long dx = bx - ax, dy = by - ay, len2 = dx * dx + dy * dy;
            if (len2 == 0) return;
            for (int b = y0; b <= y1; b++)
                for (int a = x0; a <= x1; a++)
                {
                    long qx = (long)a * One - ax, qy = (long)b * One - ay;
                    long t = (qx * dx + qy * dy) * One / len2;           // 0–1024 along the segment
                    if (t < 0) t = 0; else if (t > One) t = One;
                    long ex = qx - dx * t / One, ey = qy - dy * t / One;
                    long d2 = (ex * ex + ey * ey) / One;                  // squared distance, ×1024 per tile²
                    int k = b * (s + 1) + a;
                    int w = halfWidth * widthPct[k] / 100;
                    long w2 = (long)w * w * One;
                    if (d2 >= w2) continue;
                    int crest = (int)(ha + (hb - ha) * t / One);
                    int h = (int)(crest * (w2 - d2) / w2);
                    if (h > 2) h += rough[k];                                      // peaks and gullies on the slopes
                    if (h > ridge[k]) ridge[k] = h;
                }
        }

        // ---- Water --------------------------------------------------------------------------

        /// <summary>
        /// The river: <c>2 + k/4</c> tiles wide (2 at 128 tiles, 3 at 512) with long meanders that scale with the map,
        /// and <c>2k</c> fords spread along its course.
        /// </summary>
        private static void CarveRiver(TerrainMap map, ulong gen, int rotation, int baseV, int amp, int k)
        {
            int extra = k / 4;                                  // tiles of width beyond 2
            int s = map.Width;
            var spanMin = new int[s];
            var spanMax = new int[s];
            int prev = -1;
            for (int u = 0; u < s; u++)
            {
                int c = baseV + Signed(Noise1(Sub(gen, 3), u, 28 * k), amp) + Signed(Noise1(Sub(gen, 4), u, 9), 3);
                c = TerrainMap.Clamp(c, 3, s - 5 - extra);
                int lo = prev < 0 ? c : Math.Min(prev, c), hi = (prev < 0 ? c : Math.Max(prev, c)) + 1 + extra; // 4-connected
                spanMin[u] = lo; spanMax[u] = hi;
                for (int v = lo; v <= hi; v++)
                    if (GetWater(map, rotation, u, v) == WaterKind.None) SetWater(map, rotation, u, v, WaterKind.River);
                prev = c;
            }
            // 2k fords, each where the river is narrowest within its stretch of the course (before the sea):
            // 15–45% and 55–85% of the course on a 128-tile map; equal stretches less 10% at each end on larger ones.
            int last = s - 1;
            while (last > 0 && GetWater(map, rotation, last, spanMin[last]) == WaterKind.Sea) last--;
            int fords = 2 * k;
            if (fords == 2)
            {
                PlaceFord(map, rotation, spanMin, spanMax, last * 15 / 100, last * 45 / 100, gen);
                PlaceFord(map, rotation, spanMin, spanMax, last * 55 / 100, last * 85 / 100, gen);
            }
            else
                for (int f = 0; f < fords; f++)
                    PlaceFord(map, rotation, spanMin, spanMax, last * (10 * f + 1) / (10 * fords), last * (10 * f + 9) / (10 * fords), gen);
        }

        private static void PlaceFord(TerrainMap map, int rotation, int[] lo, int[] hi, int from, int to, ulong gen)
        {
            int best = -1, bestKey = int.MaxValue;
            for (int u = Math.Max(1, from); u <= to; u++)
            {
                int key = (hi[u] - lo[u]) * 65536 + (int)(StableHash.Combine(Sub(gen, 5), (ulong)u) & 0xFFFF);
                if (key < bestKey) { bestKey = key; best = u; }
            }
            if (best < 0) return;
            for (int v = lo[best]; v <= hi[best]; v++)
                if (GetWater(map, rotation, best, v) == WaterKind.River) SetWater(map, rotation, best, v, WaterKind.Ford);
        }

        /// <summary>Maps canonical coordinates to the map, rotated by 0–3 quarter turns.</summary>
        private static void ToMap(int s, int rotation, int u, int v, out int x, out int y)
        {
            switch (rotation)
            {
                case 0: x = u; y = v; break;
                case 1: x = s - 1 - v; y = u; break;
                case 2: x = s - 1 - u; y = s - 1 - v; break;
                default: x = v; y = s - 1 - u; break;
            }
        }

        private static void SetWater(TerrainMap map, int rotation, int u, int v, WaterKind w)
        {
            ToMap(map.Width, rotation, u, v, out int x, out int y);
            if (map.InBounds(x, y)) map.SetWater(x, y, w);
        }

        private static WaterKind GetWater(TerrainMap map, int rotation, int u, int v)
        {
            ToMap(map.Width, rotation, u, v, out int x, out int y);
            return map.InBounds(x, y) ? map.Water(x, y) : WaterKind.None;
        }

        // ---- Heights ------------------------------------------------------------------------

        private static void LowerCorners(TerrainMap map, int x, int y, int h)
        {
            for (int db = 0; db <= 1; db++)
                for (int da = 0; da <= 1; da++)
                    if (map.VertexHeight(x + da, y + db) > h) map.SetVertexHeight(x + da, y + db, h);
        }

        /// <summary>
        /// Lowers vertices until no two orthogonal neighbours differ by more than one level (a two-pass
        /// distance transform). Water carves valleys with walkable banks; mountains keep their height
        /// away from water. Only lowers, so carved water stays put.
        /// </summary>
        internal static void LimitSlopes(TerrainMap map)
        {
            int w = map.Width, h = map.Height;
            bool changed = true;
            while (changed)
            {
                changed = false;
                for (int b = 0; b <= h; b++)
                    for (int a = 0; a <= w; a++)
                    {
                        int v = map.VertexHeight(a, b), lim = v;
                        if (a > 0) lim = Math.Min(lim, map.VertexHeight(a - 1, b) + 1);
                        if (b > 0) lim = Math.Min(lim, map.VertexHeight(a, b - 1) + 1);
                        if (lim < v) { map.SetVertexHeight(a, b, lim); changed = true; }
                    }
                for (int b = h; b >= 0; b--)
                    for (int a = w; a >= 0; a--)
                    {
                        int v = map.VertexHeight(a, b), lim = v;
                        if (a < w) lim = Math.Min(lim, map.VertexHeight(a + 1, b) + 1);
                        if (b < h) lim = Math.Min(lim, map.VertexHeight(a, b + 1) + 1);
                        if (lim < v) { map.SetVertexHeight(a, b, lim); changed = true; }
                    }
            }
        }

        // ---- Layers -------------------------------------------------------------------------

        /// <summary>4-neighbour tile distance to the nearest tile matching <paramref name="source"/>, capped.</summary>
        private static int[] DistanceTo(TerrainMap map, Func<int, int, bool> source, int cap)
        {
            int w = map.Width, h = map.Height;
            var dist = new int[w * h];
            var q = new Queue<int>();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (source(x, y)) { dist[y * w + x] = 0; q.Enqueue(y * w + x); }
                    else dist[y * w + x] = cap;
                }
            while (q.Count > 0)
            {
                int k = q.Dequeue(), x = k % w, y = k / w, d = dist[k] + 1;
                if (d >= cap) continue;
                if (x > 0 && dist[k - 1] > d) { dist[k - 1] = d; q.Enqueue(k - 1); }
                if (x < w - 1 && dist[k + 1] > d) { dist[k + 1] = d; q.Enqueue(k + 1); }
                if (y > 0 && dist[k - w] > d) { dist[k - w] = d; q.Enqueue(k - w); }
                if (y < h - 1 && dist[k + w] > d) { dist[k + w] = d; q.Enqueue(k + w); }
            }
            return dist;
        }

        private static bool NextToMountain(TerrainMap map, int x, int y)
        {
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                    if ((dx != 0 || dy != 0) && map.InBounds(x + dx, y + dy) && map.IsMountain(x + dx, y + dy)) return true;
            return false;
        }

        // ---- Start site ---------------------------------------------------------------------

        /// <summary>
        /// The best founding tile in the largest walkable region: a flat, dry 3×3 at least 10 tiles from the
        /// edge, scored on fertility, fresh water within reach, and timber and stone nearby.
        /// </summary>
        private static TileCoord ChooseStartSite(TerrainMap map, int[] freshDist)
        {
            int w = map.Width, h = map.Height;
            var labels = new int[w * h];
            var sizes = new List<int>();
            TerrainMovement.LabelRegions(map, labels, sizes);
            int main = 0;
            for (int i = 1; i < sizes.Count; i++) if (sizes[i] > sizes[main]) main = i;

            var trees = SummedArea(map, (x, y) => map.Trees(x, y));
            var stone = SummedArea(map, (x, y) => map.Stone(x, y) > 0 && !map.IsMountain(x, y) ? 1 : 0);

            TileCoord best = default; int bestScore = int.MinValue; bool found = false;
            const int margin = 10;
            for (int y = margin; y < h - margin; y++)
                for (int x = margin; x < w - margin; x++)
                {
                    bool ok = true;
                    for (int dy = -1; dy <= 1 && ok; dy++)
                        for (int dx = -1; dx <= 1 && ok; dx++)
                        {
                            int tx = x + dx, ty = y + dy;
                            ok = labels[ty * w + tx] == main && !map.IsWater(tx, ty) && map.Spread(tx, ty) <= 1;
                        }
                    if (!ok) continue;
                    int fd = freshDist[y * w + x];
                    int score = map.Fertility(x, y) * 2
                        + (fd <= 4 ? 40 : fd <= 8 ? 20 : 0)
                        + Math.Min(20, BoxSum(trees, w, x - 8, y - 8, x + 8, y + 8) / 4)
                        + (BoxSum(stone, w, x - 10, y - 10, x + 10, y + 10) > 0 ? 15 : 0)
                        - map.Spread(x, y) * 10;
                    if (score > bestScore) { bestScore = score; best = new TileCoord(x, y); found = true; }
                }
            if (found) return best;
            for (int k = 0; k < labels.Length; k++) if (labels[k] == main) return new TileCoord(k % w, k / w);
            return new TileCoord(w / 2, h / 2);
        }

        private static int[] SummedArea(TerrainMap map, Func<int, int, int> value)
        {
            int w = map.Width, h = map.Height;
            var sat = new int[(w + 1) * (h + 1)];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    sat[(y + 1) * (w + 1) + x + 1] = value(x, y) + sat[y * (w + 1) + x + 1] + sat[(y + 1) * (w + 1) + x] - sat[y * (w + 1) + x];
            return sat;
        }

        private static int BoxSum(int[] sat, int w, int x0, int y0, int x1, int y1)
        {
            int h = sat.Length / (w + 1) - 1;
            x0 = Math.Max(0, x0); y0 = Math.Max(0, y0); x1 = Math.Min(w - 1, x1); y1 = Math.Min(h - 1, y1);
            int W = w + 1;
            return sat[(y1 + 1) * W + x1 + 1] - sat[y0 * W + x1 + 1] - sat[(y1 + 1) * W + x0] + sat[y0 * W + x0];
        }

        // ---- Integer value noise ------------------------------------------------------------

        private static ulong Sub(ulong gen, ulong layer) => StableHash.Combine(gen, layer);

        /// <summary>Lattice value 0–65535 at integer point (x, y).</summary>
        private static int Lattice(ulong seed, int x, int y) =>
            (int)(StableHash.Combine(seed, ((ulong)(uint)x << 32) | (uint)y) >> 48);

        /// <summary>Smoothstep in Q16: t in 0–65536.</summary>
        private static int Smooth(int t)
        {
            long tt = t;
            return (int)((tt * tt * (3L * 65536 - 2 * tt)) >> 32);
        }

        private static int FloorDiv(int a, int b) => a >= 0 ? a / b : -((-a + b - 1) / b);

        /// <summary>Smooth value noise, 0–65535, with lattice spacing <paramref name="cell"/>.</summary>
        internal static int Noise(ulong seed, int x, int y, int cell)
        {
            int ix = FloorDiv(x, cell), iy = FloorDiv(y, cell);
            int sx = Smooth((x - ix * cell) * 65536 / cell), sy = Smooth((y - iy * cell) * 65536 / cell);
            int a = Lattice(seed, ix, iy), b = Lattice(seed, ix + 1, iy);
            int c = Lattice(seed, ix, iy + 1), d = Lattice(seed, ix + 1, iy + 1);
            int ab = a + (int)(((long)(b - a) * sx) >> 16);
            int cd = c + (int)(((long)(d - c) * sx) >> 16);
            return ab + (int)(((long)(cd - ab) * sy) >> 16);
        }

        private static int Noise1(ulong seed, int x, int cell) => Noise(seed, x, 0, cell);

        /// <summary>Octaves of value noise (each half the cell size and weight), 0–65535.</summary>
        internal static int Fractal(ulong seed, int x, int y, int cell, int octaves)
        {
            long sum = 0, total = 0; int weight = 1 << octaves;
            for (int o = 0; o < octaves && cell >= 2; o++, cell /= 2, weight /= 2)
            {
                sum += (long)Noise(StableHash.Combine(seed, (ulong)o), x, y, cell) * weight;
                total += weight;
            }
            return (int)(sum / total);
        }

        /// <summary>Noise value mapped to −amp…+amp.</summary>
        private static int Signed(int noise, int amp) => (int)(((long)noise - 32768) * amp / 32768);
    }
}
