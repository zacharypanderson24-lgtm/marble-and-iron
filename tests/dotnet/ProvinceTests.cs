using System.Linq;
using MarbleIron.Sim;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Geography;
using MarbleIron.Sim.People;

namespace MarbleIron.Tests
{
    /// <summary>D52: conquered and founded settlements as provinces with orders, contentment, governors' loyalty and revolts.</summary>
    public static class ProvinceTests
    {
        /// <summary>A world with a free village of 400 people with no tributaries, made yours by conquest.</summary>
        private static (Simulation sim, MapSettlement village) Conquered(ulong seed = 5)
        {
            var world = WorldFactory.Create(seed);
            var p = world.Politics;
            var village = p.Settlements.First(s => s.IsIndependent && !s.IsPlayerHome && s.Kind == SettlementKind.Village && !p.TributariesOf(s).Any());
            village.Size = 400;
            int before = village.OverlordId;
            p.Subjugate(village, p.PlayerHome);
            world.Provinces.Annexed(village, before);
            return (new Simulation(world), village);
        }

        private static Character Governor(Simulation sim, MapSettlement s, Temperament t, int loyalty)
        {
            var c = sim.World.Court.Living.First(x => x.Post.IsNone);
            c.Temperament = t;
            c.Loyalty = loyalty;
            Assert.That(sim.Submit(new AppointCommand(c.Id, Post.Governor(s.Id))).Accepted, "appoint");
            sim.Tick();
            return c;
        }

        private static void Order(Simulation sim, MapSettlement s, ProvinceOrder o)
        {
            var r = sim.Submit(new SetProvinceOrderCommand(s.Id, o));
            Assert.That(r.Accepted, "order: " + r.Reason);
            sim.Tick();
        }

        /// <summary>Tribute paid at the next month's end.</summary>
        private static int NextTribute(Simulation sim, MapSettlement s)
        {
            sim.RunDays(30);
            return s.TributePaid;
        }

        [Test]
        public static void AConquestStartsResentfulAndToldToKeepThePeace()
        {
            var world = WorldFactory.Create(5);
            var p = world.Politics;
            var home = p.PlayerHome;
            var village = p.Settlements.Where(s => s.IsIndependent && !s.IsPlayerHome && s.Kind == SettlementKind.Village && !p.TributariesOf(s).Any())
                .OrderBy(s => WorldPolitics.Distance2(s, home.Cell.X, home.Cell.Y)).First();
            village.Size = 30;
            var ally = p.Settlements.First(s => s.IsIndependent && !s.IsPlayerHome && s != village && s.Kind == SettlementKind.Village && !p.TributariesOf(s).Any());
            ally.Size = 2000;
            p.Subjugate(ally, p.PlayerHome);   // so the levy is more than nothing
            world.Stockpile.Add(ResourceKind.Wheat, 500);
            var sim = new Simulation(world);
            var r = sim.Submit(new ConquerSettlementCommand(village.Id));
            Assert.That(r.Accepted, "conquer: " + r.Reason);
            sim.Tick();
            var prov = world.Provinces.Of(village.Id);
            Assert.That(prov != null && prov.Conquered, "a conquered province");
            Assert.Equal(ProvinceOrder.Peace, prov.Order, "keep the peace");
            Assert.Equal(Provinces.ConqueredContentment, prov.Contentment, "resentful");
            Assert.Equal(-1, prov.PreviousOverlordId, "it was free");
            Assert.That(world.Provinces.News.Count > 0, "news of it");
            Assert.That(world.Provinces.Of(p.PlayerHomeId) == null, "home is no province");
        }

