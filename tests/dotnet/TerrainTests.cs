using System;
using System.Collections.Generic;
using System.Diagnostics;
using MarbleIron.Sim;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Tests
{
    public static class TerrainTests
    {
        private const int SeedCount = 60;

        /// <summary>Work package 1.1 "done when": the same seed gives the same map.</summary>
        [Test]
        public static void SameSeedGivesSameMap()
        {
            for (ulong seed = 1; seed <= 5; seed++)
                Assert.Equal(TerrainGenerator.Generate(seed).ComputeHash(), TerrainGenerator.Generate(seed).ComputeHash(), "seed " + seed);
            Assert.That(TerrainGenerator.Generate(1).ComputeHash() != TerrainGenerator.Generate(2).ComputeHash(), "different seeds differ");
        }

        /// <summary>
        /// Pins the output of generator version 2 (512×512, D29). If this fails after an intentional change, bump
        /// TerrainGenerator.Version and update the hash; if the change was not intentional, find it.
        /// Integer-only maths means this hash must also hold on device builds.
        /// </summary>
        [Test]
        public static void GeneratorOutputIsPinned()
        {
            Assert.Equal(2, TerrainGenerator.Version, "generator version");
            Assert.Equal(512, new TerrainSettings().Size, "settlement map size (D29)");
            Assert.Equal(PinnedHashSeed42, TerrainGenerator.Generate(42).ComputeHash(), "seed 42 map hash");
        }

        /// <summary>The features that grow with the map reduce to version 1 at 128 tiles: the old maps are unchanged.</summary>
        [Test]
        public static void SmallMapsMatchVersionOne()
        {
            Assert.Equal(PinnedHashSeed42Size128, TerrainGenerator.Generate(42, new TerrainSettings { Size = 128 }).ComputeHash(), "seed 42, 128 tiles");
            bool threw = false;
            try { TerrainGenerator.Generate(1, new TerrainSettings { Size = 200 }); }
            catch (System.ArgumentException) { threw = true; }
            Assert.That(threw, "size not a multiple of 128 is refused");
        }

        internal const ulong PinnedHashSeed42 = 2077047995594033783UL;        // generator version 2, 512 tiles
        internal const ulong PinnedHashSeed42Size128 = 2685327915197490945UL; // generator version 1 (and 2 at 128 tiles)

        /// <summary>Work package 1.1 "done when": mountains block movement.</summary>
        [Test]
        public static void MountainsBlockMovement()
        {
            // A ring of mountain around a flat valley: nothing inside can walk out.
            var map = new TerrainMap(32, 32);
            for (int b = 0; b <= 32; b++)
                for (int a = 0; a <= 32; a++)
                {
                    int ring = Math.Max(Math.Abs(a - 16), Math.Abs(b - 16));
                    map.SetVertexHeight(a, b, ring >= 8 && ring <= 10 ? 6 : 0);
                }
            Assert.That(map.IsMountain(16 + 8, 16), "ring tile is mountain");
            Assert.Equal(TerrainMovement.Impassable, TerrainMovement.StepCost(map, 16 + 7, 16, 16 + 8, 16), "cannot step onto a mountain");
            int inside = TerrainMovement.ReachableCount(map, 16, 16);
            Assert.That(inside > 0 && inside < 15 * 15, "valley is enclosed, reachable " + inside);
            Assert.Equal(0, TerrainMovement.ReachableCount(map, 16 + 8, 16), "mountain tiles are not walkable");

            // Open a pass through the ring: the valley joins the outside.
            for (int b = 15; b <= 18; b++)
                for (int a = 16; a <= 32; a++) map.SetVertexHeight(a, b, 0);
            Assert.That(TerrainMovement.ReachableCount(map, 16, 16) > inside, "a pass connects the valley");

            // And on generated maps: every step onto a mountain tile is impassable.
            for (ulong seed = 1; seed <= 10; seed++)
            {
                var m = TerrainGenerator.Generate(seed);
                for (int y = 0; y < m.Height; y++)
                    for (int x = 1; x < m.Width; x++)
                        if (m.IsMountain(x, y))
                            Assert.Equal(TerrainMovement.Impassable, TerrainMovement.StepCost(m, x - 1, y, x, y), $"seed {seed} mountain {x},{y}");
            }
        }

        [Test]
        public static void SlopesCostMoreAndCliffsBlock()
        {
            var map = new TerrainMap(16, 16);
            // Columns of vertices rise 0,0,1,2,...: tiles get steeper to the east.
            for (int b = 0; b <= 16; b++)
                for (int a = 0; a <= 16; a++) map.SetVertexHeight(a, b, Math.Min(3, Math.Max(0, a - 1)));
            int flat = TerrainMovement.StepCost(map, 0, 5, 0, 6);
            int up = TerrainMovement.StepCost(map, 1, 5, 2, 5);
            Assert.Equal(TerrainMovement.FlatStep, flat, "flat step");
            Assert.That(up > flat, "uphill costs more");
            Assert.Equal(up, TerrainMovement.StepCost(map, 2, 5, 1, 5), "downhill costs the same as uphill");

            // A cliff (as levelling could leave one): tile 10 at level ½, tile 11 at level 2½ (2 levels up), both below mountain.
            var cliff = new TerrainMap(16, 16);
            for (int b = 0; b <= 16; b++) { cliff.SetVertexHeight(10, b, 0); cliff.SetVertexHeight(11, b, 1); cliff.SetVertexHeight(12, b, 4); }
            Assert.That(!cliff.IsMountain(11, 5), "not a mountain");
            Assert.Equal(TerrainMovement.Impassable, TerrainMovement.StepCost(cliff, 10, 5, 11, 5), "step of 2 levels is a cliff");
        }

        [Test]
        public static void WaterRules()
        {
            var map = new TerrainMap(16, 16);
            map.SetWater(5, 5, WaterKind.River);
            map.SetWater(6, 5, WaterKind.Ford);
            map.SetWater(7, 5, WaterKind.Sea);
            Assert.Equal(TerrainMovement.Impassable, TerrainMovement.StepCost(map, 5, 4, 5, 5), "river blocks");
            Assert.Equal(TerrainMovement.Impassable, TerrainMovement.StepCost(map, 7, 4, 7, 5), "sea blocks");
            Assert.Equal(TerrainMovement.FlatStep + TerrainMovement.FordPenalty, TerrainMovement.StepCost(map, 6, 4, 6, 5), "ford is slow");
            Assert.That(map.IsFreshWater(5, 5) && map.IsFreshWater(6, 5) && !map.IsFreshWater(7, 5), "sea is not fresh water");
        }

        [Test]
        public static void GeneratedMapsAreValidAndPlayable()
        {
            var layouts = new Dictionary<TerrainLayout, int>();
            long mountain = 0, water = 0, forest = 0, stone = 0, fertile = 0, mainRegion = 0, tiles = 0;
            var sw = Stopwatch.StartNew();
            for (ulong seed = 1; seed <= SeedCount; seed++)
            {
                var m = TerrainGenerator.Generate(seed);
                layouts[m.Layout] = layouts.TryGetValue(m.Layout, out var c) ? c + 1 : 1;
                int w = m.Width, h = m.Height;
                for (int b = 0; b <= h; b++)
                    for (int a = 0; a <= w; a++)
                    {
                        int v = m.VertexHeight(a, b);
                        Assert.That(v >= TerrainMap.MinHeight && v <= TerrainMap.MaxHeight, "height in range");
                        if (a < w) Assert.That(Math.Abs(v - m.VertexHeight(a + 1, b)) <= 1, $"seed {seed}: slope limit at {a},{b}");
                        if (b < h) Assert.That(Math.Abs(v - m.VertexHeight(a, b + 1)) <= 1, $"seed {seed}: slope limit at {a},{b}");
                    }
                bool anyFresh = false;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        tiles++;
                        if (m.IsWater(x, y))
                        {
                            water++;
                            anyFresh |= m.IsFreshWater(x, y);
                            Assert.That(m.Fertility(x, y) == 0 && m.Trees(x, y) == 0 && m.Stone(x, y) == 0, "water tiles have no land resources");
                        }
                        else if (m.IsMountain(x, y)) { mountain++; Assert.Equal(0, m.Fertility(x, y), "mountains are barren"); }
                        if (m.Trees(x, y) > 0) forest++;
                        if (m.Stone(x, y) > 0 && !m.IsMountain(x, y)) stone++;
                        if (m.Fertility(x, y) >= 60) fertile++;
                    }
                Assert.That(((m.Layout & TerrainLayout.River) != 0) == anyFresh, $"seed {seed}: river layout ⇔ fresh water");
                Assert.That(m.Layout != TerrainLayout.None, "a river or a coast");

                var site = m.StartSite;
                Assert.That(TerrainMovement.IsPassable(m, site.X, site.Y) && !m.IsWater(site.X, site.Y), $"seed {seed}: start site on dry land");
                int reach = TerrainMovement.ReachableCount(m, site.X, site.Y);
                mainRegion += reach;
                Assert.That(reach >= w * h * 35 / 100, $"seed {seed}: start region only {reach} tiles");
            }
            double ms = sw.Elapsed.TotalMilliseconds / SeedCount;
            Console.WriteLine($"      {SeedCount} maps: {ms:F1} ms each; layouts {string.Join(", ", Pct(layouts))}");
            Console.WriteLine($"      tiles: mountain {P(mountain, tiles)}, water {P(water, tiles)}, forest {P(forest, tiles)}, " +
                              $"stone (foothills) {P(stone, tiles)}, fertile≥60 {P(fertile, tiles)}, reachable from start {P(mainRegion, tiles)}");
            Assert.That(mountain * 100 / tiles is >= 2 and <= 25, "mountain share " + P(mountain, tiles));
            Assert.That(forest * 100 / tiles is >= 8 and <= 45, "forest share " + P(forest, tiles));
            Assert.That(stone > 0, "some quarryable stone");
            // 400 ms: GitHub's runners take about 260 ms for the 512-tile map (D31); the phone budget comes from the benchmark.
            Assert.That(ms < 400, $"generation takes {ms:F0} ms");
        }

        [Test]
        public static void StartSiteIsGood()
        {
            for (ulong seed = 1; seed <= SeedCount; seed++)
            {
                var m = TerrainGenerator.Generate(seed);
                var s = m.StartSite;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                        Assert.That(!m.IsWater(s.X + dx, s.Y + dy) && m.Spread(s.X + dx, s.Y + dy) <= 1, $"seed {seed}: flat dry 3×3 at start");
                Assert.That(m.Fertility(s.X, s.Y) >= 30, $"seed {seed}: start fertility {m.Fertility(s.X, s.Y)}");
            }
        }

        [Test]
        public static void WorldFactoryBuildsTerrainFromTheSeed()
        {
            var a = WorldFactory.Create(99);
            var b = WorldFactory.Create(99);
            Assert.That(a.Terrain != null, "world has terrain");
            Assert.Equal(a.Terrain.ComputeHash(), b.Terrain.ComputeHash(), "same world seed, same terrain");
            var sim = new Simulation(a);
            sim.RunDays(30);
            Assert.Equal(a.Terrain.ComputeHash(), b.Terrain.ComputeHash(), "ticking does not change untouched terrain");
        }

        [Test]
        public static void TouchStampsTheChunkAndItsEdgeNeighbours()
        {
            var m = new TerrainMap(64, 64);
            m.Touch(20, 20);
            Assert.That(m.ChunkStamp(1, 1) > 0, "own chunk");
            Assert.Equal(0, m.ChunkStamp(0, 0), "far chunk untouched");
            m.Touch(16, 16);
            Assert.That(m.ChunkStamp(0, 0) > 0 && m.ChunkStamp(0, 1) > 0 && m.ChunkStamp(1, 0) > 0, "corner tile touches neighbours");
        }

        private static string P(long n, long total) => $"{n * 100.0 / total:F1}%";

        private static IEnumerable<string> Pct(Dictionary<TerrainLayout, int> d)
        {
            foreach (var kv in d) yield return $"{kv.Key} {kv.Value}";
        }
    }
}
