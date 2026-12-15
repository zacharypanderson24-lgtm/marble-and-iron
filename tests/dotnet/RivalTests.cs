using System.Collections.Generic;
using System.Linq;
using MarbleIron.Core;
using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Geography;
using MarbleIron.Sim.Terrain;
using MarbleIron.Sim.Trade;

namespace MarbleIron.Tests
{
    /// <summary>D51: rival realms with personalities that go to war, march on you, sue for peace, trade and ally.</summary>
    public static class RivalTests
    {
        private static Simulation NewGame(ulong seed = 42)
        {
            var world = WorldFactory.Create(seed);
            world.BuildingTypes.Register(new BuildingType(TradeSystem.MarketId, 2, "commerce"));
            world.Army.PeopleOverride = 400;
            world.Stockpile.RoomFor = null;
            world.Jobs.StaffAll = true;   // the market needs staff to open (D53); staffing is tested in JobsTests
            return new Simulation(world);
        }

        /// <summary>The nearest free capital (not the practice town) to your home, made into the given personality.</summary>
        private static MapSettlement Neighbour(World w, Personality p, int people = 30000)
        {
            var pol = w.Politics;
            var home = pol.PlayerHome;
            var cap = pol.Settlements.Where(s => s.IsIndependent && !s.IsPlayerHome && !s.Practice && w.Rivals.InReach(s))
                .OrderBy(s => WorldPolitics.Distance2(s, home.Cell.X, home.Cell.Y)).First();
            pol.SetPersonality(cap, p);
            cap.Size = people;   // a levy of people / 20
            return cap;
        }

        /// <summary>Runs days; any battle that starts is lost at once (the player walks away), so the clock keeps going.</summary>
        private static void Run(Simulation sim, int days)
        {
            for (int i = 0; i < days; i++)
            {
                sim.World.Battle?.Close();
                sim.Tick();
            }
        }

        private static void PastGrace(World w) => w.Date = new GameDate(RivalRealms.GraceYears * GameDate.DaysPerYear + 1);

        [Test]
        public static void EveryPersonalityIsOnTheMapAndTheSeedFixesThem()
        {
            var a = WorldFactory.Create(42).Politics;
            var b = WorldFactory.Create(42).Politics;
            var capitals = a.Settlements.Where(s => s.IsIndependent && !s.IsPlayerHome).ToList();
            foreach (var p in Personalities.All)
                Assert.That(a.Settlements.Any(s => !s.IsPlayerHome && s.Personality == p), "some are " + Personalities.Name(p));
            Assert.That(a.Settlements.Select(s => s.Personality).SequenceEqual(b.Settlements.Select(s => s.Personality)), "same seed, same personalities");
            Assert.That(capitals.Select(s => s.Personality).Distinct().Count() >= 4, "capitals differ");
            // Tributaries share their realm's ways when they are founded later; traits are sane.
            foreach (var p in Personalities.All)
            {
                var t = Personalities.Traits(p);
                Assert.That(t.Aggression is >= 0 and <= 10 && t.Ambition is >= 0 and <= 10 && t.Commerce is >= 0 and <= 10 && t.Loyalty is >= 0 and <= 10, "traits 0..10");
                Assert.That(Personalities.Blurb(p).Length > 10, "described");
            }
            Assert.That(RivalRealms.WarLine(Personality.Raider) > RivalRealms.WarLine(Personality.Trader), "raiders are quicker to war than traders");
        }

        [Test]
        public static void NobodyMarchesOnYouInTheFirstYears()
        {
            var sim = NewGame();
            Neighbour(sim.World, Personality.Raider);
            Run(sim, (RivalRealms.GraceYears - 1) * GameDate.DaysPerYear);
            var r = sim.World.Rivals;
            Assert.Equal(0, r.Threats.Count, "no armies marching");
            Assert.That(sim.World.Politics.Settlements.All(s => r.StanceWith(s) != Stance.War), "no wars");
        }

