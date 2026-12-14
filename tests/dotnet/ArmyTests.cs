using System.Collections.Generic;
using MarbleIron.Core;
using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Military;
using MarbleIron.Sim.Tech;

namespace MarbleIron.Tests
{
    /// <summary>D33 army (soldiers from the population, food and gold upkeep, siege train) and D34 tech tree.</summary>
    public static class ArmyTests
    {
        private static Simulation NewGame(int people = 1000)
        {
            var world = WorldFactory.Create(42);
            world.BuildingTypes.Register(new BuildingType(Army.HeadquartersId, 3, "defence"));
            world.BuildingTypes.Register(new BuildingType(Army.ArmoryId, 2, "defence"));
            world.BuildingTypes.Register(new BuildingType("ind_2x2_Bloomery", 2, "industrial"));
            world.BuildingTypes.Register(new BuildingType("ind_2x2_Strongroom", 2, "industrial"));
            world.Army.PeopleOverride = people;
            return new Simulation(world);
        }

        private static void Raise(Simulation sim, UnitKind kind)
        {
            var r = sim.Submit(new RaiseFormationCommand(kind));
            Assert.That(r.Accepted, "raise " + kind + ": " + r.Reason);
            sim.Tick();
        }

        [Test]
        public static void MilitiaIsRaisedFromThePopulationWithoutAHeadquarters()
        {
            var sim = NewGame(people: 300);
            var army = sim.World.Army;
            Assert.Equal(100, army.StaffingPercent, "no soldiers, everyone works");
            Raise(sim, UnitKind.Militia);
            var f = army.Formations[0];
            Assert.Equal("1st Militia", f.Name, "named");
            Assert.Equal(Army.LevyPerDay, f.Strength, "the levy trains two a day");
            sim.RunDays(40);
            Assert.Equal(300 / Army.MaxShare, army.Soldiers, "stops at one in five people");
            Assert.Equal(RecruitHold.NoMen, f.Hold, "waiting for men");
            Assert.That(!sim.Submit(new RaiseFormationCommand(UnitKind.Slingers)).Accepted, "no more men to spare");
            // 60 soldiers out of 201 adults: 30% of the work goes undone.
            Assert.Equal(100 - (60 * 100 + 200) / 201, army.StaffingPercent, "workforce down by the soldiers");
        }

        [Test]
        public static void WorkplacesWorkTheShareOfDaysTheirStaffingAllows()
        {
            var sim = NewGame(people: 300);
            var army = sim.World.Army;
            Raise(sim, UnitKind.Militia);
            sim.RunDays(40);
            int s = army.StaffingPercent;
            foreach (int id in new[] { 1, 2, 7, 500 })
            {
                int worked = 0;
                for (int t = 0; t < 100; t++) if (army.Works(id, t)) worked++;
                Assert.Equal(s, worked, "building " + id + " works " + s + " turns in 100");
            }
            sim.Submit(new DisbandFormationCommand(army.Formations[0].Id));
            sim.Tick();
            Assert.Equal(0, army.Soldiers, "disbanded");
            Assert.That(army.Works(1, 3), "everyone back at work");
        }

        [Test]
        public static void SoldiersCutABloomerysOutput()
        {
            var sim = NewGame(people: 100);
            var w = sim.World;
            WoodTests.Place(sim, "ind_2x2_Bloomery");
            WoodTests.Place(sim, "ind_2x2_Strongroom");   // room for the ore and metal (D38)
            w.Stockpile.Add(ResourceKind.Iron, 1000);
            Raise(sim, UnitKind.Slingers);
            sim.RunDays(20);
            Assert.Equal(20, w.Army.Soldiers, "one in five of 100");
            int before = w.Stockpile.Amount(ResourceKind.IronMetal);
            sim.RunDays(100);
            int made = w.Stockpile.Amount(ResourceKind.IronMetal) - before;
            int s = w.Army.StaffingPercent;
            Assert.That(s < 100, "staffing down: " + s);
            Assert.Equal(2 * s, made, "two iron a working day, " + s + " days in 100");
        }

