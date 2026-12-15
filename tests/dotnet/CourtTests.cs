using System.Linq;
using MarbleIron.Core;
using MarbleIron.Portraits;
using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Geography;
using MarbleIron.Sim.Military;
using MarbleIron.Sim.People;
using MarbleIron.Sim.Tech;

namespace MarbleIron.Tests
{
    /// <summary>D42: characters with five archetypes, the council, governors and generals.</summary>
    public static class CourtTests
    {
        private static Simulation NewGame(int people = 1000)
        {
            var world = WorldFactory.Create(42);
            world.BuildingTypes.Register(new BuildingType(Army.HeadquartersId, 3, "defence"));
            world.BuildingTypes.Register(new BuildingType("ind_2x2_Bloomery", 2, "industrial"));
            world.BuildingTypes.Register(new BuildingType("ind_2x2_Strongroom", 2, "industrial"));
            world.Army.PeopleOverride = people;
            world.Jobs.StaffAll = true;   // these tests are about the court; staffing is tested in JobsTests (D53)
            return new Simulation(world);
        }

        private static Character Of(Court court, Archetype a) => court.Living.First(c => c.Background == a);

        private static void Appoint(Simulation sim, Character c, Post p)
        {
            var r = sim.Submit(new AppointCommand(c.Id, p));
            Assert.That(r.Accepted, "appoint: " + r.Reason);
            sim.Tick();
        }

        [Test]
        public static void TheCourtStartsWithEveryArchetypeAndTheirSkillBoosts()
        {
            var court = WorldFactory.Create(42).Court;
            Assert.Equal(Court.StartingPool, court.LivingCount, "starting pool");
            foreach (var a in Archetypes.All) Assert.That(court.Living.Any(c => c.Background == a), "has a " + a);
            foreach (var c in court.Living)
                foreach (var s in Archetypes.Skills)
                {
                    int v = c.SkillOf(s), boost = Archetypes.Boost(c.Background, s);
                    Assert.That(v >= Court.BaseSkillMin + boost && v <= Court.BaseSkillMin + Court.BaseSkillSpread - 1 + boost, $"{c.Name} {s} {v}");
                }
            // Each archetype's main skill is boosted most, and every archetype boosts a different main skill.
            var mains = Archetypes.All.Select(a => Archetypes.Skills.OrderByDescending(s => Archetypes.Boost(a, s)).First()).Distinct().Count();
            Assert.Equal(5, mains, "five different main skills");
            Assert.Equal(court.All.Select(c => c.Name).Distinct().Count(), court.All.Count, "names are unique");
        }

        [Test]
        public static void SameSeedGivesTheSameCourt()
        {
            string Sig(Court c) => string.Join(";", c.All.Select(p => p.Name + p.Background + p.BirthDay + string.Join(",", Archetypes.Skills.Select(p.SkillOf))));
            Assert.Equal(Sig(WorldFactory.Create(9).Court), Sig(WorldFactory.Create(9).Court), "seed 9");
            Assert.That(Sig(WorldFactory.Create(9).Court) != Sig(WorldFactory.Create(10).Court), "seeds differ");
        }

        /// <summary>Brief §24 / D11: a new post changes the clothes, never the face.</summary>
        [Test]
        public static void APostChangesTheClothesButNotTheFace()
        {
            var sim = NewGame();
            var gen = new AppearanceGenerator(Repo.Data);
            var c = Of(sim.World.Court, Archetype.Military);
            int day = sim.World.Date.Day;
            var before = c.Appearance(gen, day);
            Assert.Equal("military", before.Archetype, "dressed for their background");
            Assert.That(Repo.Data.Roles["military"].Contains(before.Clothing), "a military outfit");
            Appoint(sim, c, Post.Council(Seat.Steward));
            Assert.Equal(Archetype.Aristocrat, c.Dress, "the steward dresses as an aristocrat");
            var after = c.Appearance(gen, day);
            Assert.Equal("aristocrat", after.Archetype, "new clothes");
            Assert.That(Repo.Data.Roles["aristocrat"].Contains(after.Clothing), "an aristocrat's outfit: " + after.Clothing);
            Assert.Equal(before.Skin, after.Skin, "skin");
            Assert.Equal(before.Hair, after.Hair, "hair");
            Assert.Equal(before.HairColor, after.HairColor, "hair colour");
            Assert.Equal(before.Beard, after.Beard, "beard");
            Assert.Equal(before.Brows, after.Brows, "brows");
            Assert.Equal(after.RenderKey(), c.Appearance(gen, day).RenderKey(), "the same every time (save/load safe)");
            Assert.That(Repo.Composer.Compose(after, PortraitRenderOptions.Game).Width == 48, "composes a 48 px portrait");
        }

