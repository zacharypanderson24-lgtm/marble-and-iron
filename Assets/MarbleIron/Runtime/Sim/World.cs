using MarbleIron.Core;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim
{
    /// <summary>
    /// All persistent simulation state for one campaign. Presentation reads it (and its change stamps)
    /// but never writes it: changes go through <see cref="ICommand"/>s and scheduled tasks.
    /// </summary>
    public sealed class World
    {
        /// <summary>The campaign seed. Every procedural result is derived from it.</summary>
        public ulong Seed { get; }

        /// <summary>The day the next tick will simulate.</summary>
        public GameDate Date { get; internal set; }

        /// <summary>Number of ticks simulated. Presentation compares it to see whether anything changed.</summary>
        public long Revision { get; internal set; }

        /// <summary>The local map of the player's settlement. Null only in bare test worlds.</summary>
        public TerrainMap Terrain { get; }

        public World(ulong seed, TerrainMap terrain = null)
        {
            Seed = seed;
            Date = GameDate.Start;
            Terrain = terrain;
        }

        /// <summary>A random stream for one subsystem, derived only from the seed and the stream id.</summary>
        public Pcg32 Random(ulong stream) => new Pcg32(Seed, stream);
    }
}