        [Test]
        public static void TroopsNeedTheirTechHeadquartersArmoryAndKit()
        {
            var sim = NewGame();
            var w = sim.World;
            Assert.That(!w.Army.CanRaise(UnitKind.Spearmen).Accepted, "spearmen need bronze armour");
            w.Research.Grant(TechId.BronzeArmour);
            Assert.That(w.Army.CanRaise(UnitKind.Spearmen).Reason.Contains("headquarters"), "then a headquarters");
            WoodTests.Place(sim, Army.HeadquartersId);
            Assert.That(w.Army.CanRaise(UnitKind.Spearmen).Reason.Contains("armory"), "then an armory");
            WoodTests.Place(sim, Army.ArmoryId);
            Assert.That(w.Army.CanRaise(UnitKind.Spearmen).Accepted, "now they can be raised");
            Assert.Equal(Army.LevyPerDay + Army.TrainingPerHeadquarters, w.Army.TrainingPerDay, "levy + one headquarters");

            Raise(sim, UnitKind.Spearmen);
            var f = w.Army.Formations[0];
            Assert.Equal(0, f.Strength, "no kit, no recruits");
            Assert.Equal(RecruitHold.NoKit, f.Hold, "waiting for kit");
            Assert.Equal(ResourceKind.CopperMetal, f.MissingKit, "copper first");
            w.Stockpile.Add(ResourceKind.CopperMetal, 10);
            w.Stockpile.Add(ResourceKind.Planks, 10);
            w.Stockpile.Add(ResourceKind.Leather, 7);
            sim.RunDays(5);
            Assert.Equal(7, f.Strength, "one recruit per set of kit");
            Assert.Equal(0, w.Stockpile.Amount(ResourceKind.Leather), "leather used up");
            Assert.Equal(3, w.Stockpile.Amount(ResourceKind.CopperMetal), "copper used");
            Assert.Equal(ResourceKind.Leather, f.MissingKit, "now short of leather");

            w.Research.Grant(TechId.StandingArmy);
            Assert.Equal(Army.LevyPerDay + 2 * Army.TrainingPerHeadquarters, w.Army.TrainingPerDay, "standing army doubles training");
        }

        [Test]
        public static void SoldiersArePaidInGoldAndDesertWhenUnpaid()
        {
            var sim = NewGame();
            var w = sim.World;
            Assert.Equal(Army.StartingGold, w.Stockpile.Amount(ResourceKind.GoldMetal), "the war chest");
            Raise(sim, UnitKind.Militia);
            sim.RunDays(60);
            var f = w.Army.Formations[0];
            Assert.Equal(80, f.Strength, "full");
            Assert.Equal(8, w.Army.MonthlyPay, "1 gold per 10 militia a month");
            sim.RunDays(60);
            Assert.That(w.Army.PaidLastMonth > 0 && w.Army.UnpaidLastMonth == 0, "paid");
            Assert.That(f.Morale > Army.StartMorale && f.Morale <= Army.MoraleCeiling, "paid men are content: " + f.Morale);
            Assert.That(f.Experience > 0, "service adds experience");

            int gold = w.Stockpile.Amount(ResourceKind.GoldMetal);
            w.Stockpile.TryTake(ResourceKind.GoldMetal, gold);
            sim.RunDays(30 * 4);
            Assert.That(w.Army.UnpaidLastMonth > 0, "pay owed and not there");
            Assert.That(f.UnpaidMonths >= 3, "months unpaid: " + f.UnpaidMonths);
            Assert.That(f.Morale < Army.DesertBelow, "morale collapses: " + f.Morale);
            Assert.That(f.Deserted > 0 && f.Strength < 80, "men desert: " + f.Deserted);
        }

        [Test]
        public static void SoldiersEatARationAndAHalf()
        {
            var sim = NewGame(people: 200);
            var w = sim.World;
            Raise(sim, UnitKind.Slingers);
            sim.RunDays(60);
            Assert.Equal(40, w.Army.Soldiers, "full");
            Assert.Equal(20, w.Army.ExtraRations, "half a ration more each");
            // The bare test world has nobody living in homes, so what is eaten is the soldiers' extra half.
            Assert.Equal(0, w.Population.Total, "nobody in homes");
            sim.RunDays(30);
            Assert.Equal(20, w.Food.EatenLastMonth, "soldiers' extra food comes out of the stores");
        }

