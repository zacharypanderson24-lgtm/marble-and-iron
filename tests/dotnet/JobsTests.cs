using System.Linq;
using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Military;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Tests
{
    /// <summary>D53: workplaces need people; classes fill their own trades; output follows staffing; soldiers leave their jobs.</summary>
    public static class JobsTests
    {
        private const string Quarry = "ind_3x3_Quarry", Yard = "ind_3x3_Lumberyard", Bloomery = "ind_2x2_Bloomery",
            Farmhouse = "agr_2x2_Farmhouse", Temple = "civ_2x2_Temple", Caravanserai = "com_3x3_Caravanserai";

        private static Simulation NewGame(int common = 0, int working = 0, int merchants = 0)
        {
            var world = WorldFactory.Create(42);
            var t = world.BuildingTypes;
            t.Register(new BuildingType(Quarry, 3, "industrial"));
            t.Register(new BuildingType(Yard, 3, "industrial"));
            t.Register(new BuildingType(Bloomery, 2, "industrial"));
            t.Register(new BuildingType(Farmhouse, 2, "agriculture"));
            t.Register(new BuildingType(Temple, 2, "civic"));
            t.Register(new BuildingType(Caravanserai, 3, "commerce"));
            t.Register(new BuildingType("ind_2x2_Granary", 2, "industrial"));
            foreach (var stage in new[] { "ploughed", "growing", "ripe" })
                for (int m = 0; m < 16; m++) t.Register(new BuildingType($"agr_field_{stage}_{m:00}", 1, "agriculture"));
            world.Jobs.PeopleOverride = new[] { common, working, merchants, 0 };
            world.Stockpile.RoomFor = null;   // stores never fill here
            return new Simulation(world);
        }

        private static Building Place(Simulation sim, string type)
        {
            var at = WoodTests.Place(sim, type);
            return sim.World.Buildings.At(at.X, at.Y);
        }

        private static void People(Simulation sim, int common, int working = 0, int merchants = 0)
        {
            sim.World.Jobs.PeopleOverride = new[] { common, working, merchants, 0 };
            sim.Tick();
        }

        [Test]
        public static void EachTradeHasItsClass()
        {
            JobSpec Of(string id, int f, string cat) => Jobs.SpecOf(new BuildingType(id, f, cat));
            Assert.Equal(SocialClass.Common, Of(Farmhouse, 2, "agriculture").Class, "farm hands are common people");
            Assert.Equal(WorkSector.Food, Of(Farmhouse, 2, "agriculture").Sector, "farms are food");
            Assert.Equal(SocialClass.Common, Of(Quarry, 3, "industrial").Class, "quarrymen");
            Assert.Equal(SocialClass.Working, Of(Bloomery, 2, "industrial").Class, "smiths are working citizens");
            Assert.Equal(SocialClass.Working, Of(Temple, 2, "civic").Class, "temple staff");
            Assert.Equal(SocialClass.Merchants, Of(Caravanserai, 3, "commerce").Class, "trade is for merchants");
            Assert.That(!Of("ind_2x2_Granary", 2, "industrial").Any, "storage needs nobody");
            Assert.That(!Of(TestWater.Fountain, 1, "civic").Any, "nor does a fountain");
            Assert.That(!Of("res_1x1_L1_A_Hut", 1, "residential").Any, "nor a home");
            Assert.That(!Of("agr_field_ripe_00", 1, "agriculture").Any, "fields are worked from the farmhouse");
        }

        [Test]
        public static void AFarmhouseNeedsMoreHandsForMoreFields()
        {
            var sim = NewGame(common: 300);
            var w = sim.World;
            var farm = Place(sim, Farmhouse);
            Assert.Equal(Jobs.FarmBase, w.Jobs.JobsAt(farm), "no fields yet");
            var o = farm.Origin;
            Assert.That(sim.Submit(new ZoneCommand(new TileCoord(o.X - 6, o.Y - 6), new TileCoord(o.X + 7, o.Y + 7), ZoneKind.Farmland)).Accepted, "farmland");
            sim.RunDays(80);
            int fields = w.Buildings.All.Count(b => Farmland.IsField(b.Type));
            Assert.That(fields > 40, "fields grew: " + fields);
            Assert.Equal(Jobs.FarmBase + (fields + Jobs.FieldsPerWorker - 1) / Jobs.FieldsPerWorker, w.Jobs.JobsAt(farm), "one hand per 8 fields");
            Assert.Equal(100, w.Jobs.Percent(farm), "plenty of people");
            var field = w.Buildings.All.First(b => Farmland.IsField(b.Type));
            Assert.Equal(farm.Id, w.Jobs.FarmOf(field)?.Id ?? 0, "the field is worked from it");
        }

        [Test]
        public static void ShortHandsGoToFoodFirstAndAreSharedEvenly()
        {
            var sim = NewGame();
            var w = sim.World;
            var farm = Place(sim, Farmhouse);
            var q1 = Place(sim, Quarry);
            var q2 = Place(sim, Quarry);
            var yard = Place(sim, Yard);
            People(sim, common: 23);   // 15 of working age
            Assert.Equal(15, w.Jobs.Workers(SocialClass.Common), "two in three work");
            Assert.Equal(2 + 6 + 6 + 5, w.Jobs.JobsFor(SocialClass.Common), "places");
            Assert.Equal(2, w.Jobs.Staffed(farm), "the farm first");
            Assert.Equal(13, w.Jobs.Staffed(q1) + w.Jobs.Staffed(q2) + w.Jobs.Staffed(yard), "the rest in industry");
            Assert.That(w.Jobs.Staffed(q1) >= 4 && w.Jobs.Staffed(q2) >= 4 && w.Jobs.Staffed(yard) >= 3, $"shared: {w.Jobs.Staffed(q1)}/{w.Jobs.Staffed(q2)}/{w.Jobs.Staffed(yard)}");
            Assert.Equal(4, w.Jobs.Vacancies, "four places empty");
            Assert.Equal(0, w.Jobs.Idle(SocialClass.Common), "nobody idle");
        }

        [Test]
        public static void HighPriorityFillsFirstAndClosedFreesItsPeople()
        {
            var sim = NewGame();
            var w = sim.World;
            var q1 = Place(sim, Quarry);
            var q2 = Place(sim, Quarry);
            People(sim, common: 9);   // 6 workers
            Assert.Equal(3, w.Jobs.Staffed(q1), "evenly");
            Assert.Equal(3, w.Jobs.Staffed(q2), "evenly");
            Assert.That(sim.Submit(new SetWorkPriorityCommand(q2.Id, WorkPriority.High)).Accepted, "high");
            sim.Tick();
            Assert.Equal(6, w.Jobs.Staffed(q2), "high priority filled first");
            Assert.Equal(0, w.Jobs.Staffed(q1), "the other waits");
            Assert.That(sim.Submit(new SetWorkPriorityCommand(q2.Id, WorkPriority.Closed)).Accepted, "closed");
            sim.Tick();
            Assert.Equal(0, w.Jobs.Staffed(q2), "closed");
            Assert.Equal(6, w.Jobs.Staffed(q1), "its people went to the other");
            Assert.Equal(WorkPriority.Closed, w.Jobs.PriorityOf(q2), "remembered");
            Assert.That(!sim.Submit(new SetWorkPriorityCommand(99999, WorkPriority.High)).Accepted, "no such building");
        }

        [Test]
        public static void ClassesTakeTheJobsBelowThemButNotAbove()
        {
            var sim = NewGame();
            var w = sim.World;
            var bloom = Place(sim, Bloomery);
            var q = Place(sim, Quarry);
            People(sim, common: 0, working: 30);   // 20 craftsmen
            Assert.Equal(6, w.Jobs.Staffed(bloom), "smiths at the bloomery");
            Assert.Equal(6, w.Jobs.Staffed(q), "spare craftsmen dig");
            Assert.Equal(8, w.Jobs.Idle(SocialClass.Working), "and the rest are idle");
            People(sim, common: 30, working: 0);
            Assert.Equal(0, w.Jobs.Staffed(bloom), "labourers can't run a bloomery");
            Assert.Equal(6, w.Jobs.Staffed(q), "but they dig");
            Assert.Equal(14, w.Jobs.Idle(SocialClass.Common), "idle labourers");
        }

        [Test]
        public static void OutputFollowsTheStaff()
        {
            var sim = NewGame();
            var w = sim.World;
            var bloom = Place(sim, Bloomery);
            w.Stockpile.Add(ResourceKind.Iron, 5000);
            People(sim, common: 0, working: 6);   // 4 of the 6 places
            Assert.Equal(66, w.Jobs.Percent(bloom), "two thirds staffed");
            int before = w.Stockpile.Amount(ResourceKind.IronMetal), start = w.Date.Day;
            sim.RunDays(90);
            int expected = 0;
            for (int d = start; d < start + 90; d++) if (Jobs.Pulse(bloom.Id, d, 66)) expected += 2;
            Assert.Equal(expected, w.Stockpile.Amount(ResourceKind.IronMetal) - before, "two iron on each working day");
            Assert.That(expected < 2 * 90 && expected > 90, "about two thirds of full output: " + expected);
            People(sim, common: 0, working: 0);
            before = w.Stockpile.Amount(ResourceKind.IronMetal);
            sim.RunDays(30);
            Assert.Equal(before, w.Stockpile.Amount(ResourceKind.IronMetal), "nobody, nothing made");
        }

        [Test]
        public static void AHalfStaffedFarmBringsInHalfTheHarvest()
        {
            var sim = NewGame(common: 300);
            var w = sim.World;
            var farm = Place(sim, Farmhouse);
            var o = farm.Origin;
            sim.Submit(new ZoneCommand(new TileCoord(o.X - 6, o.Y - 6), new TileCoord(o.X + 7, o.Y + 7), ZoneKind.Farmland));
            sim.RunDays(80);
            int full = w.Food.ForecastYear;
            Assert.That(full > 0, "a harvest to come");
            int jobs = w.Jobs.JobsAt(farm);
            People(sim, common: (jobs / 2) * 3 / 2 + 1);
            int pct = w.Jobs.Percent(farm);
            Assert.That(pct >= 40 && pct <= 60, "about half staffed: " + pct);
            sim.Tick();
            Assert.That(w.Food.ForecastYear <= full * (pct + 2) / 100 && w.Food.ForecastYear >= full * (pct - 2) / 100, $"harvest forecast {w.Food.ForecastYear} of {full} at {pct}%");
        }

        [Test]
        public static void ATempleWithoutPriestsReachesNobodyAndShortStaffShrinksItsReach()
        {
            var sim = NewGame();
            var w = sim.World;
            var temple = Place(sim, Temple);
            Assert.That(!w.Services.IsWorking(temple), "no staff, no temple");
            People(sim, common: 0, working: 3);   // 2 of 3
            Assert.That(w.Services.IsWorking(temple), "now it works");
            Assert.That(w.Services.ReachOf(temple) < Services.Temple.Reach, "a shorter reach: " + w.Services.ReachOf(temple));
            People(sim, common: 0, working: 6);
            Assert.Equal(Services.Temple.Reach, w.Services.ReachOf(temple), "full reach when fully staffed");
        }

        [Test]
        public static void SoldiersLeaveTheirJobsCommonPeopleFirst()
        {
            var sim = NewGame();
            var w = sim.World;
            var q = Place(sim, Quarry);
            var bloom = Place(sim, Bloomery);
            w.Army.PeopleOverride = 50;   // at most 10 can serve
            People(sim, common: 15, working: 9);   // 10 labourers, 6 craftsmen
            Assert.Equal(6, w.Jobs.Staffed(q), "quarry full");
            Assert.Equal(6, w.Jobs.Staffed(bloom), "bloomery full");
            Assert.That(sim.Submit(new RaiseFormationCommand(UnitKind.Militia)).Accepted, "militia");
            sim.RunDays(12);   // two recruits a day
            Assert.Equal(10, w.Army.Soldiers, "men under arms");
            Assert.Equal(10, w.Jobs.SoldiersFrom(SocialClass.Common), "taken from the common people first");
            Assert.Equal(0, w.Jobs.Staffed(q), "the quarry lost its hands");
            Assert.Equal(6, w.Jobs.Staffed(bloom), "the craftsmen are still at work");
            sim.Submit(new DisbandFormationCommand(w.Army.Formations[0].Id));
            sim.RunDays(2);
            Assert.Equal(100, w.Jobs.Percent(q), "back at work");
        }

        [Test]
        public static void PopulationGrowsToFillTheJobs()
        {
            var sim = HousingTests.NewGame(demand: false);
            var w = sim.World;
            var p = w.Population;
            sim.Tick();
            Assert.Equal(Population.BaseCommon, p.Target(SocialClass.Common), "no work: only the founding families");
            w.BuildingTypes.Register(new BuildingType(Quarry, 3, "industrial"));
            Place(sim, Quarry);
            Place(sim, Quarry);
            sim.Tick();
            Assert.Equal(12, p.CommonJobs, "two quarries");
            Assert.Equal(Population.BaseCommon + 12 * 3 / 2, p.Target(SocialClass.Common), "three people come for every two places");
        }

        [Test]
        public static void AFirstTownRaisesEightMilitiaAndKeepsItsFarmWorking()
        {
            // The tutorial's town (D46): a street of common homes with a fountain, a farmhouse with its fields.
            var sim = HousingTests.NewGame(demand: false);
            var w = sim.World;
            w.BuildingTypes.Register(new BuildingType(Farmhouse, 2, "agriculture"));
            TestWater.Register(w);
            foreach (var stage in new[] { "ploughed", "growing", "ripe" })
                for (int m = 0; m < 16; m++) w.BuildingTypes.Register(new BuildingType($"agr_field_{stage}_{m:00}", 1, "agriculture"));
            var at = HousingTests.FlatSquare(w, 12);
            HousingTests.Street(sim, at, 12, ZoneKind.LowDensityHousing, 1);
            sim.Tick();
            TestWater.Aqueduct(sim, at, 12);
            w.BuildingTypes.TryGet(TestWater.Fountain, out var fountain);
            bool placed = false;
            for (int y = at.Y; y < at.Y + 12 && !placed; y++)
                foreach (int x in new[] { at.X + 3, at.X + 5 })
                    if (!placed && PlaceBuildingCommand.Check(w, fountain, x, y).Accepted) placed = sim.Submit(new PlaceBuildingCommand(TestWater.Fountain, new TileCoord(x, y))).Accepted;
            Assert.That(placed, "fountain");
            var f = HousingTests.FlatSquare(w, 18);
            var o = new TileCoord(f.X + 8, f.Y + 8);
            sim.Submit(new BuildRoadCommand(RoadMap.Path(new TileCoord(f.X, f.Y + 7), new TileCoord(f.X + 17, f.Y + 7))));
            Assert.That(sim.Submit(new PlaceBuildingCommand(Farmhouse, o)).Accepted, "farmhouse");
            sim.Tick();
            Assert.That(sim.Submit(new ZoneCommand(new TileCoord(o.X - 6, o.Y - 6), new TileCoord(o.X + 6, o.Y + 6), ZoneKind.Farmland)).Accepted, "fields");
            sim.RunDays(150);
            var farm = w.Buildings.At(o.X, o.Y);
            Assert.That(w.Population.Total >= 50, "a town of about 60: " + w.Population.Total);
            Assert.That(w.Jobs.JobsAt(farm) >= 15, "the farm works its fields: " + w.Jobs.JobsAt(farm));
            Assert.Equal(100, w.Jobs.Percent(farm), "fully staffed");
            w.Stockpile.Add(ResourceKind.GoldMetal, 500);
            Assert.That(sim.Submit(new RaiseFormationCommand(UnitKind.Militia)).Accepted, "militia");
            for (int d = 0; d < 60 && w.Army.Soldiers < 8; d++) sim.Tick();
            Assert.That(w.Army.Soldiers >= 8, $"8 militia from {w.Population.Total} people: {w.Army.Soldiers}");
            sim.RunDays(30);
            Assert.Equal(100, w.Jobs.Percent(farm), $"the farm keeps its hands: {w.Jobs.Staffed(farm)} of {w.Jobs.JobsAt(farm)}, {w.Population.Total} people, {w.Army.Soldiers} soldiers");
        }

        [Test]
        public static void ThePanelAndTheAdvisorSayWhoIsShort()
        {
            var sim = HousingTests.NewGame();
            var w = sim.World;
            w.BuildingTypes.Register(new BuildingType(Bloomery, 2, "industrial"));
            w.BuildingTypes.Register(new BuildingType(Quarry, 3, "industrial"));
            var at = HousingTests.FlatSquare(w, 9);
            HousingTests.Street(sim, at, 9, ZoneKind.LowDensityHousing, 1);
            sim.RunDays(40);
            Assert.That(w.Population.Total > 20, "common people: " + w.Population.Total);
            var bloom = Place(sim, Bloomery);
            var q = Place(sim, Quarry);
            sim.Tick();
            var lines = BuildingInfo.Status(w, bloom);
            Assert.That(lines.Any(l => l.StartsWith("!No workers: needs 6 craftsmen. Zone level 2 homes")), "bloomery: " + string.Join(" | ", lines));
            lines = BuildingInfo.Status(w, q);
            Assert.That(lines.Contains("Workers: 6 of 6 labourers"), "quarry: " + string.Join(" | ", lines));
            var advice = MarbleIron.Sim.Guide.Advisor.For(w, 10);
            Assert.That(advice.Any(a => a.Text == "A workplace is short of 6 craftsmen: zone level 2 homes" && a.BuildGroup == "Housing"), "advice: " + string.Join(" | ", advice));
            sim.Submit(new SetWorkPriorityCommand(q.Id, WorkPriority.Closed));
            sim.Tick();
            Assert.That(BuildingInfo.Status(w, q).Contains("!Closed: its people work elsewhere"), "closed");
        }
    }
}
