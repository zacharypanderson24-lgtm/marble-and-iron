using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Tests
{
    /// <summary>Every placed building needs a road beside it (D48): helpers that lay one, or take it away again.</summary>
    internal static class TestRoads
    {
        /// <summary>
        /// Orders one road tile touching the <paramref name="f"/>×<paramref name="f"/> footprint at <paramref name="o"/>:
        /// the tile just before its first corner on the −y side first, then the rest of the ring. Returns the tile.
        /// </summary>
        internal static TileCoord Beside(Simulation sim, TileCoord o, int f)
        {
            var w = sim.World;
            foreach (var t in Ring(o, f))
            {
                if (!w.Terrain.InBounds(t.X, t.Y) || w.Roads.Has(t.X, t.Y)) continue;
                if (sim.Submit(new BuildRoadCommand(new[] { t })).Accepted) return t;
            }
            throw new AssertionException($"no road fits beside {o}");
        }

        /// <summary>Demolishes every road touching the footprint and ticks, so the building stands without one.</summary>
        internal static void Cut(Simulation sim, TileCoord o, int f)
        {
            foreach (var t in Ring(o, f))
                if (sim.World.Roads.Has(t.X, t.Y)) Assert.That(sim.Submit(new DemolishCommand(t)).Accepted, "road demolished");
            sim.Tick();
        }

        private static System.Collections.Generic.IEnumerable<TileCoord> Ring(TileCoord o, int f)
        {
            for (int x = o.X; x < o.X + f; x++) yield return new TileCoord(x, o.Y - 1);
            for (int x = o.X; x < o.X + f; x++) yield return new TileCoord(x, o.Y + f);
            for (int y = o.Y; y < o.Y + f; y++) yield return new TileCoord(o.X - 1, y);
            for (int y = o.Y; y < o.Y + f; y++) yield return new TileCoord(o.X + f, y);
            yield return new TileCoord(o.X - 1, o.Y - 1); yield return new TileCoord(o.X + f, o.Y - 1);
            yield return new TileCoord(o.X - 1, o.Y + f); yield return new TileCoord(o.X + f, o.Y + f);
        }
    }
}