        [Test]
        public static void AConquerorNextDoorDeclaresWarMarchesAndBesiegesYou()
        {
            var sim = NewGame();
            var w = sim.World;
            var cap = Neighbour(w, Personality.Conqueror, 60000);
            PastGrace(w);
            w.Rivals.Ensure(cap).Attitude = -90;
            Threat t = null;
            for (int m = 0; m < 36 && t == null; m++)
            {
                Run(sim, GameDate.DaysPerMonth);
                t = w.Rivals.Threats.FirstOrDefault(x => x.CapitalId == cap.Id);
            }
            Assert.That(w.Rivals.AtWar(cap), "war declared");
            Assert.That(w.Rivals.News.Any(n => n.Contains("declared war")), "and you were told");
            Assert.That(t != null, "an army marches");
            Assert.Equal(ThreatKind.Siege, t.Kind, "a conqueror strong enough besieges");
            Assert.That(t.ArriveDay - w.Date.Day >= RivalRealms.MinMarchDays - GameDate.DaysPerMonth, "with warning");
            Assert.That(!w.Rivals.CanBuyOff(t).Accepted, "conquerors can't be bought off a siege");
            var advice = MarbleIron.Sim.Guide.Advisor.For(w, 3);
            Assert.That(advice.Count > 0 && advice[0].Urgent && advice[0].Window == "Map" && advice[0].Text.Contains("besiege"), "the advisor warns you first: " + (advice.Count > 0 ? advice[0].Text : "nothing"));
            for (int d = 0; d < 400 && w.Siege == null; d++) Run(sim, 1);
            Assert.That(w.Siege != null, "the siege began");
            Assert.That(w.Siege.EnemyName.Contains(cap.Name), "by them: " + w.Siege.EnemyName);
            Assert.That(w.Siege.Men <= cap.Size / 20, "no more men than their levy");
        }

        [Test]
        public static void RaidersRaidAndCanBePaidToTurnBack()
        {
            var sim = NewGame();
            var w = sim.World;
            var cap = Neighbour(w, Personality.Raider);
            PastGrace(w);
            var rel = w.Rivals.Ensure(cap);
            w.Rivals.SetStance(rel, Stance.War);
            Threat t = null;
            for (int m = 0; m < 24 && t == null; m++)
            {
                Run(sim, GameDate.DaysPerMonth);
                t = w.Rivals.Threats.FirstOrDefault(x => x.CapitalId == cap.Id);
            }
            Assert.That(t != null, "raiders march");
            Assert.That(t.Kind == ThreatKind.Raid || t.Kind == ThreatKind.Plunder, "to raid: " + t.Kind);
            int price = w.Rivals.BuyOffPrice(t);
            w.Stockpile.Add(ResourceKind.GoldMetal, price + 10);
            int gold = w.Stockpile.Amount(ResourceKind.GoldMetal);
            Assert.That(sim.Submit(new BuyOffArmyCommand(t.Id)).Accepted, "they take gold");
            sim.Tick();
            Assert.Equal(gold - price, w.Stockpile.Amount(ResourceKind.GoldMetal), "paid");
            Assert.That(!w.Rivals.Threats.Contains(t), "and they turned back");

            // The next one is fought: a raid battle on your town, named for them.
            t = null;
            for (int d = 0; d < GameDate.DaysPerYear * 2 && t == null; d++)
            {
                Run(sim, 1);
                t = w.Rivals.Threats.FirstOrDefault(x => x.CapitalId == cap.Id && x.Kind == ThreatKind.Raid);
            }
            Assert.That(t != null, "they come again: " + string.Join(" | ", w.Rivals.News.Take(5)));
            for (int d = 0; d < 60 && (w.Battle == null || !w.Battle.TargetName.Contains(cap.Name)); d++) Run(sim, 1);
            Assert.That(w.Battle != null && w.Battle.Kind == MarbleIron.Sim.Combat.BattleKind.Raid, "a raid on your town");
            Assert.That(w.Battle.TargetName.Contains(cap.Name), "by them");
            w.Battle.Close();   // lost
            sim.Tick();
            Assert.That(w.Rivals.News.Any(n => n.Contains("raided your town")), "remembered: " + w.Rivals.News[0]);
            Assert.That(w.Rivals.RelationWith(cap).Victories >= 1, "a victory for them");
        }

        [Test]
        public static void ARivalCanTakeYourTributary()
        {
            var sim = NewGame();
            var w = sim.World;
            var pol = w.Politics;
            var cap = Neighbour(w, Personality.Conqueror, 200000);
            // A small village of yours between you and them.
            var village = pol.Settlements.Where(s => !s.IsPlayerHome && !s.Practice && s.Kind == SettlementKind.Village && s != cap && pol.RealmOf(s) != cap)
                .OrderBy(s => WorldPolitics.Distance2(s, pol.PlayerHome.Cell.X, pol.PlayerHome.Cell.Y)).First();
            village.Size = 100;
            pol.Subjugate(village, pol.PlayerHome);
            PastGrace(w);
            w.Rivals.SetStance(w.Rivals.Ensure(cap), Stance.War);
            bool taken = false;
            for (int m = 0; m < 60 && !taken; m++)
            {
                Run(sim, GameDate.DaysPerMonth);
                taken = !pol.InPlayerRealm(village);
            }
            Assert.That(taken, "the village was taken");
            Assert.Equal(cap, pol.RealmOf(village), "by the conqueror");
            Assert.That(w.Rivals.News.Any(n => n.Contains("took " + village.Name)), "and you were told");
        }

