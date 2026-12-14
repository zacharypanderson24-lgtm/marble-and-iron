using System.Collections.Generic;
using MarbleIron.Core;

namespace MarbleIron.Sim.Geography
{
    /// <summary>Made-up classical-sounding place names (D32): a root of one or two syllables and an ending.</summary>
    public static class PlaceNames
    {
        internal static readonly string[] Onsets = { "", "", "b", "c", "d", "g", "l", "m", "n", "p", "r", "s", "t", "v", "th", "ph", "tr", "c", "s", "h", "z", "l", "m", "t" };
        internal static readonly string[] Vowels = { "a", "a", "e", "i", "o", "u", "a", "e", "o", "i", "ae", "ia", "au", "y" };
        internal static readonly string[] Codas = { "n", "r", "s", "l", "nt", "st", "m", "x", "rn", "n", "r", "s" };
        internal static readonly string[] CityEnds = { "um", "a", "os", "is", "on", "ae", "ium", "", "ia", "a", "eia", "ara", "us", "polis" };
        internal static readonly string[] RegionEnds = { "ia", "ica", "ene", "is", "itis", "ania", "aea", "onia", "ria" };


        public static string City(string root, Pcg32 rng) => Capital(Join(root, CityEnds[rng.NextInt(CityEnds.Length)]));
        public static string Land(string root, Pcg32 rng) => Capital(Join(root, RegionEnds[rng.NextInt(RegionEnds.Length)]));

        /// <summary>A city name not in <paramref name="used"/>, which it is then added to.</summary>
        public static string NewCity(Pcg32 rng, HashSet<string> used)
        {
            string name;
            do name = City(Root(rng), rng); while (!used.Add(name));
            return name;
        }

        public static string Root(Pcg32 rng)
        {
            int syll = rng.NextInt(100) < 65 ? 2 : 1;
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < syll; i++)
            {
                sb.Append(Onsets[rng.NextInt(Onsets.Length)]);
                sb.Append(Vowels[rng.NextInt(Vowels.Length)]);
                if (rng.NextInt(100) < (i < syll - 1 ? 45 : 60)) sb.Append(Codas[rng.NextInt(Codas.Length)]);
            }
            string s = sb.ToString();
            if (s.Length > 7) s = s.Substring(0, 7);
            return s.Length < 3 ? s + "r" + Vowels[rng.NextInt(5)] + "n" : s;
        }

        /// <summary>Joins a root and an ending, dropping a doubled vowel ("Tarsa" + "ia" → "Tarsia").</summary>
        private static string Join(string root, string end)
        {
            if (end.Length == 0) return root;
            while (root.Length > 2 && IsVowel(root[root.Length - 1]) && IsVowel(end[0])) root = root.Substring(0, root.Length - 1);
            return root + end;
        }

        private static bool IsVowel(char c) => "aeiouy".IndexOf(c) >= 0;
        private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

    }
}