        [Test]
        public static void AFoundedVillageIsContentAndToldToGrow()
        {
            var world = WorldFactory.Create(5);
            var p = world.Politics;
            world.Stockpile.Add(ResourceKind.Wheat, 1000);
            world.Stockpile.Add(ResourceKind.Stone, 200);
            var sim = new Simulation(world);
            var home = p.PlayerHome.Cell;
            bool done = false;
            for (int r = 3; r < 12 && !done; r++)
                for (int dx = -r; dx <= r && !done; dx++)
                {
                    var cmd = new FoundSettlementCommand(home.X + dx, home.Y + r);
                    if (sim.Submit(cmd).Accepted) done = true;
                }
            Assert.That(done, "found a village");
            sim.Tick();
            var s = p.Settlements[p.Settlements.Count - 1];
            var prov = world.Provinces.Of(s.Id);
            Assert.Equal(ProvinceOrder.Growth, prov.Order, "grow");
            Assert.Equal(Provinces.FoundedContentment, prov.Contentment, "content");
            Assert.That(!prov.Conquered, "founded");
        }

        [Test]
        public static void OrdersSetTheTributeAndAGreedyGovernorSkims()
        {
            var (sim, v) = Conquered();
            Assert.Equal(40 * 75 / 100, NextTribute(sim, v), "keep the peace: 75%");
            Order(sim, v, ProvinceOrder.Tribute);
            Assert.Equal(60, NextTribute(sim, v), "squeeze: 150%");
            Order(sim, v, ProvinceOrder.Growth);
            Assert.Equal(20, NextTribute(sim, v), "grow: 50%");
            Order(sim, v, ProvinceOrder.Tribute);
            var gov = Governor(sim, v, Temperament.Greedy, 90);
            sim.World.Court.SetSkill(gov.Id, Skill.Administration, 0);
            int t = NextTribute(sim, v);
            Assert.Equal(60 - 60 * Provinces.GreedySkimPercent / 100, t, "a greedy governor keeps a fifth");
            Assert.Equal(12, sim.World.Provinces.Of(v.Id).Skimmed, "and it shows");
        }

        [Test]
        public static void ContentmentRisesWithPeaceAndFallsWhenSqueezed()
        {
            var (sim, v) = Conquered();
            var prov = sim.World.Provinces.Of(v.Id);
            sim.RunDays(90);
            Assert.That(prov.Contentment > Provinces.ConqueredContentment, "settling: " + prov.Contentment);
            int settled = prov.Contentment;
            Order(sim, v, ProvinceOrder.Tribute);
            sim.RunDays(90);
            Assert.That(prov.Contentment < settled, $"squeezed: {settled} -> {prov.Contentment}");
            Assert.That(prov.ContentmentChange < 0, "falling");
        }

        [Test]
        public static void ASteadfastGovernorNeverRisesButAnAmbitiousOneDoes()
        {
            var (sim, v) = Conquered();
            var w = sim.World;
            var prov = w.Provinces.Of(v.Id);
            var loyal = Governor(sim, v, Temperament.Steadfast, 0);
            Order(sim, v, ProvinceOrder.Tribute);
            Assert.Equal(0, w.Provinces.GovernorRevoltChance(prov), "the steadfast never rise");
            prov.Contentment = 60;
            sim.RunDays(360 * 2);
            Assert.That(w.Politics.InPlayerRealm(v), "still yours");
            Assert.That(loyal.Loyalty > 0, "warming to you: " + loyal.Loyalty);

            Assert.That(sim.Submit(new DismissCommand(loyal.Id)).Accepted, "dismiss");
            sim.Tick();
            var rebel = Governor(sim, v, Temperament.Ambitious, 0);
            prov.Contentment = 60;
            Assert.That(w.Provinces.GovernorRevoltChance(prov) >= 90, "an ambitious governor at 0 loyalty is all but certain to rise");
            sim.RunDays(360);
            Assert.That(!w.Politics.InPlayerRealm(v), "he took the town");
            Assert.That(v.IsIndependent, "free of you");
            Assert.Equal(v.Id, rebel.RebelOf, "he rules it");
            Assert.Equal(Personality.Conqueror, v.Personality, "and it acts as he would: a conqueror (D51)");
            Assert.That(!w.Court.Living.Contains(rebel) && w.Court.Rebels.Contains(rebel), "he left your court");
            Assert.That(rebel.Post.IsNone, "no post");
            Assert.That(!sim.Submit(new AppointCommand(rebel.Id, Post.Council(Seat.Steward))).Accepted, "a rebel can't be appointed");
            Assert.That(w.Provinces.News.Any(n => n.Contains("risen")), "news of it");
        }