        [Test]
        public static void GiftsWinFriendsAlliesPayNoTariffTradersBringCoin()
        {
            var sim = NewGame();
            var w = sim.World;
            var cap = Neighbour(w, Personality.Trader);
            var r = w.Rivals;
            int before = r.RelationWith(cap).Attitude;
            w.Stockpile.Add(ResourceKind.GoldMetal, 1000);
            Assert.Equal(TradeSystem.TariffPercent / 2, w.Trade.TariffFor(cap), "traders ask half the tariff");
            Assert.That(!sim.Submit(new ProposeAllianceCommand(cap.Id)).Accepted || before >= RivalRealms.AllianceAttitude, "not friends enough yet");
            for (int i = 0; i < 4; i++) { Assert.That(sim.Submit(new SendGiftCommand(cap.Id)).Accepted, "gift"); sim.Tick(); }
            Assert.That(r.RelationWith(cap).Attitude > before, "gifts warm them");
            Assert.That(sim.Submit(new ProposeAllianceCommand(cap.Id)).Accepted, "now they'll ally: " + r.RelationWith(cap).Attitude);
            sim.Tick();
            Assert.Equal(Stance.Alliance, r.StanceWith(cap), "allied");
            Assert.Equal(0, w.Trade.TariffFor(cap), "allies ask no tariff");

            // With a market, their merchants bring gold each month.
            var at = HousingTests.FlatSquare(w, 8);
            Assert.That(sim.Submit(new BuildRoadCommand(RoadMap.Path(new TileCoord(at.X, at.Y + 1), new TileCoord(at.X + 7, at.Y + 1)))).Accepted, "road");
            Assert.That(sim.Submit(new PlaceBuildingCommand(TradeSystem.MarketId, new TileCoord(at.X + 2, at.Y + 2))).Accepted, "market");
            Run(sim, GameDate.DaysPerMonth * 2);
            Assert.That(r.MerchantGoldLastMonth > 0, "merchants brought gold: " + r.MerchantGoldLastMonth);
        }

        [Test]
        public static void PeaceCanBeBoughtAndHoldsForATruce()
        {
            var sim = NewGame();
            var w = sim.World;
            var cap = Neighbour(w, Personality.Raider);
            PastGrace(w);
            var rel = w.Rivals.Ensure(cap);
            w.Rivals.SetStance(rel, Stance.War);
            w.Stockpile.Add(ResourceKind.GoldMetal, w.Rivals.PeacePrice(cap) + 5);
            Assert.That(sim.Submit(new MakePeaceCommand(cap.Id)).Accepted, "they take the price");
            sim.Tick();
            Assert.Equal(Stance.Peace, w.Rivals.StanceWith(cap), "peace");
            Assert.That(w.Rivals.Threats.All(t => t.CapitalId != cap.Id), "their armies go home");
            rel.Attitude = -100;
            Run(sim, GameDate.DaysPerYear);
            Assert.Equal(Stance.Peace, w.Rivals.StanceWith(cap), "the truce holds");
        }

        [Test]
        public static void LookingAtTheMapChangesNothingAndTheSameSeedPlaysTheSame()
        {
            ulong Play(bool peek)
            {
                var sim = NewGame(7);
                var w = sim.World;
                if (peek) foreach (var s in w.Politics.Settlements) { w.Rivals.RelationWith(s); w.Rivals.Baseline(w.Politics.RealmOf(s)); }
                Run(sim, GameDate.DaysPerYear * 8);
                return StableHash.Combine(w.Rivals.ComputeHash(), w.Politics.ComputeHash());
            }
            Assert.Equal(Play(false), Play(true), "same game whether or not you look");
        }

        [Test]
        public static void RealmsActByTheirPersonalitiesAmongThemselves()
        {
            // Over twenty years builders found more villages than devout realms of the same seed.
            int Founded(Personality p)
            {
                var w = WorldFactory.Create(11);
                w.Rivals.Peaceful = true;
                foreach (var s in w.Politics.Settlements) if (!s.IsPlayerHome) w.Politics.SetPersonality(s, p);
                int before = w.Politics.Settlements.Count;
                new Simulation(w).RunDays(GameDate.DaysPerYear * 20);
                return w.Politics.Settlements.Count - before;
            }
            int builders = Founded(Personality.Builder), devout = Founded(Personality.Devout);
            Assert.That(builders > devout, $"builders {builders} > devout {devout}");
        }
    }
}
