using MarbleIron.Sim.Geography;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim
{
    /// <summary>Builds a new campaign world from a seed. The single entry point for new games.</summary>
    public static class WorldFactory
    {
        public static World Create(ulong seed, TerrainSettings terrain = null)
        {
            var local = TerrainGenerator.Generate(seed, terrain);
            // The greater world map comes from the same seed on its own stream; the settlement is placed on it to
            // match the local map's coast and river.
            return new World(seed, local, WorldMapGenerator.Generate(seed, local.Layout));
        }
    }
}
