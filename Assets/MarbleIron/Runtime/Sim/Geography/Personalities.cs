using MarbleIron.Core;

namespace MarbleIron.Sim.Geography
{
    /// <summary>
    /// What drives a settlement's rulers (D51, owner 2026-12-15: "several different personalities for other towns so
    /// that some are aggressive conquerors, some are traders, etc."). A realm acts by its capital's personality: it
    /// decides whether the realm raids, besieges, trades, grows or keeps to itself, and how it feels about you.
    /// Shared with governors (D52), who may carry one into a revolt.
    /// </summary>
    public enum Personality : byte
    {
        /// <summary>Wants land: subjugates neighbours, besieges you to take your towns.</summary>
        Conqueror = 0,
        /// <summary>Wants plunder: raids for gold and food, holds no ground, can be paid off.</summary>
        Raider = 1,
        /// <summary>Wants trade: friendly, low tariffs, sends merchants while at peace, slow to fight.</summary>
        Trader = 2,
        /// <summary>Wants to grow: founds villages, builds up, defends hard but seldom attacks.</summary>
        Builder = 3,
        /// <summary>Keeps to its gods and itself: rarely acts, slow to anger and slow to forget.</summary>
        Devout = 4,
        /// <summary>Friendly while you are strong, strikes when you are weak, breaks its word.</summary>
        Schemer = 5,
    }

    /// <summary>How strongly a personality leans each way, 0 (not at all) to 10.</summary>
    public readonly struct PersonalityTraits
    {
        /// <summary>Readiness to go to war and to attack while at war.</summary>
        public readonly int Aggression;
        /// <summary>Hunger for more: land, villages, tributaries.</summary>
        public readonly int Ambition;
        /// <summary>Love of trade and coin.</summary>
        public readonly int Commerce;
        /// <summary>Keeping its word: treaties, alliances, and (for governors) staying loyal.</summary>
        public readonly int Loyalty;

        public PersonalityTraits(int aggression, int ambition, int commerce, int loyalty)
        {
            Aggression = aggression; Ambition = ambition; Commerce = commerce; Loyalty = loyalty;
        }
    }

    /// <summary>Names, descriptions and traits of each <see cref="Personality"/>. Every number is PROVISIONAL.</summary>
    public static class Personalities
    {
        public const int Count = 6;

        public static readonly Personality[] All =
        {
            Personality.Conqueror, Personality.Raider, Personality.Trader, Personality.Builder, Personality.Devout, Personality.Schemer,
        };

        public static PersonalityTraits Traits(Personality p) => p switch
        {
            Personality.Conqueror => new PersonalityTraits(8, 9, 2, 4),
            Personality.Raider => new PersonalityTraits(9, 3, 1, 2),
            Personality.Trader => new PersonalityTraits(2, 5, 10, 6),
            Personality.Builder => new PersonalityTraits(2, 8, 5, 7),
            Personality.Devout => new PersonalityTraits(3, 2, 3, 9),
            _ => new PersonalityTraits(5, 8, 6, 1),   // Schemer
        };

        public static string Name(Personality p) => p switch
        {
            Personality.Conqueror => "Conquerors",
            Personality.Raider => "Raiders",
            Personality.Trader => "Traders",
            Personality.Builder => "Builders",
            Personality.Devout => "Devout",
            _ => "Schemers",
        };

        public static string Blurb(Personality p) => p switch
        {
            Personality.Conqueror => "Hungry for land: they subjugate their neighbours and will march on you to take your towns.",
            Personality.Raider => "Live by plunder: they raid for gold and food and can be paid to go away.",
            Personality.Trader => "Merchants first: friendly, light tariffs, and their traders bring coin while there is peace.",
            Personality.Builder => "Busy growing: they found villages and build up, and seldom start a war.",
            Personality.Devout => "Keep to their temples: hard to provoke, harder to win over.",
            _ => "Smile while you are strong; strike when you are weak; break their word when it suits them.",
        };

        /// <summary>
        /// The personality a settlement starts with, from the seed and its id alone (no draws from any random
        /// stream, so it never shifts another result). Coastal places lean to trade, small free ones to raiding,
        /// big cities to conquest.
        /// </summary>
        public static Personality Initial(ulong seed, MapSettlement s, bool coastal)
        {
            int roll = (int)(StableHash.Combine(StableHash.Combine(seed, 0x5045525355UL), (ulong)s.Id) % 100);
            // Weights: Conqueror, Raider, Trader, Builder, Devout, Schemer (sum 100).
            int con = 20, rai = 16, tra = 20, bui = 18, dev = 12, sch = 14;
            if (coastal) { tra += 10; bui -= 5; dev -= 5; }
            if (s.Kind == SettlementKind.City && s.Size >= 8000) { con += 10; rai -= 10; }
            else if (s.Kind == SettlementKind.Village) { rai += 8; con -= 8; }
            int[] w = { con, rai, tra, bui, dev, sch };
            for (int i = 0; i < w.Length; i++)
            {
                if (roll < w[i]) return All[i];
                roll -= w[i];
            }
            return Personality.Schemer;
        }
    }
}
