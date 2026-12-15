using System.Linq;
using MarbleIron.Core;
using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Tests
{
    /// <summary>D26: population by class, housing demand, homes built on demand, monthly history.</summary>
    public static class PopulationTests
    {
        /// <summary>A farmhouse by a road with its 16×16 of farmland zoned, so the town has food and work.</summary>
        private static void Farm(Simulation sim)
        {
            var w = sim.World;
            w.BuildingTypes.Register(new BuildingType("agr_2x2_Farmhouse", 2, "agriculture"));
            foreach (var stage in new[] { "ploughed", "growing", "ripe" })
                for (int m = 0; m < 16; m++) w.BuildingTypes.Register(new BuildingType($"agr_field_{stage}_{m:00}", 1, "agriculture"));
            var at = HousingTests.FlatSquare(w, 18);
            var o = new TileCoord(at.X + 8, at.Y + 8);
            Assert.That(sim.Submit(new BuildRoadCommand(RoadMap.Path(new TileCoord(at.X, at.Y + 7), new TileCoord(at.X + 17, at.Y + 7)))).Accepted, "farm road");
            Assert.That(sim.Submit(new PlaceBuildingCommand("agr_2x2_Farmhouse", o)).Accepted, "farmhouse");
            sim.Tick();
            Assert.That(sim.Submit(new ZoneCommand(new TileCoord(o.X - 8, o.Y - 8), new TileCoord(o.X + 9, o.Y + 9), ZoneKind.Farmland)).Accepted, "farmland");
            sim.Tick();
        }

        private static int Homes(Simulation sim, int level) => sim.World.Buildings.All.Count(b => b.Type.IsHousing && b.Level == level);

        [Test]
        public static void ANewTownFillsToWhatTheLandSupports()
        {
            var sim = HousingTests.NewGame(demand: false);
            var p = sim.World.Population;
            var at = HousingTests.FlatSquare(sim.World, 9);
            HousingTests.Street(sim, at, 9, ZoneKind.LowDensityHousing, 1);
            sim.RunDays(120);
            Assert.Equal(System.Math.Min(Population.BaseCommon, p.Food), p.Target(SocialClass.Common), "no jobs: only the founding families, if the store feeds them");
            Assert.Equal(p.Target(SocialClass.Common), p.Count(SocialClass.Common), "the common people moved in");
            Assert.That(p.Capacity(SocialClass.Common) >= p.Count(SocialClass.Common), "everyone has a bed");
            Assert.That(p.Capacity(SocialClass.Common) < p.Target(SocialClass.Common) + 3 * 6 * 2, "homes stop when demand is met: " + p.Capacity(SocialClass.Common));
            Assert.That(p.Demand(SocialClass.Common) <= 0, "no more common demand");
            Assert.That(sim.World.Zones.ZonedCount > Homes(sim, 1) + 6, "zoned land left over stays empty");
            Assert.That(p.Target(SocialClass.Working) > 0 && p.Demand(SocialClass.Working) > 0, "the commons want craftsmen");
            Assert.That(p.NeedsZoning(SocialClass.Working), "but there is no level-2 land");
            Assert.Equal(0, p.Target(SocialClass.Aristocracy), "no aristocracy without a civic building");
        }

        [Test]
        public static void EachClassBuildsOnItsOwnZonesWhenItHasDemand()
        {
            var sim = HousingTests.NewGame(demand: false);
            var p = sim.World.Population;
            Farm(sim);
            var a = HousingTests.FlatSquare(sim.World, 9);
            HousingTests.Street(sim, a, 9, ZoneKind.LowDensityHousing, 1);
            sim.Tick();
            var b = HousingTests.FlatSquare(sim.World, 9);
            HousingTests.Street(sim, b, 9, ZoneKind.DenseHousing, 2);
            sim.Tick();
            var c = HousingTests.FlatSquare(sim.World, 9);
            HousingTests.Street(sim, c, 9, ZoneKind.LowDensityHousing, 4);
            sim.RunDays(GameDate.DaysPerYear + 30);   // past the first harvest
            Assert.That(Homes(sim, 1) > 0 && Homes(sim, 2) > 0, "commons and working citizens have homes");
            Assert.Equal(0, Homes(sim, 4), "no aristocrats, no level-4 homes");
            Assert.That(p.Count(SocialClass.Working) > 0, "working citizens moved in");

            var f = HousingTests.FlatSquare(sim.World, 3);
            TestRoads.Beside(sim, f, 3);
            Assert.That(sim.Submit(new PlaceBuildingCommand("civ_3x3_Forum", f)).Accepted, "forum");
            sim.RunDays(240);
            Assert.That(p.Food > Population.BaseFood, "the harvest feeds people");
            Assert.That(p.Target(SocialClass.Aristocracy) > 0, "a forum draws an aristocracy");
            Assert.That(Homes(sim, 4) > 0, "and their homes are built on level-4 land");
            Assert.That(p.Total <= p.Food, $"everyone is fed: {p.Total} of {p.Food}");
        }

        [Test]
        public static void FoodCapsThePopulation()
        {
            var sim = HousingTests.NewGame(demand: false);
            var p = sim.World.Population;
            var at = HousingTests.FlatSquare(sim.World, 9);
            HousingTests.Street(sim, at, 9, ZoneKind.DenseHousing, 1);
            for (int i = 0; i < 3; i++)
            {
                var f = HousingTests.FlatSquare(sim.World, 3);
                TestRoads.Beside(sim, f, 3);
                Assert.That(sim.Submit(new PlaceBuildingCommand("civ_3x3_Forum", f)).Accepted, "forum");
                sim.Tick();
            }
            sim.RunDays(120);
            Assert.That(p.Food <= Population.BaseFood, "no fields: only the starting store, a year for 60");
            int sum = 0;
            for (int c = 0; c < Population.ClassCount; c++) sum += p.Target((SocialClass)c);
            Assert.That(sum <= p.Food, $"targets fit the food: {sum} of {p.Food}");
            Assert.That(p.Total <= p.Food + 5, $"and so do the people, give or take those leaving as the store runs down: {p.Total} of {p.Food}");
            Assert.Equal(0, sim.World.Food.ShortLastMonth, "nobody went hungry");
        }

        [Test]
        public static void NoFoodProductionNoGrowth()
        {
            var sim = HousingTests.NewGame(demand: false);
            var p = sim.World.Population;
            var at = HousingTests.FlatSquare(sim.World, 9);
            HousingTests.Street(sim, at, 9, ZoneKind.DenseHousing, 1);
            var f = HousingTests.FlatSquare(sim.World, 3);
            TestRoads.Beside(sim, f, 3);
            Assert.That(sim.Submit(new PlaceBuildingCommand("civ_3x3_Forum", f)).Accepted, "forum: plenty of jobs");
            sim.RunDays(60);
            Assert.That(p.Total <= Population.BaseFood && p.Total > 0, "the starting store feeds the founders: " + p.Total);
            Assert.That(p.FoodLimited, "jobs want more people than the food allows");
            int homes = sim.World.Buildings.All.Count(b => b.Type.IsHousing);
            int peak = p.Total;
            sim.RunDays(GameDate.DaysPerYear);
            Assert.Equal(0, sim.World.Food.ForecastYear, "no production");
            for (int c = 0; c < Population.ClassCount; c++) Assert.That(p.Demand((SocialClass)c) <= 0, $"no demand for class {c} without food production");
            Assert.Equal(homes, sim.World.Buildings.All.Count(b => b.Type.IsHousing), "no new homes");
            Assert.That(p.Total < peak, $"people leave as the store runs down: {peak} -> {p.Total}");
        }

        [Test]
        public static void GrowthWaitsForTheHarvest()
        {
            var sim = HousingTests.NewGame(demand: false);
            var p = sim.World.Population;
            Farm(sim);
            var at = HousingTests.FlatSquare(sim.World, 9);
            HousingTests.Street(sim, at, 9, ZoneKind.DenseHousing, 1);
            var f = HousingTests.FlatSquare(sim.World, 3);
            TestRoads.Beside(sim, f, 3);
            Assert.That(sim.Submit(new PlaceBuildingCommand("civ_3x3_Forum", f)).Accepted, "forum");
            sim.RunDays(300);
            Assert.That(sim.World.Food.FieldForecastYear > 0, "fields growing");
            Assert.That(p.Total <= p.Food && p.Total <= Population.BaseFood + 10, $"before the first harvest the store limits the town: {p.Total} (store feeds {p.Food})");
            Assert.Equal(0, sim.World.Food.ShortLastMonth, "nobody went hungry");
            sim.RunDays(150);
            Assert.That(p.Total > Population.BaseFood + 20, "after the harvest it grows: " + p.Total);
            Assert.Equal(0, sim.World.Food.ShortLastMonth, "still nobody hungry");
        }

        [Test]
        public static void PeopleLeaveWhenTheirHomesGo()
        {
            var sim = HousingTests.NewGame(demand: false);
            var p = sim.World.Population;
            var at = HousingTests.FlatSquare(sim.World, 9);
            HousingTests.Street(sim, at, 9, ZoneKind.LowDensityHousing, 1);
            sim.RunDays(200);
            int before = p.Total;
            Assert.That(before > 0, "people");
            foreach (var b in sim.World.Buildings.All.ToList()) sim.Submit(new DemolishCommand(b.Origin));
            sim.Submit(new ZoneCommand(at, new TileCoord(at.X + 8, at.Y + 8), ZoneKind.None));
            sim.RunDays(2);
            Assert.Equal(0, p.Total, "no homes, no people");
            Assert.That(p.Demand(SocialClass.Common) == 100 && p.NeedsZoning(SocialClass.Common), "full demand and nowhere to build");
        }

        [Test]
        public static void HistoryIsMonthlyAndReplays()
        {
            string Run()
            {
                var sim = HousingTests.NewGame(7, demand: false);
                var at = HousingTests.FlatSquare(sim.World, 9);
                HousingTests.Street(sim, at, 9, ZoneKind.LowDensityHousing, 1);
                sim.RunDays(GameDate.DaysPerMonth * 6);
                var h = sim.World.Population.History;
                Assert.Equal(6, h.Count, "one record a month");
                Assert.That(h.Select(r => r.Day).SequenceEqual(Enumerable.Range(0, 6).Select(m => m * GameDate.DaysPerMonth)), "on the first of each month");
                Assert.That(h[5].Total > h[1].Total, "the town grew");
                return string.Join(";", h.Select(r => $"{r.Day}:{r[SocialClass.Common]},{r[SocialClass.Working]},{r[SocialClass.Merchants]},{r[SocialClass.Aristocracy]}"))
                    + "|" + string.Join(";", sim.World.Buildings.All.Select(b => $"{b.Type.Id}@{b.Origin}r{b.Residents}"));
            }
            Assert.Equal(Run(), Run(), "replay");
        }
    }
}