        [Test]
        public static void ResearchCostsGoldAndTimeAndFollowsTheTree()
        {
            var sim = NewGame();
            var w = sim.World;
            var r = w.Research;
            Assert.That(!sim.Submit(new StartResearchCommand(TechId.Drill)).Accepted, "drill needs bronze armour first");
            Assert.That(sim.Submit(new StartResearchCommand(TechId.BronzeArmour)).Accepted, "tier 1, nothing needed");
            sim.Tick();
            Assert.Equal(TechId.BronzeArmour, r.Current, "researching");
            Assert.Equal(Army.StartingGold - TechTree.Get(TechId.BronzeArmour).Gold, w.Stockpile.Amount(ResourceKind.GoldMetal), "gold paid up front");
            Assert.That(!sim.Submit(new StartResearchCommand(TechId.Archery)).Accepted, "one at a time");
            int days = TechTree.Get(TechId.BronzeArmour).Points / Research.BasePointsPerDay;
            sim.RunDays(days - 2);
            Assert.That(!r.Knows(TechId.BronzeArmour), "not yet");
            sim.RunDays(2);
            Assert.That(r.Knows(TechId.BronzeArmour), "learnt after " + days + " days");
            Assert.Equal(TechId.None, r.Current, "idle again");
            Assert.That(r.CanResearch(TechId.Drill) && r.CanResearch(TechId.IronWeapons), "tier 2 open");
            Assert.That(!r.CanResearch(TechId.ArmouredCavalry), "armoured cavalry also needs horsemanship and iron weapons");

            w.Stockpile.TryTake(ResourceKind.GoldMetal, w.Stockpile.Amount(ResourceKind.GoldMetal));
            Assert.That(sim.Submit(new StartResearchCommand(TechId.Drill)).Reason.Contains("gold"), "no gold, no research");
        }

        [Test]
        public static void EngineersBuildSiegeEnginesIntoTheTrain()
        {
            var sim = NewGame();
            var w = sim.World;
            var army = w.Army;
            w.Stockpile.Add(ResourceKind.Planks, 100);
            w.Stockpile.Add(ResourceKind.Lumber, 100);
            w.Stockpile.Add(ResourceKind.IronMetal, 100);
            Assert.That(sim.Submit(new BuildSiegeEngineCommand(SiegeEngine.Ladders)).Accepted, "ladders need no tech or engineers");
            sim.RunDays(1 + SiegeEngines.Get(SiegeEngine.Ladders).Days);
            Assert.Equal(1, army.SiegeTrain(SiegeEngine.Ladders), "ladders in the siege train");
            Assert.Equal(95, w.Stockpile.Amount(ResourceKind.Planks), "5 planks");

            Assert.That(!army.CanBuild(SiegeEngine.Ram).Accepted, "a ram needs its technology");
            w.Research.Grant(TechId.BatteringRam);
            Assert.That(army.CanBuild(SiegeEngine.Ram).Reason.Contains("engineers"), "and engineers");
            WoodTests.Place(sim, Army.HeadquartersId);
            WoodTests.Place(sim, Army.ArmoryId);
            Raise(sim, UnitKind.Engineers);
            sim.RunDays(5);
            Assert.That(army.HasEngineers, "engineers raised");
            Assert.That(sim.Submit(new BuildSiegeEngineCommand(SiegeEngine.Ram)).Accepted, "ram ordered");
            sim.RunDays(1 + SiegeEngines.Get(SiegeEngine.Ram).Days);
            Assert.Equal(1, army.SiegeTrain(SiegeEngine.Ram), "ram built");
            Assert.That(!army.CanBuild(SiegeEngine.StoneThrower).Accepted, "stone-throwers still locked");
        }

        [Test]
        public static void TreeIsWellFormedAndClassical()
        {
            var seen = new HashSet<TechId>();
            foreach (var t in TechTree.All)
            {
                foreach (var req in t.Requires)
                {
                    Assert.That(seen.Contains(req) || TechTree.Get(req).Line != t.Line, t.Name + ": prerequisites come earlier in their line");
                    Assert.That(TechTree.Get(req).Tier <= t.Tier, t.Name + ": prerequisites are no deeper in the tree");
                }
                seen.Add(t.Id);
                string n = t.Name.ToLowerInvariant() + " " + t.Unlocks.ToLowerInvariant();
                Assert.That(!n.Contains("trebuchet") && !n.Contains("gunpowder") && !n.Contains("cannon"), "classical only (brief §37): " + t.Name);
            }
            foreach (var u in UnitTypes.All)
            {
                Assert.That(u.Tech == TechId.None || seen.Contains(u.Tech), u.Name + " has a real technology");
                Assert.That(u.Size > 0 && u.PayPerTen > 0, u.Name + " has a size and pay");
            }
            foreach (var e in SiegeEngines.All) Assert.That(e.Tech == TechId.None || seen.Contains(e.Tech), e.Name + " has a real technology");
            // Every technology opens something a player can use.
            Assert.Equal(21, TechTree.All.Count, "military branch size");
            Assert.Equal("21st", Army.Ordinal(21), "ordinals");
            Assert.Equal("12th", Army.Ordinal(12), "ordinals");
        }
    }
}