        [Test]
        public static void LoyaltyFollowsTemperamentAndOrders()
        {
            var (sim, v) = Conquered();
            var w = sim.World;
            var prov = w.Provinces.Of(v.Id);
            var gov = Governor(sim, v, Temperament.Cautious, 50);
            Assert.That(w.Provinces.LoyaltyOutlook(prov) > 0, "the cautious like keeping the peace");
            Order(sim, v, ProvinceOrder.Levy);
            Assert.That(w.Provinces.LoyaltyOutlook(prov) < 0, "and dislike raising troops");
            var why = new System.Collections.Generic.List<string>();
            w.Provinces.LoyaltyOutlook(prov, why);
            Assert.That(why.Any(x => x.Contains("dislikes")), "says why");

            // A proud governor resents new orders.
            Assert.That(sim.Submit(new DismissCommand(gov.Id)).Accepted, "dismiss");
            sim.Tick();
            var proud = Governor(sim, v, Temperament.Proud, 50);
            Order(sim, v, ProvinceOrder.Growth);
            Assert.Equal(50 - Provinces.ProudOrderChange, proud.Loyalty, "overruled");
        }

        [Test]
        public static void AGiftOfGoldBuysLoyaltyAndMoreFromTheGreedy()
        {
            var (sim, v) = Conquered();
            var w = sim.World;
            Assert.That(!sim.Submit(new GiftGovernorCommand(v.Id)).Accepted, "no governor to give to");
            var gov = Governor(sim, v, Temperament.Greedy, 30);
            w.Stockpile.Add(ResourceKind.GoldMetal, 200);
            int gold = w.Stockpile.Amount(ResourceKind.GoldMetal);
            Assert.That(sim.Submit(new GiftGovernorCommand(v.Id)).Accepted, "gift");
            sim.Tick();
            Assert.Equal(30 + Provinces.GreedyGiftLoyalty, gov.Loyalty, "the greedy love gold");
            Assert.Equal(gold - Provinces.GiftGold, w.Stockpile.Amount(ResourceKind.GoldMetal), "paid");
        }

        [Test]
        public static void BuildingWallsRaisesItsDefence()
        {
            var (sim, v) = Conquered();
            Order(sim, v, ProvinceOrder.Fortify);
            sim.RunDays(30 * 9 + 5);
            Assert.Equal(3, v.Fortification, "a level every three months");
            Assert.Equal(v.Size / 8 + 3 * MapSettlement.FortificationDefence, v.Defence, "stronger");
            sim.RunDays(30 * 12);
            Assert.Equal(Provinces.MaxFortification, v.Fortification, "up to the most");
        }

        [Test]
        public static void RaisingTroopsLetsItsMenServeInYourFormations()
        {
            var (sim, v) = Conquered();
            var army = sim.World.Army;
            int max = army.MaxSoldiers, training = army.TrainingPerDay;
            Order(sim, v, ProvinceOrder.Levy);
            Assert.Equal(max + v.Size / Provinces.LevyShare, army.MaxSoldiers, "one in twenty may serve");
            Assert.Equal(training + 1, army.TrainingPerDay, "and a training place");
        }

        [Test]
        public static void TemperamentsAreFixedBySeedAndAllAppear()
        {
            string Sig(ulong seed) => string.Join(",", WorldFactory.Create(seed).Court.All.Select(c => c.Temperament + ":" + c.Loyalty));
            Assert.Equal(Sig(11), Sig(11), "same seed, same temperaments");
            var seen = Enumerable.Range(1, 12).SelectMany(s => WorldFactory.Create((ulong)s).Court.All.Select(c => c.Temperament)).Distinct().Count();
            Assert.Equal(Temperaments.All.Length, seen, "every temperament turns up");
        }
    }
}
