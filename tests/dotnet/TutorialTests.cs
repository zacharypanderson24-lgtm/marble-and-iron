using System.Linq;
using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Combat;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Geography;
using MarbleIron.Sim.Guide;
using MarbleIron.Sim.Military;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Tests
{
    /// <summary>D46: the tutorial walks from empty land to a small town and a raid on the practice town.</summary>
    public static class TutorialTests
    {
        private static Simulation NewGame(ulong seed = 42)
        {
            var sim = HousingTests.NewGame(seed);
            var w = sim.World;
            w.BuildingTypes.Register(new BuildingType("agr_2x2_Farmhouse", 2, "agriculture"));
            TestWater.Register(w);
            foreach (var stage in new[] { "ploughed", "growing", "ripe" })
                for (int m = 0; m < 16; m++) w.BuildingTypes.Register(new BuildingType($"agr_field_{stage}_{m:00}", 1, "agriculture"));
            return sim;
        }

        private static void Expect(Tutorial t, TutorialGoal goal) =>
            Assert.Equal(goal, t.Current.Goal, $"step {t.Index + 1} ({t.Current.Title})");

        /// <summary>Ticks until the tutorial moves on (or the guard runs out).</summary>
        private static void TickUntilNext(Simulation sim, Tutorial t, int days = 400)
        {
            int start = t.Index;
            for (int d = 0; d < days && t.Index == start && t.Active; d++) { sim.Tick(); t.Update(sim.World, null); }
            Assert.That(t.Index != start || !t.Active, $"step {start + 1} ({Tutorial.Steps[start].Title}) finished within {days} days");
        }

        private static void Fight(Battle b)
        {
            int step = 0;
            while (!b.Finished)
            {
                if (step++ % 20 == 0)
                    foreach (var g in b.Groups)
                        if (g.Side == Side.Attackers && g.Active) b.Command(g.Id, OrderKind.Advance, b.Heart);
                b.StepOnce();
            }
        }

        [Test]
        public static void TheWholeTutorialRunsFromEmptyLandToARaid()
        {
            var sim = NewGame();
            var w = sim.World;
            var t = new Tutorial();
            t.Start(w);
            Expect(t, TutorialGoal.Next);
            t.Next(w);

            // Town: a road, homes, settlers, a farmhouse and fields.
            Expect(t, TutorialGoal.Road);
            t.Next(w);
            Expect(t, TutorialGoal.Road);   // Next can't skip a step the world finishes
            var at = HousingTests.FlatSquare(w, 12);
            Assert.That(sim.Submit(new BuildRoadCommand(RoadMap.Path(new TileCoord(at.X + 4, at.Y), new TileCoord(at.X + 4, at.Y + 11)))).Accepted, "road");
            Assert.That(!t.Update(w, null), "nothing until the road is laid at the day's turn");
            TickUntilNext(sim, t);
            Expect(t, TutorialGoal.HousingZone);
            Assert.That(sim.Submit(new ZoneCommand(at, new TileCoord(at.X + 8, at.Y + 11), ZoneKind.LowDensityHousing, 1)).Accepted, "zone");
            TickUntilNext(sim, t);
            Expect(t, TutorialGoal.Home);
            TickUntilNext(sim, t, 60);

            Expect(t, TutorialGoal.Aqueduct);
            TestWater.Aqueduct(sim, at, 12);
            TickUntilNext(sim, t);

            Expect(t, TutorialGoal.Water);
            w.BuildingTypes.TryGet(TestWater.Fountain, out var wellType);
            TileCoord well = default; bool spot = false;
            for (int y = at.Y; y < at.Y + 12 && !spot; y++)
                foreach (int x in new[] { at.X + 3, at.X + 5 })
                    if (!spot && PlaceBuildingCommand.Check(w, wellType, x, y).Accepted) { well = new TileCoord(x, y); spot = true; }
            Assert.That(spot, "room for a fountain by the street");
            Assert.That(sim.Submit(new PlaceBuildingCommand(TestWater.Fountain, well)).Accepted, "fountain");
            TickUntilNext(sim, t);

            Expect(t, TutorialGoal.Farmhouse);
            var f = HousingTests.FlatSquare(w, 18);
            var o = new TileCoord(f.X + 8, f.Y + 8);
            Assert.That(sim.Submit(new BuildRoadCommand(RoadMap.Path(new TileCoord(f.X, f.Y + 7), new TileCoord(f.X + 17, f.Y + 7)))).Accepted, "farm road");
            Assert.That(sim.Submit(new PlaceBuildingCommand("agr_2x2_Farmhouse", o)).Accepted, "farmhouse");
            TickUntilNext(sim, t);
            Expect(t, TutorialGoal.Farmland);
            Assert.That(sim.Submit(new ZoneCommand(new TileCoord(o.X - 6, o.Y - 6), new TileCoord(o.X + 6, o.Y + 6), ZoneKind.Farmland)).Accepted, "fields");
            TickUntilNext(sim, t);

            Expect(t, TutorialGoal.OpenWindow);
            Assert.Equal("Food", t.Current.Window, "food window");
            Assert.That(!t.Update(w, "Army"), "another window doesn't count");
            Assert.That(t.Update(w, "Food"), "opening Food moves on");

            // Army: raise a militia and wait for men.
            Expect(t, TutorialGoal.RaiseFormation);
            w.Army.PeopleOverride = 60;   // a town of 60 can field 12
            w.Stockpile.Add(ResourceKind.GoldMetal, 500);
            Assert.That(sim.Submit(new RaiseFormationCommand(UnitKind.Militia)).Accepted, "militia");
            TickUntilNext(sim, t);
            Expect(t, TutorialGoal.MenReady);
            TickUntilNext(sim, t, 30);
            var militia = w.Army.Formations[0];
            Assert.That(militia.Strength >= Tutorial.ReadyMen, "ready with " + militia.Strength);
            // D53: the soldiers come out of the workforce, and the farm still has its hands.
            var farmhouse = w.Buildings.All.First(b => Farmland.IsFarmhouse(b.Type));
            Assert.That(w.Jobs.JobsAt(farmhouse) > Jobs.FarmBase, "the farm works its fields");
            Assert.Equal(100, w.Jobs.Percent(farmhouse), $"farm fully staffed with {w.Population.Total} people and {w.Army.Soldiers} soldiers");

            // The practice town appears close by, and the raid takes it.
            Expect(t, TutorialGoal.SendArmy);
            Assert.That(t.NeedsPracticeTown(w), "asks for the practice town");
            Assert.That(sim.Submit(new PlacePracticeTownCommand()).Accepted, "placed");
            sim.Tick();
            var town = w.Politics.PracticeTown;
            Assert.That(town != null && !t.NeedsPracticeTown(w), "practice town on the map");
            string text = Tutorial.TextFor(t.Current, w);
            Assert.That(text.Contains(town.Name) && !text.Contains("{"), "the card names it: " + text);
            Assert.That(sim.Submit(new LaunchExpeditionCommand(town.Id, new[] { militia.Id })).Accepted, "launched");
            TickUntilNext(sim, t);
            Expect(t, TutorialGoal.Arrive);
            Assert.That(t.Update(w, null) || w.Battle == null, "a battle already under way finishes the march");
            if (t.Current.Goal == TutorialGoal.Arrive) TickUntilNext(sim, t);
            Assert.That(w.Battle != null, "the battle has started");

            Expect(t, TutorialGoal.BattleOver);
            Fight(w.Battle);
            Assert.Equal(BattleOutcome.AttackersWon, w.Battle.Outcome, "a first militia takes the practice town: " + w.Battle.Summary);
            Assert.That(!t.Update(w, null), "not over until Return to the city");
            w.Battle.Close();
            Assert.That(t.Update(w, null), "battle over");
            Assert.That(w.Politics.InPlayerRealm(town), "the town is yours");

            Expect(t, TutorialGoal.SendHome);
            Assert.That(!t.Update(w, "Army"), "still holding the town");
            var e = w.Expeditions.All[0];
            Assert.That(sim.Submit(new SendExpeditionHomeCommand(e.Id)).Accepted, "home");
            TickUntilNext(sim, t);
            Expect(t, TutorialGoal.ArmyHome);
            TickUntilNext(sim, t);

            Expect(t, TutorialGoal.Next);
            Assert.Equal(t.Count - 1, t.Index, "the last card");
            t.Next(w);
            Assert.That(!t.Active && t.Completed, "finished");
        }

        [Test]
        public static void EarlierWorkDoesNotCount()
        {
            var sim = NewGame();
            var w = sim.World;
            var at = HousingTests.FlatSquare(w, 12);
            sim.Submit(new BuildRoadCommand(RoadMap.Path(new TileCoord(at.X + 4, at.Y), new TileCoord(at.X + 4, at.Y + 5))));
            sim.Tick();
            var t = new Tutorial();
            t.Start(w);
            t.Next(w);
            Expect(t, TutorialGoal.Road);
            sim.Tick();
            Assert.That(!t.Update(w, null), "the road from before the step doesn't finish it");
            sim.Submit(new BuildRoadCommand(RoadMap.Path(new TileCoord(at.X + 6, at.Y), new TileCoord(at.X + 6, at.Y + 5))));
            sim.Tick();
            Assert.That(t.Update(w, null), "a new road does");
        }

        [Test]
        public static void ALostRaidSkipsSendingHome()
        {
            var sim = NewGame();
            var w = sim.World;
            var t = new Tutorial();
            t.Start(w);
            int battle = Tutorial.Steps.ToList().FindIndex(x => x.Goal == TutorialGoal.BattleOver);
            // The battle was lost: the army falls back by itself, holding nothing, so the next step is Send home.
            t.JumpTo(battle + 1, w);
            Expect(t, TutorialGoal.SendHome);
            Assert.That(t.Update(w, null), "no army holding a town");
            Assert.That(t.Update(w, null), "no army away");
            Expect(t, TutorialGoal.Next);
        }

        [Test]
        public static void ThePracticeTownIsSmallCloseFreeAndTheSameEveryTime()
        {
            var a = NewGame(7).World;
            var b = NewGame(7).World;
            var pa = a.Politics.AddPracticeTown(a);
            var pb = b.Politics.AddPracticeTown(b);
            Assert.That(pa != null, "placed");
            Assert.Equal(pa.Cell, pb.Cell, "same spot for the same seed");
            Assert.Equal(pa.Name, pb.Name, "same name");
            Assert.That(ReferenceEquals(pa, a.Politics.AddPracticeTown(a)), "only one");
            var home = a.Politics.PlayerHome;
            int d2 = WorldPolitics.Distance2(pa, home.Cell.X, home.Cell.Y);
            Assert.That(d2 <= 8 * 8 * 2, "close to home");
            Assert.That(!a.Politics.InPlayerRealm(pa) && pa.IsIndependent, "free");
            Assert.That(!a.Map.IsWater(pa.Cell.X, pa.Cell.Y) && a.Map.Terrain(pa.Cell.X, pa.Cell.Y) != MapTerrain.Mountains, "on open land");
            var defenders = SettlementSite.Defenders(pa);
            Assert.Equal(SettlementSite.PracticeDefenders, defenders.Sum(g => g.Strength), "a handful of watchmen");
            Assert.That(!(a.Expeditions.CanLaunch(pa.Id, new int[0]).Reason ?? "").StartsWith("Too far"), "in range");
        }

        [Test]
        public static void DirectionsFollowTheMap()
        {
            Assert.Equal("north", Tutorial.Direction(0, -3), "rows run north to south");
            Assert.Equal("south-east", Tutorial.Direction(4, 4), "south-east");
            Assert.Equal("west", Tutorial.Direction(-5, 1), "west");
        }

        [Test]
        public static void EveryStepPointsAtARealPlace()
        {
            string[] windows = { "Build", "Food", "Army", "Map", "Resources" };
            string[] groups = { "Roads", "Housing", "Farms & food", "Town services" };
            foreach (var s in Tutorial.Steps)
            {
                Assert.That(s.Window == null || windows.Contains(s.Window), s.Title + ": dock button " + s.Window);
                Assert.That(s.BuildGroup == null || (s.Window == "Build" && groups.Contains(s.BuildGroup)), s.Title + ": build group " + s.BuildGroup);
                Assert.That(s.Goal != TutorialGoal.OpenWindow || s.Window != null, s.Title + ": names its window");
                Assert.That(s.Text.Length < 520, s.Title + ": short enough for a phone card");
            }
            Assert.Equal(TutorialGoal.Next, Tutorial.Steps[Tutorial.Steps.Count - 1].Goal, "ends on a card");
        }
    }
}
