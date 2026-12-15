using System.Linq;
using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Tests
{
    /// <summary>D29: lumberyards fell trees into lumber; sawmills turn lumber into planks.</summary>
    public static class WoodTests
    {
        private const string Yard = "ind_3x3_Lumberyard", Saw = "ind_2x2_Sawmill";

        private static Simulation NewGame(ulong seed = 42)
        {
            var world = WorldFactory.Create(seed);
            world.BuildingTypes.Register(new BuildingType(Yard, 3, "industrial"));
            world.BuildingTypes.Register(new BuildingType(Saw, 2, "industrial"));
            world.Jobs.StaffAll = true;   // these tests are about wood; staffing is tested in JobsTests (D53)
            return new Simulation(world);
        }

        private static int TreesInSquare(World w, int ox, int oy, int f)
        {
            int n = 0;
            for (int y = oy + f / 2 - 8; y < oy + f / 2 + 8; y++)
                for (int x = ox + f / 2 - 8; x < ox + f / 2 + 8; x++)
                    if (w.Terrain.InBounds(x, y)) n += w.Terrain.Trees(x, y);
            return n;
        }

        /// <summary>Places a building with a road along its north side; for a lumberyard, where at least <paramref name="trees"/> trees are in reach.</summary>
        internal static TileCoord Place(Simulation sim, string type, int trees = 0, bool road = true)
        {
            var w = sim.World;
            w.BuildingTypes.TryGet(type, out var t);
            int f = t.Footprint;
            for (int oy = 2; oy < w.Terrain.Height - f - 1; oy++)
                for (int ox = 2; ox < w.Terrain.Width - f - 1; ox++)
                {
                    if (!w.Buildings.CanPlace(t, ox, oy).Accepted) continue;
                    if (trees > 0 && TreesInSquare(w, ox, oy, f) < trees) continue;
                    var path = RoadMap.Path(new TileCoord(ox - 1, oy - 1), new TileCoord(ox + f, oy - 1));
                    if (!new BuildRoadCommand(path).Validate(w).Accepted) continue;
                    Assert.That(sim.Submit(new BuildRoadCommand(path)).Accepted, "road");
                    Assert.That(sim.Submit(new PlaceBuildingCommand(type, new TileCoord(ox, oy))).Accepted, "placed");
                    sim.Tick();
                    if (!road) TestRoads.Cut(sim, new TileCoord(ox, oy), f);   // D48: placed by a road, then cut off
                    return new TileCoord(ox, oy);
                }
            throw new AssertionException("no spot for " + type);
        }

        [Test]
        public static void LumberyardFellsTheNearestTreesIntoLumber()
        {
            var sim = NewGame();
            var w = sim.World;
            var at = Place(sim, Yard, trees: 60);
            var yard = w.Buildings.At(at.X, at.Y);
            Assert.That(w.Forestry.IsWorking(yard), "working with a road");
            int trees = TreesInSquare(w, at.X, at.Y, 3), lumber = w.Stockpile.Amount(ResourceKind.Lumber);
            sim.RunDays(40);
            int felled = trees - TreesInSquare(w, at.X, at.Y, 3);
            int got = w.Stockpile.Amount(ResourceKind.Lumber) - lumber;
            Assert.Equal(40 / Forestry.DaysPerTree * Forestry.LumberPerTree, got, "one tree every " + Forestry.DaysPerTree + " days, " + Forestry.LumberPerTree + " lumber each");
            // A few felled tiles may already have grown a tree back at the month's regrowth.
            Assert.That(felled > 0 && felled <= 40 / Forestry.DaysPerTree, "trees came out of the woods: " + felled);
            Assert.Equal(Forestry.LumberPerTree / Forestry.DaysPerTree, w.Forestry.DailyOutput(yard), "average daily output");
        }

        [Test]
        public static void LumberyardWithoutARoadFellsNothing()
        {
            var sim = NewGame();
            Place(sim, Yard, trees: 20, road: false);
            int before = sim.World.Stockpile.Amount(ResourceKind.Lumber);   // felled on the day it still had its road
            sim.RunDays(30);
            Assert.Equal(before, sim.World.Stockpile.Amount(ResourceKind.Lumber), "no road, no lumber");
        }

        [Test]
        public static void FelledWoodsGrowBackButNoThickerThanBefore()
        {
            var sim = NewGame();
            var w = sim.World;
            var at = Place(sim, Yard, trees: 60);
            int before = TreesInSquare(w, at.X, at.Y, 3);
            sim.RunDays(120);
            int felled = TreesInSquare(w, at.X, at.Y, 3);
            Assert.That(felled < before, "trees felled");
            Assert.That(sim.Submit(new DemolishCommand(at)).Accepted, "demolish the yard");
            sim.RunDays(3 * MarbleIron.Core.GameDate.DaysPerYear);
            int after = TreesInSquare(w, at.X, at.Y, 3);
            Assert.That(after > felled, $"woods grew back: {felled} -> {after}");
            Assert.That(after <= before, $"no thicker than before: {after} <= {before}");
        }

        [Test]
        public static void SawmillTurnsLumberIntoPlanks()
        {
            var sim = NewGame();
            var w = sim.World;
            var at = Place(sim, Saw);
            Assert.Equal(0, w.Stockpile.Amount(ResourceKind.Planks), "nothing to saw yet");
            w.Stockpile.Add(ResourceKind.Lumber, 10);
            sim.Tick();
            Assert.Equal(10 - Workshops.Sawmill.InputPerDay, w.Stockpile.Amount(ResourceKind.Lumber), "a day's lumber used");
            Assert.Equal(Workshops.Sawmill.InputPerDay * Workshops.Sawmill.OutputPerBatch, w.Stockpile.Amount(ResourceKind.Planks), "planks made");
            Assert.Equal(Workshops.Sawmill.InputPerDay, w.Workshops.LastDayInput(ResourceKind.Lumber), "input reported");
            sim.RunDays(5);
            Assert.Equal(0, w.Stockpile.Amount(ResourceKind.Lumber), "runs out of lumber");
            Assert.Equal(10 * Workshops.Sawmill.OutputPerBatch, w.Stockpile.Amount(ResourceKind.Planks), "every log sawn");
        }

        [Test]
        public static void LumberyardFeedsASawmill()
        {
            var sim = NewGame();
            var w = sim.World;
            Place(sim, Yard, trees: 60);
            Place(sim, Saw);
            sim.RunDays(60);
            Assert.That(w.Stockpile.Amount(ResourceKind.Planks) > 0, "planks from felled trees");
            int made = w.Stockpile.Amount(ResourceKind.Planks) / Workshops.Sawmill.OutputPerBatch + w.Stockpile.Amount(ResourceKind.Lumber);
            Assert.Equal(0, made % Forestry.LumberPerTree, "every unit of lumber accounted for");
        }

        [Test]
        public static void SameSeedFellsTheSameTrees()
        {
            ulong Run()
            {
                var sim = NewGame(7);
                Place(sim, Yard, trees: 40);
                sim.RunDays(400);
                return sim.World.Terrain.ComputeHash();
            }
            Assert.Equal(Run(), Run(), "deterministic felling and regrowth");
        }
    }
}
