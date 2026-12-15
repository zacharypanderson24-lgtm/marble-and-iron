using MarbleIron.Core;
using System.Linq;
using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Tests
{
    /// <summary>D25: farmland and quarry ground worked from a farmhouse or quarry that has a road.</summary>
    public static class FarmTests
    {
        private static Simulation NewGame()
        {
            var world = WorldFactory.Create(42);
            world.BuildingTypes.Register(new BuildingType("agr_2x2_Farmhouse", 2, "agriculture"));
            world.BuildingTypes.Register(new BuildingType("ind_3x3_Quarry", 3, "industrial"));
            foreach (var stage in new[] { "ploughed", "growing", "ripe" })
                for (int m = 0; m < 16; m++) world.BuildingTypes.Register(new BuildingType($"agr_field_{stage}_{m:00}", 1, "agriculture"));
            return new Simulation(world);
        }

        /// <summary>A farmhouse in the middle of a flat 18×18 square, a road beside it. Returns the farmhouse origin.</summary>
        private static TileCoord Farm(Simulation sim, string type = "agr_2x2_Farmhouse", bool road = true)
        {
            var at = HousingTests.FlatSquare(sim.World, 18);
            var origin = new TileCoord(at.X + 8, at.Y + 8);
            var path = RoadMap.Path(new TileCoord(at.X, at.Y + 7), new TileCoord(at.X + 17, at.Y + 7));
            Assert.That(sim.Submit(new BuildRoadCommand(path)).Accepted, "road");
            Assert.That(sim.Submit(new PlaceBuildingCommand(type, origin)).Accepted, "building placed");
            sim.Tick();
            if (!road)   // D48: a building can't be placed without a road, but it can lose it
            {
                foreach (var t in path) sim.Submit(new DemolishCommand(t));
                sim.Tick();
            }
            return origin;
        }

        [Test]
        public static void FarmlandNeedsAFarmhouseWithARoad()
        {
            var sim = NewGame();
            var s = HousingTests.FlatSquare(sim.World, 4);
            Assert.That(!sim.Submit(new ZoneCommand(s, new TileCoord(s.X + 3, s.Y + 3), ZoneKind.Farmland)).Accepted, "no farmhouse");
            var sim2 = NewGame();
            var noRoad = Farm(sim2, road: false);
            Assert.That(!sim2.Submit(new ZoneCommand(new TileCoord(noRoad.X - 3, noRoad.Y - 3), new TileCoord(noRoad.X - 1, noRoad.Y - 1), ZoneKind.Farmland)).Accepted, "farmhouse without a road");
        }

        [Test]
        public static void FarmlandIsLimitedToTheSixteenSquareAndGrowsJoinedFields()
        {
            var sim = NewGame();
            var o = Farm(sim);
            // Ask for far more than 16×16: only the farmhouse's square is zoned.
            Assert.That(sim.Submit(new ZoneCommand(new TileCoord(o.X - 20, o.Y - 20), new TileCoord(o.X + 20, o.Y + 20), ZoneKind.Farmland)).Accepted, "zone");
            sim.Tick();
            var w = sim.World;
            int zoned = 0;
            for (int y = 0; y < w.Terrain.Height; y++)
                for (int x = 0; x < w.Terrain.Width; x++)
                    if (w.Zones.At(x, y) == ZoneKind.Farmland)
                    {
                        zoned++;
                        Assert.That(x >= o.X + 1 - 8 && x < o.X + 1 + 8 && y >= o.Y + 1 - 8 && y < o.Y + 1 + 8, $"{x},{y} inside the farm's 16×16");
                    }
            Assert.That(zoned > 150 && zoned <= 256, "zoned " + zoned);
            sim.RunDays(60);
            var fields = w.Buildings.All.Where(b => Farmland.IsField(b.Type)).ToList();
            Assert.That(fields.Count >= 100, "fields grew: " + fields.Count);
            foreach (var f in fields)
            {
                Assert.Equal(ZoneKind.Farmland, w.Zones.At(f.Origin.X, f.Origin.Y), "on farmland");
                Assert.Equal(Farmland.FieldId(Farmland.StageOn(w.Date), w.Farmland.FieldMask(f.Origin.X, f.Origin.Y)), f.Type.Id, "piece matches its neighbours and the season");
            }
        }

        [Test]
        public static void FieldsFollowTheYear()
        {
            Assert.Equal(Farmland.Stage.Ploughed, Farmland.StageOn(new GameDate(0)), "spring");
            Assert.Equal(Farmland.Stage.Growing, Farmland.StageOn(new GameDate(150)), "summer");
            Assert.Equal(Farmland.Stage.Ripe, Farmland.StageOn(new GameDate(300)), "autumn");
            var sim = NewGame();
            var o = Farm(sim);
            sim.Submit(new ZoneCommand(new TileCoord(o.X - 6, o.Y - 6), new TileCoord(o.X - 1, o.Y - 1), ZoneKind.Farmland));
            sim.RunDays(260);
            Assert.That(sim.World.Buildings.All.Where(b => Farmland.IsField(b.Type)).All(b => b.Type.Id.Contains("_ripe_")), "all ripe in autumn");
        }

        [Test]
        public static void UnzoningClearsFields()
        {
            var sim = NewGame();
            var o = Farm(sim);
            var a = new TileCoord(o.X - 6, o.Y - 6);
            var b = new TileCoord(o.X - 1, o.Y - 1);
            sim.Submit(new ZoneCommand(a, b, ZoneKind.Farmland));
            sim.RunDays(30);
            Assert.That(sim.World.Buildings.All.Any(x => Farmland.IsField(x.Type)), "fields");
            sim.Submit(new ZoneCommand(a, b, ZoneKind.None));
            sim.Tick();
            Assert.That(!sim.World.Buildings.All.Any(x => Farmland.IsField(x.Type)), "cleared");
        }

        [Test]
        public static void QuarryGroundWorksTheSameWay()
        {
            var sim = NewGame();
            Assert.That(!sim.Submit(new ZoneCommand(new TileCoord(10, 10), new TileCoord(12, 12), ZoneKind.QuarryArea)).Accepted, "no quarry");
            var o = Farm(sim, "ind_3x3_Quarry");
            Assert.That(sim.Submit(new ZoneCommand(new TileCoord(o.X - 20, o.Y - 20), new TileCoord(o.X + 20, o.Y + 20), ZoneKind.QuarryArea)).Accepted, "zone round the quarry");
            Assert.That(!sim.Submit(new ZoneCommand(new TileCoord(o.X - 20, o.Y - 20), new TileCoord(o.X + 20, o.Y + 20), ZoneKind.Farmland)).Accepted, "a quarry doesn't serve farmland");
        }
    }
}
