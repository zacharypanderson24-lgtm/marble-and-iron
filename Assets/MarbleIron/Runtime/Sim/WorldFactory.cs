using MarbleIron.Sim.Geography;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim
{
    /// <summary>Builds a new campaign world from a seed. The single entry point for new games.</summary>
    public static class WorldFactory
    {
        public static World Create(ulong seed, TerrainSettings terrain = null)
        {
            // The greater world map comes from the same seed on its own stream. The settlement is placed on it to
            // match the local map's coast and river, then the local map takes the biome of that place (D32).
            var map = WorldMapGenerator.Generate(seed, TerrainGenerator.LayoutFor(seed));
            var climate = LocalClimate.At(map, map.PlayerSite.X, map.PlayerSite.Y);
            return new World(seed, TerrainGenerator.Generate(seed, terrain, climate), map);
        }
    }
}
