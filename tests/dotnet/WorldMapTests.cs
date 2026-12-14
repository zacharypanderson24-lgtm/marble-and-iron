using System;
using System.Collections.Generic;
using MarbleIron.Sim;
using MarbleIron.Sim.Geography;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Tests
{
    /// <summary>The greater world map (D32): deterministic, Mediterranean-shaped, regions, the player's place on it.</summary>
    public static class WorldMapTests
    {
        private const TerrainLayout Both = TerrainLayout.River | TerrainLayout.Coast;

        [Test]
        public static void SameSeedGivesSameWorldMap()
        {
            for (ulong seed = 1; seed <= 3; seed++)
                Assert.Equal(WorldMapGenerator.Generate(seed).ComputeHash(), WorldMapGenerator.Generate(seed).ComputeHash(), "seed " + seed);
            Assert.That(WorldMapGenerator.Generate(1).ComputeHash() != WorldMapGenerator.Generate(2).ComputeHash(), "different seeds differ");
        }

        /// <summary>
        /// Pins the output of world map generator version 1. If this fails after an intentional change, bump
        /// WorldMapGenerator.Version and update the hash here and in WorldMapEditModeTests.
        /// </summary>
        [Test]
        public static void WorldMapOutputIsPinned()
        {
            Assert.Equal(1, WorldMapGenerator.Version, "generator version");
            Assert.Equal(PinnedHashSeed42, WorldMapGenerator.Generate(42, Both).ComputeHash(), "seed 42 world map hash");
        }

        internal const ulong PinnedHashSeed42 = 9024442770834261478UL; // world map generator version 1

        /// <summary>
        /// The world map uses its own stream, so the plain local generator's pinned hash doesn't move; a new world's
        /// local map is that generator plus the settlement's climate (D32).
        /// </summary>
        [Test]
        public static void WorldMapLeavesTheLocalMapAlone()
        {
            Assert.Equal(TerrainTests.PinnedHashSeed42, TerrainGenerator.Generate(42).ComputeHash(), "plain local map hash");
            var world = WorldFactory.Create(42);
            Assert.That(world.Map != null, "the world has a world map");
            Assert.Equal(WorldMapGenerator.Generate(42, world.Terrain.Layout).ComputeHash(), world.Map.ComputeHash(), "made from the same seed and layout");
            var climate = LocalClimate.At(world.Map, world.Map.PlayerSite.X, world.Map.PlayerSite.Y);
            Assert.Equal(TerrainGenerator.Generate(42, null, climate).ComputeHash(), world.Terrain.ComputeHash(), "local map = generator + the settlement's climate");
        }

        /// <summary>Every seed gives the Mediterranean template: an ocean in the west, one inland sea joined to it, land north, south and east.</summary>
        [Test]
        public static void EveryMapIsMediterraneanShaped()
        {
            for (ulong seed = 1; seed <= 24; seed++)
            {
                var m = WorldMapGenerator.Generate(seed);
                int w = m.Width, h = m.Height;
                string at = "seed " + seed;
                Assert.Equal(MapTerrain.Ocean, m.Terrain(0, h / 2), at + ": ocean at the west edge");

                // The sea is one body reachable from the ocean, and it is big (12–35% of the map).
                var reach = WaterReachableFrom(m, 0, h / 2);
                int sea = 0, seaReached = 0, land = 0;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        var t = m.Terrain(x, y);
                        if (t == MapTerrain.Sea) { sea++; if (reach[y * w + x]) seaReached++; }
                        if (!m.IsWater(x, y)) land++;
                    }
                Assert.Equal(sea, seaReached, at + ": every sea cell joins the ocean");
                Assert.That(sea * 100 / (w * h) >= 12 && sea * 100 / (w * h) <= 35, at + $": inland sea is {sea * 100 / (w * h)}% of the map");

                // Land along the north and south edges and in the east, as Europe, Africa and Asia.
                Assert.That(LandShare(m, w / 4, w * 3 / 4, 0, 4) >= 90, at + ": land along the north");
                Assert.That(LandShare(m, w / 4, w * 3 / 4, h - 4, h) >= 90, at + ": land along the south");
                Assert.That(LandShare(m, w - 4, w, h / 4, h * 3 / 4) >= 90, at + ": land in the east");
                // Sea in the middle of the map.
                Assert.That(LandShare(m, w * 25 / 100, w * 75 / 100, h / 2 - 2, h / 2 + 2) <= 45, at + ": sea across the middle");

                // Islands: land not joined to the mainland.
                Assert.That(Islands(m) >= 4, at + ": has islands");
                // Mountains and rivers.
                int mountains = 0, rivers = 0, desert = 0;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        if (m.Terrain(x, y) == MapTerrain.Mountains) mountains++;
                        if (m.Terrain(x, y) == MapTerrain.Desert) desert++;
                        if (m.IsRiver(x, y)) rivers++;
                    }
                Assert.That(mountains > land / 100, at + ": has mountains");
                Assert.That(rivers > 100, at + ": has rivers");
                Assert.That(desert > land / 20, at + ": has desert in the south");
            }
        }

        [Test]
        public static void RiversRunToWater()
        {
            for (ulong seed = 1; seed <= 6; seed++)
            {
                var m = WorldMapGenerator.Generate(seed);
                for (int y = 0; y < m.Height; y++)
                    for (int x = 0; x < m.Width; x++)
                    {
                        if (!m.IsRiver(x, y)) continue;
                        Assert.That(!m.IsWater(x, y), $"seed {seed}: river on land at {x},{y}");
                        int cx = x, cy = y;
                        for (int steps = 0; ; steps++)
                        {
                            Assert.That(steps < m.Width * m.Height, $"seed {seed}: river from {x},{y} loops");
                            int f = m.RiverFlow(cx, cy);
                            cx += WorldMap.Dx[f - 1]; cy += WorldMap.Dy[f - 1];
                            Assert.That(m.InBounds(cx, cy), $"seed {seed}: river from {x},{y} leaves the map");
                            if (m.IsWater(cx, cy)) break;
                            Assert.That(m.IsRiver(cx, cy), $"seed {seed}: river from {x},{y} stops on dry land at {cx},{cy}");
                        }
                    }
            }
        }

        [Test]
        public static void RegionsCoverTheLandWithNamedCities()
        {
            for (ulong seed = 1; seed <= 6; seed++)
            {
                var m = WorldMapGenerator.Generate(seed);
                string at = "seed " + seed;
                Assert.That(m.Regions.Count >= 30 && m.Regions.Count <= 120, at + $": {m.Regions.Count} regions");
                var names = new HashSet<string>();
                for (int i = 0; i < m.Regions.Count; i++)
                {
                    var r = m.Regions[i];
                    Assert.Equal(i + 1, r.Id, at + ": ids in order");
                    Assert.That(names.Add(r.Name) && names.Add(r.CityName), at + ": unique names " + r.Name + "/" + r.CityName);
                    Assert.That(r.Cells > 0, at + ": region has land");
                    Assert.Equal(r.Id, m.RegionId(r.Seat.X, r.Seat.Y), at + ": the city stands in its region");
                    Assert.That(m.Terrain(r.Seat.X, r.Seat.Y) != MapTerrain.Mountains && !m.IsWater(r.Seat.X, r.Seat.Y), at + ": city on habitable land");
                }
                for (int y = 0; y < m.Height; y++)
                    for (int x = 0; x < m.Width; x++)
                        Assert.Equal(m.IsWater(x, y), m.RegionId(x, y) == 0, at + $": land has a region and water none at {x},{y}");
            }
        }

        /// <summary>The settlement sits where the local map says: on the coast if it has one, on a river if it has one.</summary>
        [Test]
        public static void PlayerSettlementMatchesTheLocalMap()
        {
            foreach (var layout in new[] { TerrainLayout.River, TerrainLayout.Coast, Both })
                for (ulong seed = 1; seed <= 8; seed++)
                {
                    var m = WorldMapGenerator.Generate(seed, layout);
                    var p = m.PlayerSite;
                    string at = $"seed {seed} {layout}";
                    Assert.Equal(m.IsCoast(p.X, p.Y), (layout & TerrainLayout.Coast) != 0, at + ": coast");
                    Assert.Equal(m.IsRiver(p.X, p.Y), (layout & TerrainLayout.River) != 0, at + ": river");
                    var r = m.PlayerRegion;
                    Assert.That(r != null && r.IsPlayer && r.Seat.Equals(p), at + ": the player's region has its seat at the settlement");
                    int players = 0;
                    foreach (var reg in m.Regions) if (reg.IsPlayer) players++;
                    Assert.Equal(1, players, at + ": one player region");
                }
        }

        [Test]
        public static void GenerationIsQuickEnoughForANewWorld()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            WorldMapGenerator.Generate(5);
            Assert.That(sw.ElapsedMilliseconds < 1500, $"took {sw.ElapsedMilliseconds} ms");
        }

        [Test]
        public static void LayoutForMatchesTheGenerator()
        {
            for (ulong seed = 1; seed <= 40; seed++)
                Assert.Equal(TerrainGenerator.Generate(seed).Layout, TerrainGenerator.LayoutFor(seed), "seed " + seed);
        }

        /// <summary>The settlement takes the biome of its place on the world map (D32, owner 2026-12-14).</summary>
        [Test]
        public static void SettlementTakesItsBiome()
        {
            var world = WorldFactory.Create(42);
            var site = world.Map.PlayerSite;
            Assert.That(world.Terrain.Climate != null, "the local map has a climate");
            Assert.Equal(world.Map.Terrain(site.X, site.Y), world.Terrain.Climate.Biome, "biome of the settlement's cell");
            Assert.Equal(world.Map.Temperature(site.X, site.Y), world.Terrain.Climate.Temperature, "temperature");

            // Without a climate the map is exactly the old one; with one only soil, trees and stone change.
            var plain = TerrainGenerator.Generate(7);
            var forest = TerrainGenerator.Generate(7, null, new LocalClimate(MapTerrain.Forest, 40, 75));
            var desert = TerrainGenerator.Generate(7, null, new LocalClimate(MapTerrain.Desert, 80, 10));
            Assert.Equal(TerrainGenerator.Generate(7).ComputeHash(), plain.ComputeHash(), "no climate: unchanged");
            int Trees(TerrainMap m) { int t = 0; for (int y = 0; y < m.Height; y++) for (int x = 0; x < m.Width; x++) t += m.Trees(x, y); return t; }
            int Fert(TerrainMap m) { long f = 0; int n = 0; for (int y = 0; y < m.Height; y++) for (int x = 0; x < m.Width; x++) if (!m.IsWater(x, y)) { f += m.Fertility(x, y); n++; } return (int)(f / n); }
            Assert.That(Trees(forest) > Trees(plain) && Trees(plain) > Trees(desert), $"trees: forest {Trees(forest)}, plain {Trees(plain)}, desert {Trees(desert)}");
            Assert.That(Fert(desert) < Fert(plain) - 15, $"desert soil poorer: {Fert(desert)} vs {Fert(plain)}");
            for (int b = 0; b <= plain.Height; b++)
                for (int a = 0; a <= plain.Width; a++)
                    Assert.Equal(plain.VertexHeight(a, b), desert.VertexHeight(a, b), "the land's shape is unchanged");
        }

        [Test]
        public static void RegionalClimateShiftsCrops()
        {
            var hot = new MarbleIron.Sim.Food.Climate(TerrainGenerator.Generate(7, null, new LocalClimate(MapTerrain.Scrub, 80, 35)));
            var cool = new MarbleIron.Sim.Food.Climate(TerrainGenerator.Generate(7, null, new LocalClimate(MapTerrain.Forest, 25, 75)));
            var map = TerrainGenerator.Generate(7);
            int olivesHot = 0, olivesCool = 0, wheatHot = 0, wheatCool = 0;
            for (int y = 0; y < map.Height; y += 4)
                for (int x = 0; x < map.Width; x += 4)
                {
                    if (map.IsWater(x, y)) continue;
                    olivesHot += hot.Suitability(MarbleIron.Sim.Food.Crop.Olives, x, y);
                    olivesCool += cool.Suitability(MarbleIron.Sim.Food.Crop.Olives, x, y);
                    wheatHot += hot.Suitability(MarbleIron.Sim.Food.Crop.Wheat, x, y);
                    wheatCool += cool.Suitability(MarbleIron.Sim.Food.Crop.Wheat, x, y);
                }
            Assert.That(olivesHot > olivesCool, "olives like the hot south");
            Assert.That(wheatCool > wheatHot, "wheat likes the wet north");
        }

        private static bool[] WaterReachableFrom(WorldMap m, int sx, int sy)
        {
            var seen = new bool[m.Width * m.Height];
            var q = new Queue<int>();
            seen[sy * m.Width + sx] = true; q.Enqueue(sy * m.Width + sx);
            while (q.Count > 0)
            {
                int k = q.Dequeue(), x = k % m.Width, y = k / m.Width;
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + WorldMap.Dx[d], ny = y + WorldMap.Dy[d];
                    if (!m.InBounds(nx, ny) || seen[ny * m.Width + nx] || !m.IsWater(nx, ny)) continue;
                    seen[ny * m.Width + nx] = true; q.Enqueue(ny * m.Width + nx);
                }
            }
            return seen;
        }

        private static int LandShare(WorldMap m, int x0, int x1, int y0, int y1)
        {
            int land = 0, all = 0;
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++) { all++; if (!m.IsWater(x, y)) land++; }
            return land * 100 / Math.Max(1, all);
        }

        private static int Islands(WorldMap m)
        {
            var seen = new bool[m.Width * m.Height];
            int count = 0;
            var q = new Queue<int>();
            for (int s = 0; s < seen.Length; s++)
            {
                if (seen[s] || m.IsWater(s % m.Width, s / m.Width)) continue;
                count++;
                seen[s] = true; q.Enqueue(s);
                while (q.Count > 0)
                {
                    int k = q.Dequeue(), x = k % m.Width, y = k / m.Width;
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = x + WorldMap.Dx[d], ny = y + WorldMap.Dy[d];
                        if (!m.InBounds(nx, ny) || seen[ny * m.Width + nx] || m.IsWater(nx, ny)) continue;
                        seen[ny * m.Width + nx] = true; q.Enqueue(ny * m.Width + nx);
                    }
                }
            }
            return count - 1; // minus the mainland
        }
    }
}
