namespace MarbleIron.Core
{
    /// <summary>
    /// PCG32 (XSH-RR) pseudo-random generator. Deterministic across platforms and runtimes,
    /// so the same seed always produces the same sequence in Unity, in dotnet tests and on device.
    /// Never use UnityEngine.Random or System.Random inside simulation code.
    /// </summary>
    public sealed class Pcg32
    {
        private ulong _state;
        private readonly ulong _inc;

        /// <param name="seed">Starting seed.</param>
        /// <param name="stream">Stream id. Different streams with the same seed give independent sequences.</param>
        public Pcg32(ulong seed, ulong stream = 0x5851F42D4C957F2DUL)
        {
            _state = 0UL;
            _inc = (stream << 1) | 1UL;
            NextUInt();
            _state += seed;
            NextUInt();
        }

        public uint NextUInt()
        {
            ulong old = _state;
            _state = unchecked(old * 6364136223846793005UL + _inc);
            uint xorShifted = (uint)(((old >> 18) ^ old) >> 27);
            int rot = (int)(old >> 59);
            return (xorShifted >> rot) | (xorShifted << ((-rot) & 31));
        }

        /// <summary>Uniform integer in [0, exclusiveMax) without modulo bias.</summary>
        public int NextInt(int exclusiveMax)
        {
            if (exclusiveMax <= 0) throw new System.ArgumentOutOfRangeException(nameof(exclusiveMax));
            uint bound = (uint)exclusiveMax;
            uint threshold = (uint)((0x100000000UL - bound) % bound);
            while (true)
            {
                uint r = NextUInt();
                if (r >= threshold) return (int)(r % bound);
            }
        }

        /// <summary>Uniform double in [0, 1).</summary>
        public double NextDouble() => NextUInt() * (1.0 / 4294967296.0);

        public T Pick<T>(System.Collections.Generic.IReadOnlyList<T> items) => items[NextInt(items.Count)];
    }

    /// <summary>Stable 64-bit hashing helpers (SplitMix64). Results never change between versions.</summary>
    public static class StableHash
    {
        public static ulong Mix(ulong x)
        {
            unchecked
            {
                x += 0x9E3779B97F4A7C15UL;
                x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
                x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
                return x ^ (x >> 31);
            }
        }

        public static ulong Combine(ulong a, ulong b) => Mix(a ^ Mix(b));

        /// <summary>FNV-1a over UTF-16 code units, then mixed. Stable for persistence and cache keys.</summary>
        public static ulong OfString(string s)
        {
            unchecked
            {
                ulong h = 14695981039346656037UL;
                if (s != null)
                    foreach (char c in s) { h ^= c; h *= 1099511628211UL; }
                return Mix(h);
            }
        }
    }

    /// <summary>Named random streams, one per subsystem, so adding a feature never reshuffles another.</summary>
    public static class RandomStreams
    {
        public const ulong WorldGen = 1;
        public const ulong Events = 2;
        public const ulong Characters = 3;
        public const ulong PortraitIdentity = 4;
        public const ulong PortraitWardrobe = 5;
        public const ulong Combat = 6;
        public const ulong Housing = 7;
        public const ulong Farming = 8;
        public const ulong Deposits = 9;
        // 10 is claimed by food.
        public const ulong Forestry = 11;
        /// <summary>The greater world map (D32). 16 leaves room for other subsystems' streams.</summary>
        public const ulong WorldMap = 16;
        /// <summary>Settlements and realms on the world map (D35).</summary>
        public const ulong WorldPolitics = 17;
        /// <summary>Caravans and ships: bandits, pirates and storms (D40, D41).</summary>
        public const ulong Trade = 18;
        /// <summary>Rival realms: when they go to war, march, raid and besiege (D51).</summary>
        public const ulong Rivals = 19;
        /// <summary>Tributary settlements of your realm: unrest, governors' loyalty and revolts (D52).</summary>
        public const ulong Provinces = 20;
    }
}
