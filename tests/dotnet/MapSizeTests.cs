using System;
using System.Collections.Generic;
using System.Diagnostics;
using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Tests
{
    /// <summary>D29: the 512×512 settlement map, and daily work that only looks where the player has built.</summary>
    public static class MapSizeTests
    {
        [Test]
        public static void SettlementMapIs512TilesOf8Metres()
        {
            var world = WorldFactory.Create(42);
            Assert.Equal(512, world.Terrain.Width, "width");
            Assert.Equal(512, world.Terrain.Height, "height");
            Assert.Equal(32, world.Terrain.ChunksX, "chunks across");
            Assert.Equal(512, world.Deposits.Width, "deposit layer matches");
        }

        /// <summary>The per-chunk zone counts agree with the tiles, and the chunk-skipping scan visits tiles in full-scan order.</summary>
        [Test]
        public static void ZonedScanMatchesAFullScan()
        {
            var sim = HousingTests.NewGame(7);
            var map = sim.World.Terrain;
            var s = map.StartSite;
            sim.Submit(new ZoneCommand(new TileCoord(s.X - 20, s.Y - 3), new TileCoord(s.X + 25, s.Y + 30), ZoneKind.LowDensityHousing, 2));
            sim.Submit(new ZoneCommand(new TileCoord(s.X - 5, s.Y - 40), new TileCoord(s.X + 3, s.Y - 10), ZoneKind.DenseHousing, 1));
            sim.Submit(new ZoneCommand(new TileCoord(s.X - 2, s.Y), new TileCoord(s.X + 2, s.Y + 4), ZoneKind.None));
            sim.Tick();
            var zones = sim.World.Zones;

            var expected = new List<(int, int)>();
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                    if (zones.At(x, y) == ZoneKind.LowDensityHousing || zones.At(x, y) == ZoneKind.DenseHousing) expected.Add((x, y));
            var seen = new List<(int, int)>();
            zones.ForEachZoned(ZoneKind.LowDensityHousing, ZoneKind.DenseHousing, (x, y) => seen.Add((x, y)));
            Assert.That(expected.Count > 500, $"a good part zoned ({expected.Count})");
            Assert.Equal(expected.Count, seen.Count, "same tiles");
            for (int i = 0; i < expected.Count; i++) Assert.Equal(expected[i], seen[i], "same order at " + i);

            int total = 0;
            for (int cy = 0; cy < map.ChunksY; cy++)
                for (int cx = 0; cx < map.ChunksX; cx++)
                {
                    int n = 0;
                    for (int y = cy * 16; y < cy * 16 + 16; y++)
                        for (int x = cx * 16; x < cx * 16 + 16; x++)
                            if (zones.At(x, y) != ZoneKind.None) n++;
                    Assert.Equal(n, zones.ZonedInChunk(cx, cy), $"chunk {cx},{cy}");
                    total += n;
                }
            Assert.Equal(zones.ZonedCount, total, "chunk counts add up");
        }

        /// <summary>
        /// A town's day on the big map stays cheap, because growth scans only zoned chunks. The limit is loose
        /// (desktop, Release); the printed figure is the one to watch on phones.
        /// </summary>
        [Test]
        public static void ABusyDayIsCheapOnTheBigMap()
        {
            var sim = HousingTests.NewGame(42);
            var at = HousingTests.FlatSquare(sim.World, 9);
            HousingTests.Street(sim, at, 9, ZoneKind.LowDensityHousing, 1);
            sim.RunDays(30);   // warm up: homes grow every day
            var sw = Stopwatch.StartNew();
            const int days = 120;
            sim.RunDays(days);
            double ms = sw.Elapsed.TotalMilliseconds / days;
            Console.WriteLine($"      512×512 map: {ms:F2} ms per simulated day with a growing street");
            Assert.That(ms < 5.0, $"a day took {ms:F2} ms");
        }
    }
}
