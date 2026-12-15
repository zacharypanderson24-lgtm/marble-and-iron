using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Tests
{
    /// <summary>Water for test streets (D50): an aqueduct along the street's road from a spring house at its head.</summary>
    internal static class TestWater
    {
        internal const string Spring = "civ_2x2_SpringHouse", Fountain = "civ_1x1_Fountain", Cistern = "civ_2x2_Cistern";

        internal static void Register(World w)
        {
            foreach (var (id, f) in new[] { (Spring, 2), (Fountain, 1), (Cistern, 2) })
                if (!w.BuildingTypes.TryGet(id, out _)) w.BuildingTypes.Register(new BuildingType(id, f, "civic"));
        }

        /// <summary>
        /// Lays an aqueduct on the road of a <see cref="HousingTests.Street"/> block (column at.X + 4) and stands a
        /// spring house at its head, touching the road's first tile. The spring is set down directly, skipping
        /// the river-or-mountain rule, which <see cref="WaterTests"/> checks on its own. Returns the spring house.
        /// </summary>
        internal static Building Aqueduct(Simulation sim, TileCoord at, int length = 9)
        {
            var w = sim.World;
            Register(w);
            Assert.That(sim.Submit(new BuildAqueductCommand(RoadMap.Path(new TileCoord(at.X + 4, at.Y), new TileCoord(at.X + 4, at.Y + length - 1)))).Accepted, "aqueduct");
            sim.Tick();
            w.BuildingTypes.TryGet(Spring, out var type);
            foreach (var o in new[] { new TileCoord(at.X + 5, at.Y - 2), new TileCoord(at.X + 2, at.Y - 2), new TileCoord(at.X + 5, at.Y - 1), new TileCoord(at.X + 2, at.Y - 1) })
                if (w.Buildings.CanPlace(type, o.X, o.Y).Accepted)
                {
                    var b = w.Buildings.Add(type, o.X, o.Y, 0);
                    Assert.That(w.Water.SpringWorks(b), "the spring house sends water");
                    return b;
                }
            throw new AssertionException("no room for a spring house at the street's head");
        }
    }
}
