using System.Linq;
using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Combat;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Tests
{
    /// <summary>D50: spring houses, aqueducts, cisterns and fountains; irrigation; water and food lost with the ground under siege.</summary>
    public static class WaterTests
    {
        private static Simulation NewGame(ulong seed = 42)
        {
            var sim = HousingTests.NewGame(seed);
            var t = sim.World.BuildingTypes;
            TestWater.Register(sim.World);
            t.Register(new BuildingType("agr_2x2_Farmhouse", 2, "agriculture"));
            foreach (var stage in new[] { "ploughed", "growing", "ripe" })
                for (int m = 0; m < 16; m++) t.Register(new BuildingType($"agr_field_{stage}_{m:00}", 1, "agriculture"));
            sim.World.Jobs.StaffAll = true;   // these tests are about water; staffing is tested in JobsTests (D53)
            return sim;
        }

        /// <summary>A street of common homes with people in them, watered by a fountain on an aqueduct along its road.</summary>
        private static (TileCoord at, Building spring, Building fountain) WateredStreet(Simulation sim, int homes = 6)
        {
            var w = sim.World;
            var at = HousingTests.FlatSquare(w, 9);
            HousingTests.Street(sim, at, 9, ZoneKind.LowDensityHousing, 1);
            for (int d = 0; d < 200 && w.Buildings.All.Count(b => b.Type.IsHousing) < homes; d++) sim.Tick();
            var spring = TestWater.Aqueduct(sim, at);
            w.BuildingTypes.TryGet(TestWater.Fountain, out var ft);
            for (int y = at.Y; y < at.Y + 9; y++)
                foreach (int x in new[] { at.X + 3, at.X + 5 })
                    if (PlaceBuildingCommand.Check(w, ft, x, y).Accepted)
                    {
                        Assert.That(sim.Submit(new PlaceBuildingCommand(TestWater.Fountain, new TileCoord(x, y))).Accepted, "fountain");
                        sim.Tick();
                        return (at, spring, w.Buildings.At(x, y));
                    }
            throw new AssertionException("no room for a fountain on the street");
        }

        private static bool HasWater(World w, Building home) => (w.Services.Met(home) & Services.Bit(Need.Water)) != 0;

        [Test]
        public static void SpringHousesGoByARiverOrTheMountains()
        {
            var sim = NewGame();
            var w = sim.World;
            var map = w.Terrain;
            w.BuildingTypes.TryGet(TestWater.Spring, out var spring);
            TileCoord? bySource = null, dry = null;
            for (int y = 2; y < map.Height - 4 && (bySource == null || dry == null); y++)
                for (int x = 2; x < map.Width - 4 && (bySource == null || dry == null); x++)
                {
                    if (!w.Buildings.CanPlace(spring, x, y).Accepted) continue;
                    bool near = false;
                    for (int ty = y - 1; ty <= y + 2; ty++)
                        for (int tx = x - 1; tx <= x + 2; tx++)
                            near |= map.IsFreshWater(tx, ty) || map.IsMountain(tx, ty);
                    if (near) bySource ??= new TileCoord(x, y); else dry ??= new TileCoord(x, y);
                }
            Assert.That(bySource.HasValue && dry.HasValue, "found both kinds of ground");
            Assert.Equal(null, WaterSupply.Blocker(w, spring, bySource.Value.X, bySource.Value.Y), "by a river or the mountains");
            Assert.Equal(WaterSupply.NoSource, WaterSupply.Blocker(w, spring, dry.Value.X, dry.Value.Y), "not on open ground");
        }

        [Test]
        public static void FountainsAndCisternsStandOnAnAqueduct()
        {
            var sim = NewGame();
            var w = sim.World;
            var at = HousingTests.FlatSquare(w, 9);
            Assert.That(sim.Submit(new BuildRoadCommand(RoadMap.Path(new TileCoord(at.X + 4, at.Y), new TileCoord(at.X + 4, at.Y + 8)))).Accepted, "road");
            sim.Tick();
            w.BuildingTypes.TryGet(TestWater.Fountain, out var ft);
            var spot = new TileCoord(at.X + 5, at.Y + 4);
            var r = PlaceBuildingCommand.Check(w, ft, spot.X, spot.Y);
            Assert.That(!r.Accepted && r.Reason == WaterSupply.NoAqueduct, "no aqueduct, no fountain: " + r.Reason);
            // An aqueduct ordered in the same pause counts, like a road (D48).
            Assert.That(sim.Submit(new BuildAqueductCommand(RoadMap.Path(new TileCoord(at.X + 4, at.Y), new TileCoord(at.X + 4, at.Y + 8)))).Accepted, "aqueduct over the road");
            Assert.That(sim.Submit(new PlaceBuildingCommand(TestWater.Fountain, spot)).Accepted, "fountain beside the ordered aqueduct");
            sim.Tick();
            Assert.That(w.Buildings.At(spot.X, spot.Y) != null && w.Aqueducts.Has(at.X + 4, at.Y + 4) && w.Roads.Has(at.X + 4, at.Y + 4), "the aqueduct arches over the road");
            Assert.That(!w.Buildings.CanPlace(ft, at.X + 4, at.Y + 2).Accepted, "nothing is built under an aqueduct");
        }

        [Test]
        public static void AFountainWatersHomesUntilTheAqueductIsCut()
        {
            var sim = NewGame();
            var w = sim.World;
            var (at, spring, fountain) = WateredStreet(sim);
            var home = w.Buildings.All.First(b => b.Type.IsHousing);
            Assert.That(w.Water.Supplies(fountain), "water flows to the fountain");
            Assert.That(HasWater(w, home), "the home has water");
            // Demolishing the aqueduct at the spring house leaves the road and stops the water.
            Assert.That(sim.Submit(new DemolishCommand(new TileCoord(at.X + 4, at.Y))).Accepted, "aqueduct tile demolished");
            sim.Tick();
            Assert.That(w.Roads.Has(at.X + 4, at.Y) && !w.Aqueducts.Has(at.X + 4, at.Y), "the road stays");
            Assert.That(!w.Water.SpringWorks(spring), "the spring house has no aqueduct");
            Assert.That(!w.Water.Supplies(fountain), "the fountain is dry");
            Assert.That(!HasWater(w, home), "the home has no water");
            Assert.That(BuildingInfo.Status(w, fountain).Any(l => l.StartsWith("!Dry")), "the fountain says it is dry");
        }

        [Test]
        public static void CisternsKeepTheFountainsRunningWhenTheEnemyCutsTheAqueduct()
        {
            var sim = NewGame();
            var w = sim.World;
            var (at, spring, fountain) = WateredStreet(sim);
            w.BuildingTypes.TryGet(TestWater.Cistern, out var ct);
            Building cistern = null;
            for (int y = at.Y + 9; y >= at.Y && cistern == null; y--)
                foreach (int x in new[] { at.X + 5, at.X + 2 })
                    if (cistern == null && PlaceBuildingCommand.Check(w, ct, x, y).Accepted)
                    {
                        Assert.That(sim.Submit(new PlaceBuildingCommand(TestWater.Cistern, new TileCoord(x, y))).Accepted, "cistern");
                        sim.Tick();
                        cistern = w.Buildings.At(x, y);
                    }
            Assert.That(cistern != null, "room for a cistern");
            sim.RunDays(12);
            Assert.Equal(WaterSupply.CisternCapacity, w.Water.Stored(cistern), "full after ten days of flow");

            // The besiegers take the aqueduct's head: the channel below runs on its cistern.
            w.Control.Set(at.X + 4, at.Y, true);
            sim.Tick();
            Assert.That(!w.Water.OnFlowingChannel(fountain), "cut off from the spring");
            Assert.That(w.Water.Supplies(fountain) && w.Water.OnCisterns == 1, "still running, on the cistern");
            int people = w.Buildings.All.Where(b => b.Type.IsHousing).Sum(b => b.Residents);
            Assert.That(people > 0, "people drink");
            int before = w.Water.Stored(cistern);
            sim.Tick();
            Assert.That(w.Water.Stored(cistern) < before, "the cistern drains");
            Assert.That(w.Water.DaysLeft > 0 && w.Water.DaysLeft < 99, "days left: " + w.Water.DaysLeft);
            sim.RunDays(WaterSupply.CisternCapacity / System.Math.Max(1, people / 2) + 5);
            Assert.Equal(0, w.Water.Stored(cistern), "dry at last");
            Assert.That(!w.Water.Supplies(fountain), "the fountain stops");

            // Ground retaken: water flows and the cistern fills again.
            w.Control.Set(at.X + 4, at.Y, false);
            sim.RunDays(2);
            Assert.That(w.Water.Supplies(fountain) && w.Water.Stored(cistern) > 0, "flowing again");
        }

        [Test]
        public static void UnderSiegeHomesWithoutWaterLosePeopleToThirst()
        {
            var sim = NewGame();
            var w = sim.World;
            var (at, spring, fountain) = WateredStreet(sim, 8);
            sim.RunDays(60);
            int before = w.Population.Total;
            Assert.That(before > 0, "people live here");
            Assert.That(sim.Submit(new StartSiegeCommand()).Accepted, "siege");
            sim.Tick();
            Assert.That(w.Population.Trapped, "shut in");
            w.Control.Set(at.X + 4, at.Y, true);   // they cut the aqueduct; there is no cistern
            for (int d = 0; d < 10 && w.Battle == null; d++) sim.Tick();
            Assert.That(w.Population.ThirstThisMonth + w.Population.ThirstLastMonth > 0, "people died of thirst");
            Assert.That(w.Population.Total < before, $"fewer people: {w.Population.Total} of {before}");
            var advice = MarbleIron.Sim.Guide.Advisor.For(w, 5);
            Assert.That(advice.Any(a => a.Text.Contains("thirst") && a.Urgent), "the advisor says so: " + string.Join(" | ", advice));
        }

        [Test]
        public static void WithoutASiegeNobodyDiesOfThirst()
        {
            var sim = NewGame();
            var w = sim.World;
            var (at, spring, fountain) = WateredStreet(sim, 8);
            sim.RunDays(60);
            w.Control.Set(at.X + 4, at.Y, true);
            sim.RunDays(20);
            Assert.Equal(0, w.Population.DiedTotal, "people leave a dry town; they don't die in it");
        }

        [Test]
        public static void FieldsOnLostGroundGiveNothingAndAqueductsIrrigate()
        {
            var sim = NewGame();
            var w = sim.World;
            var at = HousingTests.FlatSquare(w, 18);
            var farm = new TileCoord(at.X + 8, at.Y + 8);
            Assert.That(sim.Submit(new BuildRoadCommand(RoadMap.Path(new TileCoord(at.X, at.Y + 7), new TileCoord(at.X + 17, at.Y + 7)))).Accepted, "road");
            Assert.That(sim.Submit(new PlaceBuildingCommand("agr_2x2_Farmhouse", farm)).Accepted, "farmhouse");
            sim.Tick();
            Assert.That(sim.Submit(new ZoneCommand(new TileCoord(farm.X - 6, farm.Y), new TileCoord(farm.X + 6, farm.Y + 7), ZoneKind.Farmland)).Accepted, "fields");
            sim.RunDays(40);
            var fields = w.Buildings.All.Where(b => Farmland.IsField(b.Type)).ToList();
            Assert.That(fields.Count > 5, "fields grew: " + fields.Count);
            sim.Tick();
            int dry = w.Food.FieldForecastYear;
            Assert.That(dry > 0, "a harvest is expected");

            // An aqueduct along the road irrigates the fields beside it.
            Assert.That(sim.Submit(new BuildAqueductCommand(RoadMap.Path(new TileCoord(at.X, at.Y + 7), new TileCoord(at.X + 17, at.Y + 7)))).Accepted, "aqueduct");
            sim.Tick();
            w.BuildingTypes.TryGet(TestWater.Spring, out var st);
            Building spring = null;
            for (int x = at.X; x < at.X + 16 && spring == null; x++)
                if (w.Buildings.CanPlace(st, x, at.Y + 5).Accepted) spring = w.Buildings.Add(st, x, at.Y + 5, 0);
            Assert.That(spring != null && w.Water.SpringWorks(spring), "spring house on the road and aqueduct");
            sim.Tick();
            Assert.That(fields.Any(f => w.Water.Irrigated(f.Origin.X, f.Origin.Y)), "fields by the aqueduct are irrigated");
            int wet = w.Food.FieldForecastYear;
            Assert.That(wet > dry, $"irrigation raises the harvest: {dry} → {wet}");

            // The enemy takes the fields: they give nothing until retaken.
            foreach (var f in fields) w.Control.Set(f.Origin.X, f.Origin.Y, true);
            sim.Tick();
            Assert.Equal(0, w.Food.FieldForecastYear, "lost fields give no harvest");
            foreach (var f in fields) w.Control.Set(f.Origin.X, f.Origin.Y, false);
            sim.Tick();
            Assert.Equal(wet, w.Food.FieldForecastYear, "retaken");
        }

        [Test]
        public static void WaterIsDeterministic()
        {
            string Run()
            {
                var sim = NewGame(7);
                var w = sim.World;
                var (at, _, _) = WateredStreet(sim, 6);
                sim.RunDays(40);
                w.Control.Set(at.X + 4, at.Y, true);
                sim.RunDays(20);
                return string.Join(";", w.Buildings.All.Where(b => b.Type.IsHousing).Select(b => $"{b.Id}:{b.Residents}:{b.Covered}")) + "|" + w.Water.Revision;
            }
            Assert.Equal(Run(), Run(), "replay");
        }
    }
}