        [Test]
        public static void OnePostEachAndReplacingStepsTheOldHolderDown()
        {
            var sim = NewGame();
            var court = sim.World.Court;
            var a = Of(court, Archetype.Merchant);
            var b = Of(court, Archetype.Diplomat);
            Appoint(sim, a, Post.Council(Seat.Treasurer));
            Assert.Equal(a, court.Adviser(Seat.Treasurer), "a is treasurer");
            Appoint(sim, b, Post.Council(Seat.Treasurer));
            Assert.Equal(b, court.Adviser(Seat.Treasurer), "b replaced a");
            Assert.That(a.Post.IsNone, "a is out of office");
            Appoint(sim, b, Post.Council(Seat.Envoy));
            Assert.Equal(null, court.Adviser(Seat.Treasurer), "b left the treasury for the embassy");
            Assert.That(!sim.Submit(new AppointCommand(b.Id, Post.Council(Seat.Envoy))).Accepted, "already holds it");
            Assert.That(sim.Submit(new DismissCommand(b.Id)).Accepted, "dismiss");
            sim.Tick();
            Assert.That(b.Post.IsNone && court.Adviser(Seat.Envoy) == null, "seat empty");
            Assert.That(!sim.Submit(new AppointCommand(a.Id, Post.General(999))).Accepted, "no such formation");
            Assert.That(!sim.Submit(new AppointCommand(a.Id, Post.Governor(sim.World.Politics.PlayerHomeId))).Accepted, "not your own home");
        }

        [Test]
        public static void StewardRaisesWorkshopOutput()
        {
            int Smelt(bool steward)
            {
                var sim = NewGame();
                var w = sim.World;
                if (steward)
                {
                    var c = Of(w.Court, Archetype.Aristocrat);
                    w.Court.SetSkill(c.Id, Skill.Administration, 10);
                    Appoint(sim, c, Post.Council(Seat.Steward));
                }
                WoodTests.Place(sim, "ind_2x2_Bloomery");
                WoodTests.Place(sim, "ind_2x2_Strongroom");   // room for the ore and metal (D38)
                w.Stockpile.Add(ResourceKind.Iron, 1000);
                sim.RunDays(100);
                return w.Stockpile.Amount(ResourceKind.IronMetal);
            }
            int plain = Smelt(false), led = Smelt(true);
            Assert.That(plain > 150, "smelting: " + plain);
            Assert.Near(1.30, (double)led / plain, 0.03, $"+30% with a steward of 10 ({led} vs {plain})");
        }

        [Test]
        public static void ScaleAddsTheRightFractionOnAverage()
        {
            long total = 0;
            for (int t = 0; t < 1000; t++) total += Court.Scale(4, 30, t, 7);
            Assert.Equal(5200L, total, "4 a day +30% is 5.2 a day");
            Assert.Equal(4, Court.Scale(4, 0, 3), "no bonus");
            Assert.Equal(97, Court.Scale(100, -3, 0), "a saving");
        }

