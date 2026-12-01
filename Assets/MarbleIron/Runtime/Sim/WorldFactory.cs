namespace MarbleIron.Sim
{
    /// <summary>Builds a new campaign world from a seed. The single entry point for new games.</summary>
    public static class WorldFactory
    {
        public static World Create(ulong seed) => new World(seed);
    }
}
