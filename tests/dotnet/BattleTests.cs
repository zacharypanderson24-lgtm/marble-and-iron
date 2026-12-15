using System.Collections.Generic;
using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Combat;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Military;
using MarbleIron.Sim.Tech;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Tests
{
    /// <summary>D36 walls and D37 battles on the real map.</summary>
    public static class BattleTests
    {
        private const int Ring = 6;

        private static Simulation NewGame()
        {
            var world = WorldFactory.Create(42);
            world.BuildingTypes.Register(new BuildingType(Army.HeadquartersId, 3, "defence"));
            world.BuildingTypes.Register(new BuildingType(Army.ArmoryId, 2, "defence"));
            return new Simulation(world);
        }

        /// <summary>A square ring of walls of this kind round a flat centre, with an optional gate in the middle of the south side.</summary>
        private static TileCoord Town(Simulation sim, WallKind kind, bool gate)
        {
            var w = sim.World;
            var corner = HousingTests.FlatSquare(w, 2 * Ring + 9);
            var c = new TileCoord(corner.X + Ring + 4, corner.Y + Ring + 4);
            w.Research.Grant(WallMap.RequiredTech(kind) == TechId.None ? TechId.Earthworks : WallMap.RequiredTech(kind));
            var a = new TileCoord(c.X - Ring, c.Y - Ring);
            var b = new TileCoord(c.X + Ring, c.Y + Ring);
            Wall(sim, a, new TileCoord(b.X, a.Y), kind);
            Wall(sim, new TileCoord(b.X, a.Y), b, kind);
            Wall(sim, b, new TileCoord(a.X, b.Y), kind);
            Wall(sim, new TileCoord(a.X, b.Y), a, kind);
            if (gate) Wall(sim, new TileCoord(c.X, a.Y), new TileCoord(c.X, a.Y), WallKind.TimberGate);
            sim.Tick();
            return c;
        }

        private static void Wall(Simulation sim, TileCoord from, TileCoord to, WallKind kind)
        {
            var r = sim.Submit(new BuildWallCommand(RoadMap.Path(from, to), kind));
            Assert.That(r.Accepted, "wall: " + r.Reason);
        }

        private static Battle Field(Simulation sim, TileCoord heart, Side player = Side.Defenders)
        {
            sim.Tick();
            return new Battle(sim.World, BattleKind.Raid, player, heart);
        }

        [Test]
        public static void WallsJoinTheirNeighboursAndNeedTheirTechnology()
        {
            var sim = NewGame();
            var w = sim.World;
            var at = HousingTests.FlatSquare(w, 6);
            Wall(sim, at, new TileCoord(at.X + 4, at.Y), WallKind.Palisade);
            sim.Tick();
            Assert.Equal(5, w.Walls.Count, "five pieces");
            Assert.Equal("def_1x1_Palisade_10", w.Walls.ModelId(at.X + 2, at.Y, out _), "a straight run along x joins −x and +x");
            Assert.Equal("def_1x1_Palisade_08", w.Walls.ModelId(at.X, at.Y, out _), "the end joins one side");
            Assert.That(!sim.Submit(new BuildWallCommand(RoadMap.Path(new TileCoord(at.X, at.Y + 2), new TileCoord(at.X + 3, at.Y + 2)), WallKind.StoneWall)).Accepted, "stone walls need stone fortification");
            w.Research.Grant(TechId.StoneFortification);
            Assert.That(sim.Submit(new BuildWallCommand(RoadMap.Path(new TileCoord(at.X, at.Y + 2), new TileCoord(at.X + 3, at.Y + 2)), WallKind.StoneWall)).Accepted, "now they can");
            // Roads: gates only.
            var road = RoadMap.Path(new TileCoord(at.X, at.Y + 4), new TileCoord(at.X + 4, at.Y + 4));
            Assert.That(sim.Submit(new BuildRoadCommand(road)).Accepted, "road");
            sim.Tick();
            Assert.That(!new BuildWallCommand(new[] { new TileCoord(at.X + 2, at.Y + 4) }, WallKind.Palisade).Validate(w).Accepted, "no wall across a road");
            Wall(sim, new TileCoord(at.X + 2, at.Y + 4), new TileCoord(at.X + 2, at.Y + 4), WallKind.TimberGate);
            sim.Tick();
            Assert.Equal(WallKind.TimberGate, w.Walls.At(at.X + 2, at.Y + 4), "a gate on the road");
            Assert.That(!w.Buildings.CanPlace(new BuildingType("x", 1, "civic"), at.X + 1, at.Y).Accepted, "no building on a wall");
            Assert.That(sim.Submit(new DemolishCommand(at)).Accepted, "demolish a wall piece");
            sim.Tick();
            Assert.That(!w.Walls.Has(at.X, at.Y), "gone");
            // Damage stays until repaired, a little a day.
            w.Walls.Damage(at.X + 2, at.Y, 100);
            Assert.Equal(200, w.Walls.Hp(at.X + 2, at.Y), "damaged");
            sim.RunDays(20);
            Assert.Equal(WallMap.MaxHp(WallKind.Palisade), w.Walls.Hp(at.X + 2, at.Y), "repaired");
        }

        [Test]
        public static void AClosedRingKeepsOutMenWithoutLaddersAndADitchStopsEngines()
        {
            var sim = NewGame();
            var c = Town(sim, WallKind.Palisade, gate: false);
            var b = Field(sim, c);
            var outside = new TileCoord(c.X, c.Y - Ring - 4);
            var men = b.Add(Side.Attackers, new GroupSpec("men", UnitKind.Militia, 40, 60, 0), outside);
            var ladders = b.Add(Side.Attackers, new GroupSpec("ladders", UnitKind.Militia, 40, 60, 0, 0, SiegeEngine.Ladders), outside);
            var ram = b.Add(Side.Attackers, new GroupSpec("ram", UnitKind.Militia, 40, 60, 0, 0, SiegeEngine.Ram), outside);
            Assert.That(!b.CanReach(men, c), "a wall with no gate keeps men out");
            Assert.That(b.CanReach(ladders, c), "ladders go over it");
            Assert.That(!b.CanReach(ram, c), "a ram can't go over a wall");
            var inside = b.Add(Side.Defenders, new GroupSpec("guard", UnitKind.Militia, 40, 60, 0), c);
            Assert.That(b.CanReach(inside, outside), "defenders go out over their own walls");

            var sim2 = NewGame();
            var c2 = Town(sim2, WallKind.Ditch, gate: false);
            var b2 = Field(sim2, c2);
            var o2 = new TileCoord(c2.X, c2.Y - Ring - 4);
            var men2 = b2.Add(Side.Attackers, new GroupSpec("men", UnitKind.Militia, 40, 60, 0), o2);
            var ram2 = b2.Add(Side.Attackers, new GroupSpec("ram", UnitKind.Militia, 40, 60, 0, 0, SiegeEngine.Ram), o2);
            Assert.That(b2.CanReach(men2, c2), "men scramble through a ditch");
            Assert.That(!b2.CanReach(ram2, c2), "engines can't cross a ditch");
        }

        [Test]
        public static void ARamBattersTheGateInAndMenFollow()
        {
            int RunAt(bool ram, out int gateHp, out bool inside)
            {
                var sim = NewGame();
                var c = Town(sim, WallKind.Palisade, gate: true);
                var b = Field(sim, c, Side.Attackers);
                var g = b.Add(Side.Attackers, new GroupSpec("assault", UnitKind.HeavyInfantry, 60, 70, 0, 0, ram ? SiegeEngine.Ram : (SiegeEngine?)null), new TileCoord(c.X, c.Y - Ring - 5));
                b.Add(Side.Defenders, new GroupSpec("far guard", UnitKind.Militia, 20, 90, 0), new TileCoord(c.X + Ring - 2, c.Y + Ring - 2));
                b.Command(g.Id, OrderKind.Advance, c);
                int steps = 0;
                var gate = new TileCoord(c.X, c.Y - Ring);
                while (b.WallHp(gate.X, gate.Y) > 0 && steps < 400) { b.StepOnce(); steps++; }
                for (int i = 0; i < 30; i++) b.StepOnce();
                gateHp = b.WallHp(gate.X, gate.Y);
                inside = System.Math.Abs(g.Tile.X - c.X) < Ring && System.Math.Abs(g.Tile.Y - c.Y) < Ring;
                return steps;
            }
            int withRam = RunAt(true, out int hp1, out bool in1);
            int byHand = RunAt(false, out int hp2, out bool in2);
            Assert.Equal(0, hp1, "the ram broke the gate");
            Assert.That(in1, "and the men went in");
            Assert.That(withRam < byHand, $"a ram is faster than axes: {withRam} vs {byHand} steps");
        }

        [Test]
        public static void LaddersPutMenOnTheWallAndInside()
        {
            var sim = NewGame();
            var c = Town(sim, WallKind.Palisade, gate: false);
            var b = Field(sim, c, Side.Attackers);
            var g = b.Add(Side.Attackers, new GroupSpec("escalade", UnitKind.Militia, 50, 70, 0, 0, SiegeEngine.Ladders), new TileCoord(c.X, c.Y - Ring - 4));
            b.Add(Side.Defenders, new GroupSpec("far guard", UnitKind.Militia, 10, 90, 0), new TileCoord(c.X + Ring - 2, c.Y + Ring - 2));
            b.Command(g.Id, OrderKind.Advance, c);
            bool onWall = false;
            for (int i = 0; i < 200 && !b.Finished; i++)
            {
                b.StepOnce();
                if (b.IsRaised(g.Tile.X, g.Tile.Y)) onWall = true;
            }
            Assert.That(onWall, "climbed onto the wall");
            Assert.That(System.Math.Abs(g.Tile.X - c.X) < Ring && System.Math.Abs(g.Tile.Y - c.Y) < Ring, "and down inside: " + g.Tile);
        }

        [Test]
        public static void OpenFieldFightsAreDeterministicAndEndInARout()
        {
            string Run()
            {
                var sim = NewGame();
                var at = HousingTests.FlatSquare(sim.World, 12);
                var b = Field(sim, new TileCoord(at.X + 6, at.Y + 10));
                b.SetEntry(new TileCoord(at.X + 6, at.Y));
                var a = b.Add(Side.Attackers, new GroupSpec("a", UnitKind.Militia, 80, 60, 0), new TileCoord(at.X + 6, at.Y + 2));
                var d = b.Add(Side.Defenders, new GroupSpec("d", UnitKind.Spearmen, 60, 60, 0), new TileCoord(at.X + 6, at.Y + 9));
                b.RunToEnd();
                Assert.That(b.Finished, "a result");
                Assert.That(a.StartStrength > a.Strength && d.StartStrength > d.Strength, "both sides lost men");
                return $"{b.Outcome} {b.Step} {a.Strength} {d.Strength}";
            }
            string first = Run();
            Assert.Equal(first, Run(), "same battle, same result");
        }

        [Test]
        public static void BoilingOilMakesTheGateCostly()
        {
            int Losses(bool oil)
            {
                var sim = NewGame();
                var c = Town(sim, WallKind.Palisade, gate: true);
                if (oil) sim.World.Research.Grant(TechId.BoilingOil);
                var b = Field(sim, c, Side.Attackers);
                var g = b.Add(Side.Attackers, new GroupSpec("assault", UnitKind.Militia, 80, 90, 0), new TileCoord(c.X, c.Y - Ring - 2));
                // A defender on the wall beside the gate.
                b.Add(Side.Defenders, new GroupSpec("wall guard", UnitKind.Militia, 30, 90, 0), new TileCoord(c.X + 1, c.Y - Ring));
                b.Command(g.Id, OrderKind.Advance, c);
                for (int i = 0; i < 40; i++) b.StepOnce();
                return g.StartStrength - g.Strength;
            }
            int without = Losses(false), with = Losses(true);
            Assert.That(with > without, $"boiling oil kills men at the gate: {with} vs {without}");
        }

        [Test]
        public static void ARaidIsFoughtToTheEndAndWrittenBack()
        {
            var sim = NewGame();
            var w = sim.World;
            var c = Town(sim, WallKind.Palisade, gate: true);
            w.Army.PeopleOverride = 400;
            Assert.That(sim.Submit(new RaiseFormationCommand(UnitKind.Militia)).Accepted, "militia");
            sim.RunDays(50);
            int gold = w.Stockpile.Amount(ResourceKind.GoldMetal);
            Assert.That(sim.Submit(new StartRaidCommand()).Accepted, "raid");
            sim.Tick();
            var b = w.Battle;
            Assert.That(b != null, "a battle is on");
            int day = w.Date.Day;
            sim.Tick();
            Assert.Equal(day, w.Date.Day, "the city's days stand still during a battle");
            Assert.That(b.ActiveCount(Side.Attackers) > 0 && b.ActiveCount(Side.Defenders) > 0, "both sides on the field");
            var map = w.Terrain;
            while (!b.Finished)
            {
                b.StepOnce();
                foreach (var g in b.Groups)
                    if (!g.Gone) Assert.That(TerrainMovement.IsPassable(map, g.Tile.X, g.Tile.Y) && w.Buildings.At(g.Tile.X, g.Tile.Y) == null,
                        $"{g.Name} never stands on a mountain, river, sea or building: {g.Tile}");
            }
            Assert.That(b.Applied, "written back");
            Assert.That(b.FieldsComputed < 400, "flow fields are shared: " + b.FieldsComputed);
            var f = w.Army.Formations[0];
            var bg = b.Groups[0];
            if (b.Outcome == BattleOutcome.AttackersWon) Assert.That(w.Stockpile.Amount(ResourceKind.GoldMetal) < gold, "raiders took gold");
            b.Close();
            Assert.That(w.Battle == null, "closed");
            sim.Tick();
            Assert.Equal(day + 1, w.Date.Day, "days run again");
            Assert.That(f.Experience > 0, "the defenders gained experience");
        }

        [Test]
        public static void TheSiegeExerciseCostsNoLives()
        {
            var sim = NewGame();
            var w = sim.World;
            Town(sim, WallKind.Palisade, gate: true);
            w.Army.PeopleOverride = 600;
            Assert.That(!sim.Submit(new StartAssaultCommand(Edge.South)).Accepted, "needs troops");
            sim.Submit(new RaiseFormationCommand(UnitKind.Militia));
            sim.RunDays(50);
            w.Stockpile.Add(ResourceKind.Planks, 20);
            sim.Submit(new BuildSiegeEngineCommand(SiegeEngine.Ladders));
            sim.RunDays(5);
            Assert.Equal(1, w.Army.SiegeTrain(SiegeEngine.Ladders), "ladders ready");
            int strength = w.Army.Soldiers;
            Assert.That(sim.Submit(new StartAssaultCommand(Edge.South)).Accepted, "assault");
            sim.Tick();
            var b = w.Battle;
            Assert.Equal(Side.Attackers, b.PlayerSide, "the player attacks");
            bool hasLadders = false;
            foreach (var g in b.Groups) if (g.Side == Side.Attackers && g.HasEngine && g.Engine == SiegeEngine.Ladders) hasLadders = true;
            Assert.That(hasLadders, "the siege train came along");
            foreach (var g in b.Groups) if (g.Side == Side.Attackers) b.Command(g.Id, OrderKind.Advance, b.Heart);
            b.RunToEnd();
            b.Close();
            Assert.Equal(strength, w.Army.Soldiers, "nobody really died");
            Assert.That(w.Army.Formations[0].Experience >= 3, "experience from the exercise");
        }

        /// <summary>Balance guard: the same raid on the same town costs fewer lives behind a palisade with gates.</summary>
        [Test]
        public static void WallsCutTheCostOfARaid()
        {
            int Lost(bool walls)
            {
                var sim = NewGame();
                var w = sim.World;
                TileCoord c;
                if (walls) c = Town(sim, WallKind.Palisade, gate: true);
                else { var corner = HousingTests.FlatSquare(w, 2 * Ring + 9); c = new TileCoord(corner.X + Ring + 4, corner.Y + Ring + 4); }
                TestRoads.Beside(sim, new TileCoord(c.X - 1, c.Y - 1), 3);
                Assert.That(sim.Submit(new PlaceBuildingCommand(Army.HeadquartersId, new TileCoord(c.X - 1, c.Y - 1))).Accepted, "headquarters");
                w.Army.PeopleOverride = 1500;
                for (int i = 0; i < 6; i++) sim.Submit(new RaiseFormationCommand(i % 2 == 0 ? UnitKind.Militia : UnitKind.Slingers));
                sim.RunDays(100);
                Assert.That(sim.Submit(new StartRaidCommand()).Accepted, "raid");
                sim.Tick();
                var b = w.Battle;
                while (!b.Finished) b.StepOnce();
                int lost = 0;
                foreach (var g in b.Groups) if (g.Side == Side.Defenders) lost += g.StartStrength - g.Strength;
                return lost;
            }
            int open = Lost(false), walled = Lost(true);
            Assert.That(walled < open, $"walls save lives: {walled} lost behind walls vs {open} in the open");
        }
    }
}
