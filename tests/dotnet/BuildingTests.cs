using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Tests
{
    /// <summary>Work package 1.4, first slice: placing and demolishing buildings through commands.</summary>
    public static class BuildingTests
    {
        private static Simulation NewGame(ulong seed = 42)
        {
            var world = WorldFactory.Create(seed);
            world.BuildingTypes.Register(new BuildingType("house", 1, "residential"));
            world.BuildingTypes.Register(new BuildingType("villa", 2, "residential"));
            world.BuildingTypes.Register(new BuildingType("forum", 3, "civic"));
            return new Simulation(world);
        }

        /// <summary>Finds a buildable spot for a footprint near the start site.</summary>
        private static TileCoord FreeSpot(World world, string typeId)
        {
            world.BuildingTypes.TryGet(typeId, out var type);
            var s = world.Terrain.StartSite;
            for (int r = 0; r < 40; r++)
                for (int y = s.Y - r; y <= s.Y + r; y++)
                    for (int x = s.X - r; x <= s.X + r; x++)
                        if (world.Buildings.CanPlace(type, x, y).Accepted) return new TileCoord(x, y);
            throw new AssertionException("no free spot for " + typeId);
        }

        [Test]
        public static void PlacedBuildingAppearsAtTheNextTick()
        {
            var sim = NewGame();
            var spot = FreeSpot(sim.World, "villa");
            TestRoads.Beside(sim, spot, 2);
            var result = sim.Submit(new PlaceBuildingCommand("villa", spot, 1));
            Assert.That(result.Accepted, "accepted: " + result);
            Assert.Equal(0, sim.World.Buildings.Count, "not before the tick boundary");
            sim.Tick();
            Assert.Equal(1, sim.World.Buildings.Count, "built");
            var b = sim.World.Buildings.All[0];
            Assert.Equal(1, b.Rotation, "rotation");
            for (int y = spot.Y; y < spot.Y + 2; y++)
                for (int x = spot.X; x < spot.X + 2; x++)
                {
                    Assert.That(sim.World.Buildings.At(x, y) == b, $"covers {x},{y}");
                    Assert.Equal(0, sim.World.Terrain.Trees(x, y), "trees cleared");
                }
            Assert.That(sim.World.Buildings.At(spot.X + 2, spot.Y) != b, "not beyond its footprint");
        }

        [Test]
        public static void BuildingsCannotOverlap()
        {
            var sim = NewGame();
            var spot = FreeSpot(sim.World, "forum");
            TestRoads.Beside(sim, spot, 3);
            Assert.That(sim.Submit(new PlaceBuildingCommand("forum", spot)).Accepted, "first");
            // Both pass the submit check (the forum isn't built yet); the second loses at the tick boundary.
            var corner = new TileCoord(spot.X + 2, spot.Y + 2);
            Assert.That(sim.Submit(new BuildRoadCommand(new[] { new TileCoord(spot.X + 3, spot.Y + 2) })).Accepted, "a road by the house");
            Assert.That(sim.Submit(new PlaceBuildingCommand("house", corner)).Accepted, "second submitted");
            sim.Tick();
            Assert.Equal(1, sim.World.Buildings.Count, "only the forum");
            Assert.That(!sim.History[3].Result.Accepted, "house rejected on apply");
            Assert.That(!sim.Submit(new PlaceBuildingCommand("house", corner)).Accepted, "now rejected at once");
        }

        [Test]
        public static void WaterMountainsSteepGroundAndTheMapEdgeAreRejected()
        {
            var sim = NewGame();
            var map = sim.World.Terrain;
            sim.World.BuildingTypes.TryGet("house", out var house);
            sim.World.BuildingTypes.TryGet("forum", out var forum);
            bool water = false, mountain = false;
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                {
                    var r = sim.World.Buildings.CanPlace(house, x, y);
                    if (map.IsWater(x, y)) { Assert.That(!r.Accepted, "water"); water = true; }
                    else if (map.IsMountain(x, y)) { Assert.That(!r.Accepted, "mountain"); mountain = true; }
                    else if (map.Spread(x, y) > BuildingRegistry.MaxSlope) Assert.That(!r.Accepted, "steep");
                    else Assert.That(r.Accepted, $"flat dry land at {x},{y}: {r}");
                }
            Assert.That(water && mountain, "the test map has water and mountains");
            Assert.That(!sim.World.Buildings.CanPlace(forum, map.Width - 2, 5).Accepted, "footprint off the edge");
            Assert.That(!sim.World.Buildings.CanPlace(house, -1, 0).Accepted, "negative");
            Assert.That(!sim.Submit(new PlaceBuildingCommand("nope", new TileCoord(1, 1))).Accepted, "unknown type");
        }

        [Test]
        public static void DemolishFreesTheFootprint()
        {
            var sim = NewGame();
            var spot = FreeSpot(sim.World, "villa");
            TestRoads.Beside(sim, spot, 2);
            sim.Submit(new PlaceBuildingCommand("villa", spot));
            sim.Tick();
            int rev = sim.World.Buildings.Revision;
            var empty = new TileCoord(spot.X + 2, spot.Y);
            Assert.That(sim.World.Buildings.At(empty.X, empty.Y) == null && !sim.Submit(new DemolishCommand(empty)).Accepted, "nothing to demolish next door");
            Assert.That(sim.Submit(new DemolishCommand(new TileCoord(spot.X + 1, spot.Y + 1))).Accepted, "demolish");
            sim.Tick();
            Assert.Equal(0, sim.World.Buildings.Count, "gone");
            Assert.That(sim.World.Buildings.Revision != rev, "revision moved");
            Assert.That(sim.World.Buildings.CanPlace(Type(sim, "villa"), spot.X, spot.Y).Accepted, "free again");
        }

        [Test]
        public static void SameCommandsGiveTheSameTown()
        {
            string Run()
            {
                var sim = NewGame(7);
                var a = FreeSpot(sim.World, "villa");
                TestRoads.Beside(sim, a, 2);
                sim.Submit(new PlaceBuildingCommand("villa", a, 2));
                sim.RunDays(3);
                var b = FreeSpot(sim.World, "house");
                TestRoads.Beside(sim, b, 1);
                sim.Submit(new PlaceBuildingCommand("house", b, 3));
                sim.RunDays(3);
                var sb = new System.Text.StringBuilder();
                foreach (var x in sim.World.Buildings.All) sb.Append($"{x.Id}:{x.Type.Id}@{x.Origin}r{x.Rotation}h{x.BaseHeight};");
                return sb + sim.World.Terrain.ComputeHash().ToString();
            }
            Assert.Equal(Run(), Run(), "replay");
        }

        private static BuildingType Type(Simulation sim, string id) { sim.World.BuildingTypes.TryGet(id, out var t); return t; }
    }
}