        [Test]
        public static void TreasurerMarshalAndHighPriest()
        {
            var sim = NewGame();
            var w = sim.World;
            var court = w.Court;
            var research = w.Research;
            Assert.Equal(TechTree.Get(TechId.Archery).Gold, research.Fee(TechId.Archery), "full fee with no treasurer");
            int training = w.Army.TrainingPerDay;

            var merchant = Of(court, Archetype.Merchant);
            court.SetSkill(merchant.Id, Skill.Commerce, 10);
            Appoint(sim, merchant, Post.Council(Seat.Treasurer));
            int fee = TechTree.Get(TechId.Archery).Gold;
            Assert.Equal(fee - fee * 30 / 100, research.Fee(TechId.Archery), "30% off research fees");

            var soldier = Of(court, Archetype.Military);
            court.SetSkill(soldier.Id, Skill.Military, 8);
            Appoint(sim, soldier, Post.Council(Seat.Marshal));
            Assert.Equal(training + 4, w.Army.TrainingPerDay, "a marshal of 8 trains 4 more a day");

            sim.Submit(new RaiseFormationCommand(UnitKind.Militia));
            sim.RunDays(30);
            int pay = w.Army.Formations[0].Strength * w.Army.Formations[0].Type.PayPerTen;   // tenths
            Assert.Equal((pay - pay * 30 / 100 + 9) / 10, w.Army.MonthlyPay, "30% off soldiers' pay");

            var priest = Of(court, Archetype.Religious);
            court.SetSkill(priest.Id, Skill.Influence, 10);
            foreach (var req in TechTree.Get(TechId.StandingArmy).Requires) research.Grant(req);
            Assert.That(sim.Submit(new StartResearchCommand(TechId.StandingArmy)).Accepted, "start research");
            sim.Tick();
            int p0 = research.Progress;
            sim.RunDays(50);
            int plain = research.Progress - p0;
            Appoint(sim, priest, Post.Council(Seat.HighPriest));
            int p1 = research.Progress;
            sim.RunDays(50);
            int blessed = research.Progress - p1;
            Assert.That(research.Current == TechId.StandingArmy, "still researching");
            Assert.Near(1.40, (double)blessed / plain, 0.05, $"+40% research with a high priest of 10 ({blessed} vs {plain})");
        }

        [Test]
        public static void AGeneralRaisesMoraleAndFightsBetter()
        {
            var sim = NewGame();
            var w = sim.World;
            sim.Submit(new RaiseFormationCommand(UnitKind.Militia));
            sim.Tick();
            var f = w.Army.Formations[0];
            int cap = w.Army.MoraleCapOf(f);
            var general = Of(w.Court, Archetype.Military);
            w.Court.SetSkill(general.Id, Skill.Military, 9);
            Appoint(sim, general, Post.General(f.Id));
            Assert.Equal(Archetype.Military, general.Dress, "in armour");
            Assert.Equal(cap + 18, w.Army.MoraleCapOf(f), "morale ceiling +2 a point");
            Assert.Equal(27, w.Court.GeneralBattleExperience(f.Id), "experience in battle +3 a point");
            sim.RunDays(30 * 12);
            Assert.That(f.Morale > Army.MoraleCeiling, $"morale rose past the plain ceiling: {f.Morale}");

            Assert.That(sim.Submit(new DisbandFormationCommand(f.Id)).Accepted, "disband");
            sim.Tick();
            sim.Tick();
            Assert.That(general.Post.IsNone, "the general's command ends with the formation");
        }

