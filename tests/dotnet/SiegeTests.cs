using System.Linq;
using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Combat;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Military;
using MarbleIron.Sim.Tech;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Tests
{
    /// <summary>D45: sieges that hold ground on the settlement map.</summary>
    public static class SiegeTests
    {
        private const int Ring = 7;

        private static (Simulation sim, TileCoord centre) Town(bool walls)
        {
            var w = WorldFactory.Create(42);
            w.BuildingTypes.Register(new BuildingType(Army.HeadquartersId, 3, "defence"));
            var sim = new Simulation(w);
            var corner = HousingTests.FlatSquare(w, 2 * Ring + 5);
            var c = new TileCoord(corner.X + Ring + 2, corner.Y + Ring + 2);
            TestRoads.Beside(sim, new TileCoord(c.X - 1, c.Y - 1), 3);
                Assert.That(sim.Submit(new PlaceBuildingCommand(Army.HeadquartersId, new TileCoord(c.X - 1, c.Y - 1))).Accepted, "headquarters");
            if (walls)
            {
                w.Research.Grant(TechId.Earthworks);
                var a = new TileCoord(c.X - Ring, c.Y - Ring);
                var b = new TileCoord(c.X + Ring, c.Y + Ring);
                foreach (var (f, t) in new[] { (a, new TileCoord(b.X, a.Y)), (new TileCoord(b.X, a.Y), b), (b, new TileCoord(a.X, b.Y)), (new TileCoord(a.X, b.Y), a) })
                    Assert.That(sim.Submit(new BuildWallCommand(RoadMap.Path(f, t), WallKind.Palisade)).Accepted, "wall");
            }
            sim.Tick();
            w.Army.PeopleOverride = 1500;
            w.Stockpile.Add(ResourceKind.GoldMetal, 3000);
            return (sim, c);
        }

        private static TileCoord AnyEnemyTile(World w, bool open)
        {
            var map = w.Terrain;
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                    if (w.Control.EnemyHeld(x, y) && (!open || (w.Buildings.At(x, y) == null && !w.Roads.Has(x, y) && !map.IsWater(x, y) && !map.IsMountain(x, y))))
                        return new TileCoord(x, y);
            return new TileCoord(-1, -1);
        }

        [Test]
        public static void TheBesiegersHoldGroundWhereYouCanDoNothing()
        {
            var (sim, c) = Town(walls: false);
            var w = sim.World;
            Assert.That(sim.Submit(new StartSiegeCommand()).Accepted, "siege");
            sim.Tick();
            Assert.That(w.Siege != null && w.Control.EnemyCount > 0, "they hold their camp");
            Assert.That(w.Control.EnemyHeld(w.Siege.Camp.X, w.Siege.Camp.Y), "the camp is theirs");
            Assert.That(!w.Control.EnemyHeld(c.X, c.Y), "the heart is still yours");

            var t = AnyEnemyTile(w, open: true);
            Assert.That(t.X >= 0, "open enemy ground");
            var road = sim.Submit(new BuildRoadCommand(new[] { t }));
            Assert.That(!road.Accepted && road.Reason == ControlMap.HeldReason, "no roads there: " + road.Reason);
            var zone = sim.Submit(new ZoneCommand(t, t, ZoneKind.LowDensityHousing, 1));
            Assert.That(!zone.Accepted, "no zoning there");
            Assert.That(!w.Buildings.CanPlace(new BuildingType("probe", 1, "x"), t.X, t.Y).Accepted, "no building there");
            Assert.That(!sim.Submit(new DemolishCommand(t)).Accepted, "no demolishing there");
            Assert.That(!sim.Submit(new StartSiegeCommand()).Accepted, "one siege at a time");
        }

        [Test]
        public static void SiegeLinesCreepForwardButNotThroughWalls()
        {
            var (sim, c) = Town(walls: true);
            var w = sim.World;
            sim.Submit(new StartSiegeCommand());
            sim.Tick();
            int start = w.Control.EnemyCount;
            sim.RunDays(25);   // before the first assault
            Assert.That(w.Battle == null, "no assault yet");
            Assert.That(w.Control.EnemyCount > start, $"the lines moved forward: {start} -> {w.Control.EnemyCount}");
            for (int y = c.Y - Ring + 1; y < c.Y + Ring; y++)
                for (int x = c.X - Ring + 1; x < c.X + Ring; x++)
                    Assert.That(!w.Control.EnemyHeld(x, y), $"inside the walls is still yours: {x},{y}");
        }

        [Test]
        public static void AnAssaultComesAndRedrawsTheLines()
        {
            var (sim, _) = Town(walls: true);
            var w = sim.World;
            for (int i = 0; i < 4; i++) sim.Submit(new RaiseFormationCommand(i % 2 == 0 ? UnitKind.Militia : UnitKind.Slingers));
            sim.RunDays(150);
            sim.Submit(new StartSiegeCommand());
            int guard = 0;
            while (w.Battle == null && guard++ < 60) sim.Tick();
            Assert.That(w.Battle != null && w.Battle.Kind == BattleKind.Siege, "they storm the town");
            int men = w.Siege.Men;
            var b = w.Battle;
            while (!b.Finished) b.StepOnce();
            b.Close();
            if (w.Siege != null)
            {
                Assert.That(w.Siege.Men < men, "they lost men");
                Assert.That(w.Control.EnemyCount > 0, "they still hold ground");
            }
            else Assert.That(w.Control.EnemyCount == 0 && w.LastSiegeEnded != null, "over, and the ground is yours: " + w.LastSiegeEnded);
        }

        [Test]
        public static void TakingTheCampBreaksTheSiege()
        {
            var (sim, c) = Town(walls: false);
            var w = sim.World;
            w.Army.PeopleOverride = 4000;
            for (int i = 0; i < 8; i++) sim.Submit(new RaiseFormationCommand(UnitKind.Militia));
            sim.RunDays(400);
            foreach (var f in w.Army.Formations) f.Morale = 60;   // this bare test town has no farms, so the men went hungry
            sim.Submit(new StartSiegeCommand());
            sim.Tick();
            // Weaken the besiegers so the sally can win.
            for (int i = 0; i < w.Siege.Force.Count; i++) { var f = w.Siege.Force[i]; w.Siege.Force[i] = new GroupSpec(f.Name, f.Kind, System.Math.Max(5, f.Strength / 6), 30, 0); }
            Assert.That(sim.Submit(new SallyCommand()).Accepted, "sally");
            sim.Tick();
            var b = w.Battle;
            Assert.That(b != null && b.Kind == BattleKind.Sally, "a sally");
            int step = 0;
            while (!b.Finished)
            {
                if (step++ % 20 == 0)
                    foreach (var g in b.Groups) if (g.Side == Side.Attackers && g.Active) b.Command(g.Id, OrderKind.Advance, b.Heart);
                b.StepOnce();
            }
            b.Close();
            Assert.Equal(BattleOutcome.AttackersWon, b.Outcome, b.Summary);
            Assert.That(w.Siege == null, "the siege is broken");
            Assert.Equal(0, w.Control.EnemyCount, "all the ground is yours again");
        }

        [Test]
        public static void BesiegersLeaveWhenTheirSuppliesRunOut()
        {
            var (sim, _) = Town(walls: false);
            var w = sim.World;
            sim.Submit(new StartSiegeCommand());
            sim.Tick();
            w.Siege.SuppliesLeft = 3;
            w.Siege.NextAssaultIn = 99;
            sim.RunDays(5);
            Assert.That(w.Siege == null && w.Control.EnemyCount == 0, "they marched away: " + w.LastSiegeEnded);
        }

        [Test]
        public static void EnemyGroundStopsWork()
        {
            var (sim, _) = Town(walls: false);
            var w = sim.World;
            sim.Submit(new StartSiegeCommand());
            sim.Tick();
            var hq = w.Buildings.All.First(b => b.Type.Id == Army.HeadquartersId);
            Assert.That(w.Army.Works(hq.Id, 1) || w.Army.StaffingPercent < 100, "works at home");
            w.Control.Set(hq.Origin.X, hq.Origin.Y, true);
            Assert.That(!w.Army.Works(hq.Id, 1), "behind enemy lines it does nothing");
        }
    }
}
