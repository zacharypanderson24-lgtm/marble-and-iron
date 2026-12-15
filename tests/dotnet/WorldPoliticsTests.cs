using System.Linq;
using MarbleIron.Sim;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Geography;

namespace MarbleIron.Tests
{
    /// <summary>Settlements, realms, tribute, founding and conquest on the world map (D35).</summary>
    public static class WorldPoliticsTests
    {
        [Test]
        public static void SamesSeedGivesSameSettlements()
        {
            Assert.Equal(WorldFactory.Create(3).Politics.ComputeHash(), WorldFactory.Create(3).Politics.ComputeHash(), "seed 3");
            Assert.That(WorldFactory.Create(3).Politics.ComputeHash() != WorldFactory.Create(4).Politics.ComputeHash(), "seeds differ");
        }

        [Test]
        public static void PoliticsOutputIsPinned()
        {
            Assert.Equal(1, WorldPoliticsGenerator.Version, "generator version");
            var map = WorldMapGenerator.Generate(42, MarbleIron.Sim.Terrain.TerrainLayout.River | MarbleIron.Sim.Terrain.TerrainLayout.Coast);
            Assert.Equal(PinnedHashSeed42, WorldPoliticsGenerator.Generate(42, map).ComputeHash(), "seed 42 politics hash");
        }

        internal const ulong PinnedHashSeed42 = 7989565671237461230UL; // politics generator version 1

        /// <summary>Owner 2026-12-14: the map is filled with many settlements, some ruling others; the player starts free.</summary>
        [Test]
        public static void TheMapIsFullOfSettlementsAndRealms()
        {
            for (ulong seed = 1; seed <= 4; seed++)
            {
                var p = WorldFactory.Create(seed).Politics;
                string at = "seed " + seed;
                Assert.That(p.Settlements.Count >= 150, at + $": {p.Settlements.Count} settlements");
                Assert.That(p.PlayerHome.IsPlayerHome && p.PlayerHome.IsIndependent, at + ": the player starts free");
                Assert.Equal(1, p.Settlements.Count(s => s.IsPlayerHome), at + ": one home");
                var capitals = p.Settlements.Where(s => s.IsIndependent).ToList();
                Assert.That(capitals.Count(c => p.MembersOf(c).Count() >= 10) >= 5, at + ": several big realms");
                Assert.That(p.Settlements.Any(s => !s.IsIndependent && p.TributariesOf(s).Any()), at + ": tributaries with tributaries of their own");
                Assert.That(p.Settlements.Count(s => s.IsIndependent && !p.TributariesOf(s).Any()) >= 5, at + ": some free settlements");
                foreach (var s in p.Settlements)
                {
                    Assert.That(!p.Settlements.Any(o => o != s && o.Cell.Equals(s.Cell)), at + ": one settlement per cell");
                    Assert.That(p.RealmOf(s).IsIndependent, at + ": every chain ends at a capital");
                }
            }
        }

        [Test]
        public static void TributeReachesYourStores()
        {
            var world = WorldFactory.Create(5);
            var p = world.Politics;
            var village = p.Settlements.Where(s => s.IsIndependent && !s.IsPlayerHome && s.Kind == SettlementKind.Village && !p.TributariesOf(s).Any()).First();
            village.Size = 400;
            p.Subjugate(village, p.PlayerHome);
            int before = world.Stockpile.Amount(ResourceKind.Wheat);
            var sim = new Simulation(world);
            sim.RunDays(30);
            Assert.Equal(40 * 75 / 100, village.TributePaid, "a tenth of its people in grain a month, three quarters while it keeps the peace (D52)");
            Assert.That(world.Stockpile.Amount(ResourceKind.Wheat) >= before + 30 - 40, "tribute added to the stockpile (people also eat wheat)");
            Assert.Equal(30, p.PlayerHome.TributeReceived, "received at home");
        }

