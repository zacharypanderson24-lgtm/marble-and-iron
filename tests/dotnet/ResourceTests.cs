using System.Linq;
using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Tests
{
    /// <summary>D27: deposits by rarity, mines and quarries digging them, the stockpile.</summary>
    public static class ResourceTests
    {
        private const string Mine = "ind_3x3_MineExterior", Quarry = "ind_3x3_Quarry";

        private static Simulation NewGame(ulong seed = 42)
        {
            var world = WorldFactory.Create(seed);
            world.BuildingTypes.Register(new BuildingType(Mine, 3, "industrial"));
            world.BuildingTypes.Register(new BuildingType(Quarry, 3, "industrial"));
            world.BuildingTypes.Register(new BuildingType("ind_MinePatch_Slope1", 1, "industrial"));
            world.Jobs.StaffAll = true;   // these tests are about digging; staffing is tested in JobsTests (D53)
            return new Simulation(world);
        }

        [Test]
        public static void SameSeedGivesSameDepositsAndTerrainIsUntouched()
        {
            for (ulong seed = 1; seed <= 4; seed++)
                Assert.Equal(WorldFactory.Create(seed).Deposits.ComputeHash(), WorldFactory.Create(seed).Deposits.ComputeHash(), "seed " + seed);
            Assert.That(WorldFactory.Create(1).Deposits.ComputeHash() != WorldFactory.Create(2).Deposits.ComputeHash(), "different seeds differ");
            // Deposits are a separate layer: the terrain's pinned hash still holds.
            Assert.Equal(TerrainTests.PinnedHashSeed42, new World(42, TerrainGenerator.Generate(42)).Terrain.ComputeHash(), "terrain hash");
        }

        /// <summary>Pins deposit generator version 2. After an intentional change, bump DepositGenerator.Version and the hash.</summary>
        [Test]
        public static void DepositOutputIsPinned()
        {
            Assert.Equal(2, DepositGenerator.Version, "deposit generator version");
            Assert.Equal(PinnedDepositHashSeed42, DepositGenerator.Generate(42, TerrainGenerator.Generate(42)).ComputeHash(), "seed 42 deposit hash");
            // A 128-tile map still gets version 1's deposits.
            var small = TerrainGenerator.Generate(42, new TerrainSettings { Size = 128 });
            Assert.Equal(18142531727575841656UL, DepositGenerator.Generate(42, small).ComputeHash(), "seed 42 deposit hash, 128 tiles");
        }

        internal const ulong PinnedDepositHashSeed42 = 2649209164495014922UL; // deposit generator version 2, 512 tiles

        [Test]
        public static void IronIsCommonCopperUncommonGoldRare()
        {
            int iron = 0, copper = 0, gold = 0, goldMaps = 0, maps = 30;
            for (ulong seed = 1; seed <= (ulong)maps; seed++)
            {
                var w = WorldFactory.Create(seed);
                var d = w.Deposits;
                int mountainTiles = 0;
                for (int y = 0; y < d.Height; y++)
                    for (int x = 0; x < d.Width; x++) if (w.Terrain.IsMountain(x, y)) mountainTiles++;
                bool mountains = mountainTiles >= 60;   // small outcrops hide their ore under nearby hills too
                iron += d.TotalUnits(ResourceKind.Iron);
                copper += d.TotalUnits(ResourceKind.Copper);
                int g = d.TotalUnits(ResourceKind.Gold);
                gold += g;
                if (g > 0) goldMaps++;
                Assert.That(d.TotalUnits(ResourceKind.Iron) > 0, $"seed {seed} has iron");
                foreach (var k in ResourceKinds.Quarried)
                    Assert.That(d.TotalUnits(k) > 0, $"seed {seed} has {k}");
                // Quarried kinds never lie on mountains or water; nothing lies on water.
                for (int y = 0; y < d.Height; y++)
                    for (int x = 0; x < d.Width; x++)
                    {
                        var k = d.KindAt(x, y);
                        if (k == ResourceKind.None) continue;
                        Assert.That(!w.Terrain.IsWater(x, y), $"seed {seed} {k} on water at {x},{y}");
                        if (k.IsQuarried()) Assert.That(!w.Terrain.IsMountain(x, y), $"seed {seed} {k} on a mountain at {x},{y}");
                        if (k.IsOre() && mountains) Assert.That(w.Terrain.IsMountain(x, y), $"seed {seed} {k} outside the mountain at {x},{y}");
                    }
            }
            Assert.That(iron > copper * 2, $"iron {iron} common next to copper {copper}");
            Assert.That(copper > gold * 2, $"copper {copper} commoner than gold {gold}");
            Assert.That(goldMaps > 0 && goldMaps < maps, $"gold on some maps but not all: {goldMaps}/{maps}");
        }

        [Test]
        public static void StockpileTakesAllOrNothing()
        {
            var s = new Stockpile();
            s.Add(ResourceKind.Iron, 10);
            Assert.That(!s.TryTake(ResourceKind.Iron, 11), "not enough");
            Assert.Equal(10, s.Amount(ResourceKind.Iron), "unchanged");
            Assert.That(s.TryTake(ResourceKind.Iron, 4), "enough");
            Assert.Equal(6, s.Amount(ResourceKind.Iron), "taken");
            Assert.Equal(2, s.Revision, "two changes");
            Assert.Equal(31, ResourceKinds.All.Count, "kinds (7 dug, 2 wood, 3 metals, 15 food and farm goods, 4 household goods, None left out)");
            Assert.That(ResourceKinds.All.Count == ResourceKinds.All.Distinct().Count(), "no duplicates");
        }

        /// <summary>Finds a spot for a 3×3 site with a road along its north side and at least one tile of the wanted deposit in reach.</summary>
        private static TileCoord PlaceSite(Simulation sim, string type, System.Func<ResourceKind, bool> wanted, bool road = true)
        {
            var w = sim.World;
            for (int oy = 2; oy < w.Terrain.Height - 4; oy++)
                for (int ox = 2; ox < w.Terrain.Width - 4; ox++)
                {
                    w.BuildingTypes.TryGet(type, out var t);
                    if (!w.Buildings.CanPlace(t, ox, oy).Accepted) continue;
                    bool any = false;
                    for (int y = oy + 1 - 8; y < oy + 1 + 8 && !any; y++)
                        for (int x = ox + 1 - 8; x < ox + 1 + 8 && !any; x++)
                            any = wanted(w.Deposits.KindAt(x, y)) && (type == Mine || w.Zones.Zonable(x, y));
                    if (!any) continue;
                    var path = RoadMap.Path(new TileCoord(ox - 1, oy - 1), new TileCoord(ox + 3, oy - 1));
                    if (!new BuildRoadCommand(path).Validate(w).Accepted) continue;
                    Assert.That(sim.Submit(new BuildRoadCommand(path)).Accepted, "road");
                    Assert.That(sim.Submit(new PlaceBuildingCommand(type, new TileCoord(ox, oy))).Accepted, "site placed");
                    sim.Tick();
                    if (!road) TestRoads.Cut(sim, new TileCoord(ox, oy), 3);   // D48: placed by a road, then cut off
                    return new TileCoord(ox, oy);
                }
            throw new AssertionException("no spot for " + type);
        }

        [Test]
        public static void MineWithARoadDigsOreUntilItRunsOut()
        {
            var sim = NewGame();
            var w = sim.World;
            w.Stockpile.RoomFor = null;   // unlimited storage: this test is about digging; StorageTests covers full stores (D38)
            var at = PlaceSite(sim, Mine, k => k.IsOre());
            var mine = w.Buildings.At(at.X, at.Y);
            var output = w.Extraction.SiteOutput(mine);
            Assert.That(output.Count > 0 && output.Keys.All(k => k.IsOre()), "a mine digs only ore");
            int before = output.Keys.Sum(k => w.Deposits.TotalUnits(k)), stored = output.Keys.Sum(k => w.Stockpile.Amount(k));
            sim.RunDays(30);
            int dug = output.Keys.Sum(k => w.Stockpile.Amount(k)) - stored;
            Assert.That(dug > 0, "ore in the stockpile");
            Assert.Equal(before - dug, output.Keys.Sum(k => w.Deposits.TotalUnits(k)), "what was dug left the ground");
            foreach (var k in ResourceKinds.Quarried) Assert.Equal(0, w.Stockpile.Amount(k), "no " + k + " from a mine");
            Assert.That(ResourceKinds.Ores.Any(k => w.Extraction.LastDayOutput(k) > 0), "daily output reported");

            // Dig long enough to empty its square: output stops and the tiles are cleared.
            sim.RunDays(GameDateYears(12));
            Assert.Equal(0, w.Extraction.SiteOutput(mine).Count, "the mine's square is dug out");
        }

        private static int GameDateYears(int years) => years * MarbleIron.Core.GameDate.DaysPerYear;

        [Test]
        public static void MineWithoutARoadDigsNothing()
        {
            var sim = NewGame();
            PlaceSite(sim, Mine, k => k.IsOre(), road: false);
            int before = sim.World.Stockpile.Total(ResourceKinds.Extracted);   // dug on the day it still had its road
            sim.RunDays(30);
            Assert.Equal(before, sim.World.Stockpile.Total(ResourceKinds.Extracted), "no road, no ore");
        }

        [Test]
        public static void QuarryDigsOnlyZonedQuarryGround()
        {
            var sim = NewGame();
            var w = sim.World;
            var at = PlaceSite(sim, Quarry, k => k.IsQuarried());
            var quarry = w.Buildings.At(at.X, at.Y);
            sim.RunDays(10);
            Assert.Equal(0, w.Stockpile.Total(ResourceKinds.Extracted), "nothing zoned, nothing dug");

            Assert.That(sim.Submit(new ZoneCommand(new TileCoord(at.X - 8, at.Y - 8), new TileCoord(at.X + 10, at.Y + 10), ZoneKind.QuarryArea)).Accepted, "zone quarry ground");
            sim.Tick();
            var output = w.Extraction.SiteOutput(quarry);
            Assert.That(output.Count > 0 && output.Keys.All(k => k.IsQuarried()), "a quarry digs only stone, marble, clay and salt");
            sim.RunDays(20);
            foreach (var k in output.Keys) Assert.That(w.Stockpile.Amount(k) > 0, k + " dug");
            foreach (var k in ResourceKinds.Ores) Assert.Equal(0, w.Stockpile.Amount(k), "no " + k + " from a quarry");

            // Every tile it reaches is quarry ground inside its square.
            for (int y = 0; y < w.Terrain.Height; y++)
                for (int x = 0; x < w.Terrain.Width; x++)
                    if (w.Extraction.Reaches(quarry, x, y))
                    {
                        Assert.Equal(ZoneKind.QuarryArea, w.Zones.At(x, y), "zoned");
                        Assert.That(Farmland.InWorkArea(quarry, x, y), "in the square");
                    }
        }

        [Test]
        public static void MinePatchesAreNotMines()
        {
            var w = NewGame().World;
            w.BuildingTypes.TryGet("ind_MinePatch_Slope1", out var patch);
            w.BuildingTypes.TryGet(Mine, out var mine);
            Assert.That(!Extraction.IsMine(patch) && Extraction.IsMine(mine), "only the mine building digs");
        }
    }
}
