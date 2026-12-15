using System.Linq;
using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Guide;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Tests
{
    /// <summary>UX pass: the advisor says what holds the town back and which button fixes it.</summary>
    public static class AdvisorTests
    {
        /// <summary>The Build window's groups the advice may open (BuildTool.Groups' labels).</summary>
        public static readonly string[] BuildGroups = { "Roads", "Housing", "Farms & food", "Industry", "Workshops", "Storage", "Town services", "Defence", "Walls", "Trade" };

        private static void Check(Advice a)
        {
            Assert.That(a.Window != null, a.Text + ": opens a window");
            Assert.That(a.Window != "Build" || BuildGroups.Contains(a.BuildGroup), a.Text + ": real build group " + a.BuildGroup);
        }

        [Test]
        public static void EmptyLandStartsWithARoadThenHomes()
        {
            var sim = HousingTests.NewGame(demand: false);
            var w = sim.World;
            var first = Advisor.For(w);
            Assert.Equal(1, first.Count, "one thing to do on empty land");
            Assert.Equal("Roads", first[0].BuildGroup, "a road first");
            var at = HousingTests.FlatSquare(w, 9);
            sim.Submit(new BuildRoadCommand(RoadMap.Path(at, new TileCoord(at.X, at.Y + 8))));
            sim.Tick();
            Assert.Equal("Housing", Advisor.For(w)[0].BuildGroup, "then homes");
        }

        [Test]
        public static void HomesWithoutWaterAskForAFountainAndCutOffBuildingsForARoad()
        {
            var sim = HousingTests.NewGame();
            var w = sim.World;
            w.BuildingTypes.Register(new BuildingType("civ_2x2_Temple", 2, "civic"));
            var at = HousingTests.FlatSquare(w, 9);
            HousingTests.Street(sim, at, 9, ZoneKind.LowDensityHousing, 1);
            sim.RunDays(30);
            var advice = Advisor.For(w, 10);
            foreach (var a in advice) Check(a);
            Assert.That(advice.Any(a => a.Text.Contains("lack water") && a.BuildGroup == "Town services"), "asks for water: " + string.Join(" | ", advice));
            // A temple placed by a road, then cut off.
            var t = HousingTests.FlatSquare(w, 4);
            var o = new TileCoord(t.X + 1, t.Y + 1);
            TestRoads.Beside(sim, o, 2);
            Assert.That(sim.Submit(new PlaceBuildingCommand("civ_2x2_Temple", o)).Accepted, "temple");
            sim.Tick();
            TestRoads.Cut(sim, o, 2);
            var urgent = Advisor.For(w, 10).FirstOrDefault(a => a.Urgent && a.BuildGroup == "Roads");
            Assert.That(urgent != null && urgent.Text.StartsWith("A building has no road"), "says a building has no road");
        }

        [Test]
        public static void AdviceIsShortAndSaysWhatToDo()
        {
            var sim = HousingTests.NewGame();
            var w = sim.World;
            var at = HousingTests.FlatSquare(w, 9);
            HousingTests.Street(sim, at, 9, ZoneKind.LowDensityHousing, 2);
            sim.RunDays(60);
            foreach (var a in Advisor.For(w, 20))
            {
                Check(a);
                Assert.That(a.Text.Length <= 110, "fits one line on a phone: " + a.Text);
                Assert.That(a.Text.Contains(":"), "says what to do: " + a.Text);
            }
        }
    }
}