        [Test]
        public static void FoundingANewSettlement()
        {
            var world = WorldFactory.Create(6);
            var p = world.Politics;
            var home = p.PlayerHome;
            // Find free land a few cells away.
            int fx = -1, fy = -1;
            for (int r = 4; r < 12 && fx < 0; r++)
                for (int dy = -r; dy <= r && fx < 0; dy++)
                    for (int dx = -r; dx <= r && fx < 0; dx++)
                    {
                        int x = home.Cell.X + dx, y = home.Cell.Y + dy;
                        if (world.Map.InBounds(x, y) && !world.Map.IsWater(x, y) && world.Map.Terrain(x, y) != MapTerrain.Mountains && p.Nearest(x, y, WorldPolitics.MinSpacing - 1) == null) { fx = x; fy = y; }
                    }
            var sim = new Simulation(world);
            world.Stockpile.TryTake(ResourceKind.Stone, world.Stockpile.Amount(ResourceKind.Stone));
            Assert.That(!sim.Submit(new FoundSettlementCommand(fx, fy)).Accepted, "needs stone");
            world.Stockpile.Add(ResourceKind.Stone, 100);
            world.Stockpile.Add(ResourceKind.Wheat, 500);
            Assert.That(sim.Submit(new FoundSettlementCommand(fx, fy)).Accepted, "accepted");
            int count = p.Settlements.Count;
            sim.Tick();
            Assert.Equal(count + 1, p.Settlements.Count, "founded");
            var s = p.Settlements[count];
            Assert.Equal(home.Id, s.OverlordId, "pays tribute to your home");
            Assert.That(p.InPlayerRealm(s), "in your realm");
            Assert.That(!sim.Submit(new FoundSettlementCommand(fx, fy)).Accepted, "not on top of another");
            Assert.That(!sim.Submit(new FoundSettlementCommand(home.Cell.X + 200 > world.Map.Width - 1 ? 0 : home.Cell.X + 200, home.Cell.Y)).Accepted, "not too far away");
        }

        [Test]
        public static void ConqueringBringsItsTributariesAlong()
        {
            var world = WorldFactory.Create(7);
            var p = world.Politics;
            var sim = new Simulation(world);
            // A tributary city with tributaries of its own, near enough.
            var city = p.Settlements.Where(s => s.Kind == SettlementKind.City && !s.IsPlayerHome && p.TributariesOf(s).Any())
                .OrderBy(s => WorldPolitics.Distance2(s, p.PlayerHome.Cell.X, p.PlayerHome.Cell.Y)).First();
            world.Stockpile.Add(ResourceKind.Wheat, 1000);
            var r = sim.Submit(new ConquerSettlementCommand(city.Id));
            Assert.That(!r.Accepted, "a small new settlement can't take a city: " + r);
            // Winning (today the levy stand-in, later a siege by the army) subjugates it with everything under it.
            int tributaries = p.TributariesOf(city).Count();
            p.Subjugate(city, p.PlayerHome);
            Assert.That(p.InPlayerRealm(city), "the city is yours");
            Assert.Equal(tributaries, p.TributariesOf(city).Count(), "its tributaries came with it");
            Assert.That(p.TributariesOf(city).All(t => p.InPlayerRealm(t)), "and are in your realm");
        }

        [Test]
        public static void OtherRealmsChangeOverTheYearsButLeaveYouAlone()
        {
            var world = WorldFactory.Create(8);
            var p = world.Politics;
            int count = p.Settlements.Count;
            ulong before = p.ComputeHash();
            world.Rivals.Peaceful = true;   // here: the realms among themselves; rivals marching on you are RivalTests (D51)
            var sim = new Simulation(world);
            sim.RunDays(360 * 10);
            Assert.That(p.Settlements.Count > count, "new villages founded");
            Assert.That(p.ComputeHash() != before, "the map changed");
            Assert.That(p.PlayerHome.IsIndependent, "you are still free");
            Assert.That(p.Settlements.Count(s => s.IsIndependent) >= 15, "not everything was swallowed");
        }
    }
}
