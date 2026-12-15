using System.Linq;
using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Tests
{
    /// <summary>D23/D24: zoning for houses or apartments at levels 1–4, homes growing by roads.</summary>
    public static class HousingTests
    {
        // The real catalogue's housing families, one or two of each.
        private static readonly (string id, int f, string cat)[] Types =
        {
            ("res_1x1_L1_A_Gabled", 1, "residential"), ("res_1x1_L1_B_Brick", 1, "residential"),
            ("res_1x1_L2_A_Maintained", 1, "residential"), ("res_2x2_L2_A_Artisan", 2, "residential"),
            ("res_2x2_L3_A_Compact", 2, "residential"), ("res_2x2_L4_A_Compact", 2, "residential"),
            ("apt_setA_L1_A_Workers", 2, "apartment"), ("apt_setB_L1_B_Split", 3, "apartment"),
            ("apt_setB_L2_C_Setback", 2, "apartment"), ("apt_setB_L3_E_Gallery", 3, "apartment"),
            ("civ_3x3_Forum", 3, "civic"),
        };

        internal static Simulation NewGame(ulong seed = 42, bool demand = true)
        {
            var world = WorldFactory.Create(seed);
            foreach (var t in Types) world.BuildingTypes.Register(new BuildingType(t.id, t.f, t.cat));
            // Housing tests are about where and how homes grow, so every class wants far more homes than there are.
            if (demand) for (int c = 0; c < Population.ClassCount; c++) world.Population.ExtraTarget[c] = 100000;
            return new Simulation(world);
        }

        /// <summary>A flat, dry, empty, unzoned square of the given size near the start site.</summary>
        internal static TileCoord FlatSquare(World world, int size)
        {
            var probe = new BuildingType("probe", 1, "x");
            var s = world.Terrain.StartSite;
            for (int r = 0; r < 60; r++)
                for (int y = s.Y - r; y <= s.Y + r; y++)
                    for (int x = s.X - r; x <= s.X + r; x++)
                    {
                        bool ok = true;
                        for (int dy = 0; dy < size && ok; dy++)
                            for (int dx = 0; dx < size && ok; dx++)
                                ok = world.Buildings.CanPlace(probe, x + dx, y + dy).Accepted && world.Zones.At(x + dx, y + dy) == ZoneKind.None;
                        if (ok) return new TileCoord(x, y);
                    }
            throw new AssertionException("no flat square of " + size);
        }

        /// <summary>A 9-tile-wide block: a road down the middle column, zone on both sides.</summary>
        internal static void Street(Simulation sim, TileCoord at, int length, ZoneKind zone, int level)
        {
            Assert.That(sim.Submit(new BuildRoadCommand(RoadMap.Path(new TileCoord(at.X + 4, at.Y), new TileCoord(at.X + 4, at.Y + length - 1)))).Accepted, "road");
            Assert.That(sim.Submit(new ZoneCommand(at, new TileCoord(at.X + 8, at.Y + length - 1), zone, level)).Accepted, "zone");
        }

        [Test]
        public static void TypesKnowTheirDensityAndLevel()
        {
            var t = new BuildingType("res_2x2_L3_B_LCourt", 2, "residential");
            Assert.Equal(HousingDensity.Low, t.Density, "houses are low density");
            Assert.Equal(3, t.Level, "level from the name");
            var a = new BuildingType("apt_setB_L2_D_Court", 3, "apartment");
            Assert.Equal(HousingDensity.Dense, a.Density, "apartments are dense");
            Assert.Equal(2, a.Level, "apartment level");
            var f = new BuildingType("civ_3x3_Forum", 3, "civic");
            Assert.That(!f.IsHousing && f.Level == 0, "a forum isn't housing");
        }

        [Test]
        public static void ZoningPaintsDryLandWithALevelAndCanBeUndone()
        {
            var sim = NewGame();
            var map = sim.World.Terrain;
            Assert.That(sim.Submit(new ZoneCommand(new TileCoord(0, 0), new TileCoord(map.Width - 1, map.Height - 1), ZoneKind.LowDensityHousing, 3)).Accepted, "zone all");
            sim.Tick();
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                {
                    bool land = !map.IsWater(x, y) && !map.IsMountain(x, y);
                    Assert.Equal(land, sim.World.Zones.At(x, y) == ZoneKind.LowDensityHousing, $"tile {x},{y}");
                    Assert.Equal(land ? 3 : 0, sim.World.Zones.LevelAt(x, y), $"level at {x},{y}");
                }
            Assert.That(sim.Submit(new ZoneCommand(new TileCoord(0, 0), new TileCoord(map.Width - 1, map.Height - 1), ZoneKind.LowDensityHousing, 3)).Accepted == false, "same zone and level again changes nothing");
            var s = map.StartSite;
            Assert.That(sim.Submit(new ZoneCommand(s, new TileCoord(s.X + 2, s.Y + 2), ZoneKind.LowDensityHousing, 2)).Accepted, "another level is a change");
            Assert.That(sim.Submit(new ZoneCommand(new TileCoord(map.Width - 1, map.Height - 1), new TileCoord(0, 0), ZoneKind.None)).Accepted, "unzone all (corners either way round)");
            sim.Tick();
            Assert.Equal(0, sim.World.Zones.ZonedCount, "nothing zoned");
        }

        [Test]
        public static void HomesNeedARoad()
        {
            var sim = NewGame();
            var at = FlatSquare(sim.World, 9);
            sim.Submit(new ZoneCommand(at, new TileCoord(at.X + 8, at.Y + 8), ZoneKind.LowDensityHousing, 1));
            sim.RunDays(60);
            Assert.Equal(0, sim.World.Buildings.Count, "no road, no homes");
            sim.Submit(new BuildRoadCommand(RoadMap.Path(new TileCoord(at.X + 4, at.Y), new TileCoord(at.X + 4, at.Y + 8))));
            sim.RunDays(60);
            var homes = sim.World.Buildings.All.ToList();
            Assert.That(homes.Count >= 10, "homes grew along the road: " + homes.Count);
            foreach (var b in homes)
                Assert.That(sim.World.Housing.NearRoad(b.Origin.X, b.Origin.Y) || sim.World.Housing.NearRoad(b.Origin.X + b.Footprint - 1, b.Origin.Y + b.Footprint - 1), b.Type.Id + " by the road");
            Assert.Equal(0, sim.World.Zones.LevelAt(at.X + 4, at.Y + 2), "the road took its tiles out of the zone");
        }

        [Test]
        public static void EachZoneGrowsItsOwnKindAndLevel()
        {
            for (int level = 1; level <= 4; level++)
                foreach (var zone in new[] { ZoneKind.LowDensityHousing, ZoneKind.DenseHousing })
                {
                    var sim = NewGame();
                    var at = FlatSquare(sim.World, 9);
                    Street(sim, at, 9, zone, level);
                    sim.RunDays(90);
                    var homes = sim.World.Buildings.All.Where(b => b.Type.IsHousing).ToList();
                    Assert.That(homes.Count >= 3, $"{zone} L{level}: homes grew ({homes.Count})");
                    foreach (var b in homes)
                    {
                        Assert.Equal(zone.Density(), b.Type.Density, $"{b.Type.Id} is the zone's kind");
                        Assert.Equal(level, b.Level, $"{b.Type.Id} is the zone's level");
                        int modelLevel = zone == ZoneKind.DenseHousing && level == 4 ? 3 : level;   // no level-4 apartment art
                        Assert.Equal(modelLevel, b.Type.Level, $"{b.Type.Id} model level");
                        for (int y = b.Origin.Y; y < b.Origin.Y + b.Footprint; y++)
                            for (int x = b.Origin.X; x < b.Origin.X + b.Footprint; x++)
                                Assert.That(sim.World.Zones.At(x, y) == zone && sim.World.Zones.LevelAt(x, y) == level, "whole footprint in its zone");
                    }
                }
        }

        [Test]
        public static void RezoningRebuildsHomesToTheNewLevel()
        {
            var sim = NewGame();
            var at = FlatSquare(sim.World, 9);
            Street(sim, at, 9, ZoneKind.LowDensityHousing, 1);
            sim.RunDays(120);
            Assert.That(sim.World.Buildings.All.All(b => b.Level == 1), "level 1 street");
            sim.Submit(new ZoneCommand(at, new TileCoord(at.X + 8, at.Y + 8), ZoneKind.LowDensityHousing, 3));
            sim.RunDays(360);
            var homes = sim.World.Buildings.All.Where(b => b.Type.IsHousing).ToList();
            string list = string.Join(",", homes.Select(b => b.Type.Id + "L" + b.Level));
            Assert.That(homes.Count > 0 && homes.All(b => b.Level == 3), "all at level 3: " + list);
            // A 1×1 house hemmed in where level 3 needs 2×2 takes the level but keeps its model.
            Assert.That(homes.Count(b => b.Type.Level == 3) * 2 > homes.Count, "most rebuilt with level-3 models: " + list);
        }

        [Test]
        public static void NoZoneNoHomes()
        {
            var sim = NewGame();
            var at = FlatSquare(sim.World, 9);
            sim.Submit(new BuildRoadCommand(RoadMap.Path(at, new TileCoord(at.X + 8, at.Y))));
            sim.RunDays(200);
            Assert.Equal(0, sim.World.Buildings.Count, "nothing grows on unzoned land");
        }

        [Test]
        public static void SameSeedAndOrdersGiveTheSameTown()
        {
            string Run()
            {
                var sim = NewGame(9);
                var a = FlatSquare(sim.World, 9);
                Street(sim, a, 9, ZoneKind.LowDensityHousing, 2);
                sim.RunDays(100);
                sim.Submit(new ZoneCommand(a, new TileCoord(a.X + 8, a.Y + 8), ZoneKind.DenseHousing, 3));
                sim.RunDays(300);
                return string.Join(";", sim.World.Buildings.All.Select(b => $"{b.Id}:{b.Type.Id}@{b.Origin}L{b.Level}r{b.Rotation}"));
            }
            Assert.Equal(Run(), Run(), "replay");
        }
    }

    /// <summary>1.3 first slice: roads.</summary>
    public static class RoadTests
    {
        [Test]
        public static void PathIsAStraightLineOrOneCorner()
        {
            var p = RoadMap.Path(new TileCoord(2, 2), new TileCoord(6, 4));
            Assert.Equal(7, p.Count, "4 across + 2 up + start");
            Assert.That(p.First().Equals(new TileCoord(2, 2)) && p.Last().Equals(new TileCoord(6, 4)), "ends");
            for (int i = 1; i < p.Count; i++)
                Assert.Equal(1, System.Math.Abs(p[i].X - p[i - 1].X) + System.Math.Abs(p[i].Y - p[i - 1].Y), "connected");
            Assert.Equal(1, RoadMap.Path(new TileCoord(3, 3), new TileCoord(3, 3)).Count, "a click is one tile");
        }

        [Test]
        public static void RoadsGoOnLandAndFordsButNotWaterOrUnderBuildings()
        {
            var world = WorldFactory.Create(42);
            world.BuildingTypes.Register(new BuildingType("house", 1, "residential"));
            var sim = new Simulation(world);
            var map = world.Terrain;
            int fords = 0;
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                {
                    string b = world.Roads.Blocker(world, x, y);
                    var w = map.Water(x, y);
                    if (w == WaterKind.Sea || w == WaterKind.River || map.IsMountain(x, y)) Assert.That(b != null, $"blocked at {x},{y}");
                    else { Assert.That(b == null, $"open at {x},{y}: {b}"); if (w == WaterKind.Ford) fords++; }
                }
            var at = HousingTests.FlatSquare(world, 4);
            var side = TestRoads.Beside(sim, at, 1);
            sim.Submit(new PlaceBuildingCommand("house", at));
            sim.Tick();
            Assert.That(!sim.Submit(new BuildRoadCommand(new[] { at })).Accepted, "not under a house");
            var next = new TileCoord(at.X + 1, at.Y);
            Assert.That(sim.Submit(new BuildRoadCommand(RoadMap.Path(at, new TileCoord(at.X + 3, at.Y)))).Accepted, "the rest of the line is fine");
            sim.Tick();
            Assert.That(!world.Roads.Has(at.X, at.Y) && world.Roads.Has(next.X, next.Y), "skips the house");
            Assert.Equal(RoadMap.East | RoadMap.West, world.Roads.Mask(at.X + 2, at.Y), "a straight piece joins both sides");
            Assert.That(!sim.Submit(new PlaceBuildingCommand("house", next)).Accepted, "no building on a road");
            Assert.That(sim.Submit(new DemolishCommand(next)).Accepted, "demolish removes a road");
            sim.Tick();
            Assert.That(!world.Roads.Has(next.X, next.Y), "road gone");
        }
    }
}
