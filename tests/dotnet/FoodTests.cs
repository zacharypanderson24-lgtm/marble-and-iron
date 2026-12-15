using System.Linq;
using System.Reflection;
using MarbleIron.Core;
using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Food;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Tests
{
    /// <summary>D28: crops, herds, fishing, hunting, gathering, reserves and dietary variety.</summary>
    public static class FoodTests
    {
        private static Simulation NewGame(ulong seed = 42)
        {
            var world = WorldFactory.Create(seed);
            var t = world.BuildingTypes;
            t.Register(new BuildingType("agr_2x2_Farmhouse", 2, "agriculture"));
            t.Register(new BuildingType("agr_2x2_LivestockFarm", 2, "agriculture"));
            t.Register(new BuildingType("agr_2x2_FishingHut", 2, "agriculture"));
            t.Register(new BuildingType("agr_2x2_HuntingLodge", 2, "agriculture"));
            t.Register(new BuildingType("agr_1x1_GathererHut", 1, "agriculture"));
            foreach (var stage in new[] { "ploughed", "growing", "ripe" })
                for (int m = 0; m < 16; m++) t.Register(new BuildingType($"agr_field_{stage}_{m:00}", 1, "agriculture"));
            for (int m = 0; m < 16; m++) t.Register(new BuildingType($"agr_pasture_{m:00}", 1, "agriculture"));
            foreach (var s in new[] { "young", "growing", "ripe" })
            {
                t.Register(new BuildingType("agr_vineyard_" + s, 1, "agriculture"));
                t.Register(new BuildingType("agr_olivegrove_" + s, 1, "agriculture"));
            }
            world.Jobs.StaffAll = true;   // these tests are about food; staffing is tested in JobsTests (D53)
            return new Simulation(world);
        }

        /// <summary>Places a farm building in the middle of a flat 18×18 square with a road beside it.</summary>
        private static TileCoord Farm(Simulation sim, string type)
        {
            var at = HousingTests.FlatSquare(sim.World, 18);
            var origin = new TileCoord(at.X + 8, at.Y + 8);
            Assert.That(sim.Submit(new BuildRoadCommand(RoadMap.Path(new TileCoord(at.X, at.Y + 7), new TileCoord(at.X + 17, at.Y + 7)))).Accepted, "road");
            Assert.That(sim.Submit(new PlaceBuildingCommand(type, origin)).Accepted, "placed " + type);
            sim.Tick();
            return origin;
        }

        private static void SetStage(FoodSupply food, SettlementStage stage) =>
            typeof(FoodSupply).GetProperty("Stage").SetValue(food, stage);

        private static void Eat(FoodSupply food, int people) =>
            typeof(FoodSupply).GetMethod("Eat", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(food, new object[] { people });

        [Test]
        public static void ClimateFavoursDifferentCropsInDifferentPlaces()
        {
            foreach (ulong seed in new ulong[] { 1, 42, 777 })
            {
                var world = WorldFactory.Create(seed);
                var c = world.Food.Climate;
                var map = world.Terrain;
                var bestCounts = new int[7];
                for (int y = 0; y < map.Height; y += 2)
                    for (int x = 0; x < map.Width; x += 2)
                    {
                        if (map.IsWater(x, y) || map.IsMountain(x, y)) continue;
                        foreach (var crop in Agriculture.Crops)
                        {
                            int s = c.Suitability(crop, x, y);
                            Assert.That(s >= Climate.Min && s <= Climate.Max, $"suitability {s} in range");
                        }
                        bestCounts[(int)c.BestCrop(x, y, SettlementStage.ProsperousCity)]++;
                    }
                int distinct = bestCounts.Count(n => n > 0);
                Assert.That(distinct >= 3, $"seed {seed}: crops that are best somewhere: {distinct} ({string.Join(",", bestCounts)})");
            }
        }

        [Test]
        public static void LaterCropsAndHerdsWaitForTheSettlementToGrow()
        {
            var sim = NewGame();
            var o = Farm(sim, "agr_2x2_Farmhouse");
            var a = new TileCoord(o.X - 6, o.Y - 6);
            var b = new TileCoord(o.X - 1, o.Y - 1);
            Assert.Equal(SettlementStage.EarlyVillage, sim.World.Food.Stage, "starts as an early village");
            var olives = sim.Submit(ZoneCommand.Crops(a, b, Crop.Olives));
            Assert.That(!olives.Accepted && olives.Reason.Contains("Town"), "olives locked: " + olives.Reason);
            Assert.That(!sim.Submit(ZoneCommand.Crops(a, b, Crop.Barley)).Accepted, "barley locked");
            Assert.That(sim.Submit(ZoneCommand.Crops(a, b, Crop.Wheat)).Accepted, "wheat open");
            Assert.That(sim.Submit(ZoneCommand.Crops(a, b, Crop.Vegetables)).Accepted, "vegetables open");
            SetStage(sim.World.Food, SettlementStage.Town);
            Assert.That(sim.Submit(ZoneCommand.Crops(a, b, Crop.Olives)).Accepted, "olives open in a town");
            Assert.That(!sim.Submit(ZoneCommand.Pasture(a, b, Livestock.Horses)).Accepted, "horses wait for a prosperous city");
        }

        [Test]
        public static void EachTileGrowsItsCropAndTheHarvestFillsTheStore()
        {
            var sim = NewGame();
            var w = sim.World;
            SetStage(w.Food, SettlementStage.Town);
            w.Stockpile.RoomFor = null;   // unlimited storage: this test is about yields; StorageTests covers granaries (D38)
            var o = Farm(sim, "agr_2x2_Farmhouse");
            // Wheat to the west of the farmhouse, grapes to the east.
            Assert.That(sim.Submit(ZoneCommand.Crops(new TileCoord(o.X - 7, o.Y - 6), new TileCoord(o.X - 1, o.Y - 2), Crop.Wheat)).Accepted, "wheat");
            Assert.That(sim.Submit(ZoneCommand.Crops(new TileCoord(o.X + 3, o.Y - 6), new TileCoord(o.X + 8, o.Y - 2), Crop.Grapes)).Accepted, "grapes");
            sim.RunDays(40);
            var pieces = w.Buildings.All.Where(x => Farmland.IsField(x.Type)).ToList();
            Assert.That(pieces.Count >= 50, "fields grew: " + pieces.Count);
            foreach (var f in pieces)
            {
                var crop = w.Zones.CropAt(f.Origin.X, f.Origin.Y);
                bool vine = f.Type.Id.StartsWith("agr_vineyard_");
                Assert.Equal(crop == Crop.Grapes, vine, $"{f.Type.Id} on {crop}");
            }
            int wheat0 = w.Stockpile.Amount(ResourceKind.Wheat), grapes0 = w.Stockpile.Amount(ResourceKind.Grapes);
            // Expected harvest from the fields standing on harvest day.
            while (w.Date.Day != GameDate.DaysPerYear - 1) sim.Tick();
            int bonus = w.Food.FieldBonus();
            int expectWheat = 0, expectGrapes = 0;
            foreach (var f in w.Buildings.All.Where(x => Farmland.IsField(x.Type)))
            {
                var crop = w.Farmland.CropAt(f.Origin.X, f.Origin.Y);
                int y = w.Food.FieldYield(crop, f.Origin.X, f.Origin.Y, bonus);
                if (crop == Crop.Wheat) expectWheat += y; else expectGrapes += y;
            }
            int wheatBefore = w.Stockpile.Amount(ResourceKind.Wheat), grapesBefore = w.Stockpile.Amount(ResourceKind.Grapes);
            sim.Tick();   // harvest day
            Assert.Equal(wheatBefore + expectWheat, w.Stockpile.Amount(ResourceKind.Wheat), "wheat harvested");
            Assert.Equal(grapesBefore + expectGrapes, w.Stockpile.Amount(ResourceKind.Grapes), "grapes harvested");
            Assert.That(expectWheat > 1000 && expectGrapes > 500, $"a real harvest: wheat {expectWheat}, grapes {expectGrapes}");
            Assert.That(w.Food.ProducedLastYear(ResourceKind.Wheat) == expectWheat, "recorded for the food menu");
            Assert.That(w.Food.ForecastYear > 0 && w.Food.PeopleFed >= w.Food.ForecastYear / 12, "forecast feeds people");
        }

        [Test]
        public static void ChangingTheCropSwapsTheFieldPiece()
        {
            var sim = NewGame();
            var w = sim.World;
            SetStage(w.Food, SettlementStage.Town);
            var o = Farm(sim, "agr_2x2_Farmhouse");
            var a = new TileCoord(o.X - 5, o.Y - 5);
            var b = new TileCoord(o.X - 1, o.Y - 1);
            sim.Submit(ZoneCommand.Crops(a, b, Crop.Wheat));
            sim.RunDays(20);
            Assert.That(w.Buildings.All.Any(x => x.Type.Id.StartsWith("agr_field_")), "wheat fields");
            sim.Submit(ZoneCommand.Crops(a, b, Crop.Olives));
            sim.Tick();
            Assert.That(!w.Buildings.All.Any(x => x.Type.Id.StartsWith("agr_field_")), "no plain fields left");
            Assert.That(w.Buildings.All.Count(x => x.Type.Id.StartsWith("agr_olivegrove_")) >= 20, "olive groves");
        }

        [Test]
        public static void PastureNeedsALivestockFarmAndHerdsFillTheStoreMonthly()
        {
            var sim = NewGame();
            var w = sim.World;
            var farm = Farm(sim, "agr_2x2_Farmhouse");
            var noHerd = sim.Submit(ZoneCommand.Pasture(new TileCoord(farm.X - 5, farm.Y - 5), new TileCoord(farm.X - 1, farm.Y - 1), Livestock.Chickens));
            Assert.That(!noHerd.Accepted && noHerd.Reason.Contains("livestock farm"), "a farmhouse doesn't work pasture: " + noHerd.Reason);

            var sim2 = NewGame();
            w = sim2.World;
            var o = Farm(sim2, "agr_2x2_LivestockFarm");
            Assert.That(!sim2.Submit(ZoneCommand.Pasture(new TileCoord(o.X - 6, o.Y - 6), new TileCoord(o.X - 1, o.Y - 1), Livestock.Cattle)).Accepted, "cattle locked early");
            Assert.That(sim2.Submit(ZoneCommand.Pasture(new TileCoord(o.X - 7, o.Y - 6), new TileCoord(o.X - 1, o.Y - 1), Livestock.Chickens)).Accepted, "chickens");
            Assert.That(!sim2.Submit(ZoneCommand.Crops(new TileCoord(o.X + 3, o.Y + 3), new TileCoord(o.X + 5, o.Y + 5), Crop.Wheat)).Accepted, "a livestock farm doesn't work farmland");
            sim2.RunDays(30);
            var pasture = w.Buildings.All.Where(x => Farmland.IsPasture(x.Type)).ToList();
            Assert.That(pasture.Count >= 30, "pasture grew: " + pasture.Count);
            foreach (var p in pasture)
                Assert.Equal(Farmland.PastureId(w.Farmland.PastureMask(p.Origin.X, p.Origin.Y)), p.Type.Id, "fence follows the neighbours");
            int eggs = w.Stockpile.Amount(ResourceKind.Eggs);
            sim2.RunDays(GameDate.DaysPerMonth * 3);
            Assert.That(w.Stockpile.Amount(ResourceKind.Eggs) > eggs + 100, "eggs every month: " + w.Stockpile.Amount(ResourceKind.Eggs));
            Assert.That(w.Stockpile.Amount(ResourceKind.Meat) > 0, "and some meat");
        }

        [Test]
        public static void FishingHutsGoOnTheShoreFacingTheWater()
        {
            foreach (ulong seed in new ulong[] { 42, 7, 1234 })
            {
                var sim = NewGame(seed);
                var w = sim.World;
                w.BuildingTypes.TryGet("agr_2x2_FishingHut", out var hut);
                var map = w.Terrain;
                // Inland ground is refused.
                var inland = HousingTests.FlatSquare(w, 2);
                if (!Shore.TryFacing(map, inland.X, inland.Y, 2, out _))
                    Assert.That(!w.Buildings.CanPlace(hut, inland.X, inland.Y).Accepted, "not inland");
                // Find a shore spot and place it.
                TileCoord spot = default; bool found = false;
                for (int y = 0; y < map.Height - 1 && !found; y++)
                    for (int x = 0; x < map.Width - 1 && !found; x++)
                        if (w.Buildings.CanPlace(hut, x, y).Accepted) { spot = new TileCoord(x, y); found = true; }
                Assert.That(found, $"seed {seed}: a shore spot exists");
                TestRoads.Beside(sim, spot, 2);
                Assert.That(sim.Submit(new PlaceBuildingCommand("agr_2x2_FishingHut", spot, 0)).Accepted, "placed");
                sim.Tick();
                var b = w.Buildings.At(spot.X, spot.Y);
                Shore.TryFacing(map, spot.X, spot.Y, 2, out int facing);
                Assert.Equal(facing, b.Rotation, "turned to face the water");
                for (int y = spot.Y; y < spot.Y + 2; y++)
                    for (int x = spot.X; x < spot.X + 2; x++)
                        Assert.Equal(Shore.InWaterHalf(spot.X, spot.Y, 2, facing, x, y), map.IsWater(x, y), "jetty over water, hut on land");
                Assert.That(FoodBuildings.MonthlyCatch(w, b) > 0, "with its road it fishes");
                TestRoads.Cut(sim, spot, 2);   // D48: placed by a road, then cut off
                Assert.Equal(0, FoodBuildings.MonthlyCatch(w, b), "no road, no fish");
            }
        }

        [Test]
        public static void PeopleEatFromEveryFoodAndVarietyHelpsButIsNotNeeded()
        {
            var sim = NewGame();
            var food = sim.World.Food;
            var store = sim.World.Stockpile;
            Assert.Equal(FoodSupply.StartingWheat + FoodSupply.StartingVegetables + FoodSupply.StartingBerries, food.Total, "starting stores");
            Assert.Equal(food.Total / 12, food.PeopleFed, "starting stores feed people for a year");
            Assert.Equal(2, food.GroupsEaten, "grain and vegetables");
            Assert.Equal(1, food.VarietyLevel, "some variety");

            Eat(food, 72);
            Assert.Equal(72, food.EatenLastMonth, "everyone ate");
            Assert.Equal(0, food.ShortLastMonth, "nobody short");
            Assert.Equal(36, food.EatenLastMonthOf(ResourceKind.Wheat), "half from wheat, as stored");
            Assert.Equal(18, food.EatenLastMonthOf(ResourceKind.Vegetables), "a quarter vegetables");

            store.Add(ResourceKind.Fish, 300); store.Add(ResourceKind.Meat, 300); store.Add(ResourceKind.Eggs, 300); store.Add(ResourceKind.Olives, 300);
            Eat(food, 100);
            Assert.Equal(6, food.GroupsEaten, "all six groups");
            Assert.Equal(3, food.VarietyLevel, "rich diet");
            Assert.That(food.HappinessBonus > 0 && food.HealthBonus > 0, "variety helps");

            // Only grain: plain, but nobody goes hungry and nothing is taken away.
            var sim2 = NewGame();
            var f2 = sim2.World.Food;
            sim2.World.Stockpile.TryTake(ResourceKind.Vegetables, FoodSupply.StartingVegetables);
            sim2.World.Stockpile.TryTake(ResourceKind.Berries, FoodSupply.StartingBerries);
            Eat(f2, 50);
            Assert.Equal(0, f2.VarietyLevel, "plain diet");
            Assert.Equal(0, f2.HappinessBonus, "no penalty");
            Assert.Equal(0, f2.ShortLastMonth, "still fed");

            // More mouths than food: what there is gets eaten, the rest are short.
            Eat(f2, 10000);
            Assert.Equal(0, f2.Total, "store emptied");
            Assert.That(f2.ShortLastMonth > 9000, "shortage reported: " + f2.ShortLastMonth);
        }

        [Test]
        public static void FoodIsDeterministic()
        {
            string Run()
            {
                var sim = NewGame(99);
                SetStage(sim.World.Food, SettlementStage.EstablishedVillage);
                var o = Farm(sim, "agr_2x2_Farmhouse");
                sim.Submit(ZoneCommand.Crops(new TileCoord(o.X - 7, o.Y - 7), new TileCoord(o.X + 8, o.Y + 8), Crop.Barley));
                sim.RunDays(GameDate.DaysPerYear + 40);
                var s = sim.World.Stockpile;
                return string.Join(",", Agriculture.Goods.Select(k => s.Amount(k))) + "|" + sim.World.Food.ForecastYear + "|" + sim.World.Buildings.Count;
            }
            Assert.Equal(Run(), Run(), "replay");
        }
    }
}