        [Test]
        public static void GovernorsRunConqueredSettlementsAndRaiseTheirTribute()
        {
            var world = WorldFactory.Create(5);
            var p = world.Politics;
            var village = p.Settlements.Where(s => s.IsIndependent && !s.IsPlayerHome && s.Kind == SettlementKind.Village && !p.TributariesOf(s).Any()).First();
            village.Size = 400;
            var sim = new Simulation(world);
            var c = Of(world.Court, Archetype.Aristocrat);
            Assert.That(!sim.Submit(new AppointCommand(c.Id, Post.Governor(village.Id))).Accepted, "not yours yet");
            p.Subjugate(village, p.PlayerHome);
            world.Court.SetSkill(c.Id, Skill.Administration, 8);
            Appoint(sim, c, Post.Governor(village.Id));
            Assert.Equal(c, world.Court.GovernorOf(village.Id), "governor");
            Assert.Equal(Archetype.Aristocrat, c.Dress, "in a toga");
            sim.RunDays(30);
            Assert.Equal((40 + 40 * 40 / 100) * Provinces.TributePercent(ProvinceOrder.Peace) / 100, village.TributePaid, "a governor of 8 Administration: +40% tribute (then its orders, D52)");

            // If the settlement is lost, the governor comes home.
            p.Subjugate(village, p.Settlements.First(s => s.IsIndependent && !s.IsPlayerHome && s != village));
            sim.Tick();
            Assert.That(c.Post.IsNone, "recalled");
        }

        [Test]
        public static void EnvoyAndMarshalMakeConquestEasier()
        {
            var sim = NewGame();
            var w = sim.World;
            var p = w.Politics;
            var target = p.Settlements.First(s => !s.IsPlayerHome && s.Kind == SettlementKind.City);
            var village = p.Settlements.First(s => s.IsIndependent && !s.IsPlayerHome && s.Kind == SettlementKind.Village && !p.TributariesOf(s).Any());
            village.Size = 2000;
            p.Subjugate(village, p.PlayerHome);   // so the levy is more than nothing
            int defence = p.DefenceAgainstPlayer(w, target), strength = p.PlayerStrength(w);
            var envoy = Of(w.Court, Archetype.Diplomat);
            w.Court.SetSkill(envoy.Id, Skill.Diplomacy, 10);
            Appoint(sim, envoy, Post.Council(Seat.Envoy));
            Assert.Equal(p.DefenceOf(target) - p.DefenceOf(target) * 30 / 100, p.DefenceAgainstPlayer(w, target), "30% less resistance");
            Assert.That(p.DefenceAgainstPlayer(w, target) < defence, "lower than before");
            Assert.Equal(WorldPolitics.ConquerFood - WorldPolitics.ConquerFood * 30 / 100, p.ConquerGrain(w), "30% less grain");
            var marshal = Of(w.Court, Archetype.Military);
            w.Court.SetSkill(marshal.Id, Skill.Military, 6);
            Appoint(sim, marshal, Post.Council(Seat.Marshal));
            Assert.That(p.PlayerStrength(w) > strength, "a stronger levy");
        }

        [Test]
        public static void PeopleAgeServeDieAndNewOnesArrive()
        {
            var sim = NewGame();
            var court = sim.World.Court;
            var c = Of(court, Archetype.Aristocrat);
            int adm = c.SkillOf(Skill.Administration);
            if (adm == Character.MaxSkill) { court.SetSkill(c.Id, Skill.Administration, 5); adm = 5; }
            Appoint(sim, c, Post.Council(Seat.Steward));
            sim.World.Rivals.Peaceful = true;   // 30 years of court life, without rival raids stopping the clock (D51)
            sim.RunDays(GameDate.DaysPerYear * 30);
            Assert.That(court.All.Count >= Court.StartingPool + 12, $"new people arrived: {court.All.Count}");
            Assert.That(court.All.Any(x => !x.Alive), "some died");
            Assert.That(court.LivingCount <= Court.MaxLiving, "the pool stays small");
            Assert.That(court.Living.Count(x => x.Post.IsNone) >= 1, "candidates out of office");
            Assert.That(court.All.Where(x => !x.Alive).All(x => x.Post.IsNone), "the dead hold no posts");
            if (c.Alive) Assert.That(c.SkillOf(Skill.Administration) > adm, "years in office taught the steward");
            else Assert.That(c.Events.Any(e => e.Text.StartsWith("Died")), "death recorded");
            Assert.That(c.Events.Any(e => e.Text.StartsWith("Appointed Steward")), "history records the appointment");
        }
    }
}
