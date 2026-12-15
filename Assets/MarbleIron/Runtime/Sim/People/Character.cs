using System;
using System.Collections.Generic;
using MarbleIron.Core;
using MarbleIron.Portraits;

namespace MarbleIron.Sim.People
{
    /// <summary>
    /// The five character archetypes (brief §21), the same five as the V63 portrait generator's roles. A
    /// character's archetype is their background: it gives their starting skills a boost (D42) and their first
    /// clothes. It never stops them taking any post; a post dresses them for the job (D11).
    /// </summary>
    public enum Archetype : byte { Aristocrat = 0, Military = 1, Merchant = 2, Religious = 3, Diplomat = 4 }

    /// <summary>The five principal attributes (brief §22). Each drives a different part of the game (see <see cref="Court"/>).</summary>
    public enum Skill : byte { Administration = 0, Commerce = 1, Military = 2, Diplomacy = 3, Influence = 4 }

    /// <summary>The five council seats, one per skill.</summary>
    public enum Seat : byte { Steward = 0, Treasurer = 1, Marshal = 2, Envoy = 3, HighPriest = 4 }

    /// <summary>
    /// A character's temperament (D52): how they take to the orders they are given as a governor, how loyal they
    /// tend to be and whether they would rise against you. Fixed at birth; shown on the court screen.
    /// </summary>
    public enum Temperament : byte { Steadfast = 0, Ambitious = 1, Greedy = 2, Cautious = 3, Proud = 4, Pious = 5 }

    public enum PostKind : byte { None = 0, Council, Governor, General }

    /// <summary>
    /// What a character holds: a council seat, the governorship of a settlement of your realm on the world map, or
    /// command of a formation. <see cref="Target"/> is the seat, the settlement id or the formation id.
    /// </summary>
    public readonly struct Post : IEquatable<Post>
    {
        public readonly PostKind Kind;
        public readonly int Target;
        public Post(PostKind kind, int target) { Kind = kind; Target = target; }

        public static readonly Post None = default;
        public static Post Council(Seat seat) => new Post(PostKind.Council, (int)seat);
        public static Post Governor(int settlementId) => new Post(PostKind.Governor, settlementId);
        public static Post General(int formationId) => new Post(PostKind.General, formationId);

        public bool IsNone => Kind == PostKind.None;
        public Seat Seat => (Seat)Target;

        /// <summary>The skill that decides how well the post is done.</summary>
        public Skill Skill => Kind switch
        {
            PostKind.Council => Archetypes.SeatSkill(Seat),
            PostKind.Governor => Skill.Administration,
            PostKind.General => Skill.Military,
            _ => Skill.Administration,
        };

        public bool Equals(Post o) => Kind == o.Kind && Target == o.Target;
        public override bool Equals(object obj) => obj is Post p && Equals(p);
        public override int GetHashCode() => (int)Kind * 1000003 + Target;
        public static bool operator ==(Post a, Post b) => a.Equals(b);
        public static bool operator !=(Post a, Post b) => !a.Equals(b);
    }

    /// <summary>A line of a character's history.</summary>
    public readonly struct CharacterEvent
    {
        public readonly int Day;
        public readonly string Text;
        public CharacterEvent(int day, string text) { Day = day; Text = text; }
    }

    /// <summary>
    /// An important person (brief §20): a name, an age, a background, five skills, a post and a short history.
    /// The portrait comes from the V63 character generator: the stored appearance seed fixes the face, and
    /// <see cref="WardrobeRevision"/> and <see cref="Dress"/> the clothes, so it is the same after loading and
    /// only the clothes change with a new post (brief §24, D11). Appearance stays separate from gameplay data.
    /// </summary>
    public sealed class Character
    {
        public const int MaxSkill = 10;

        public int Id { get; }
        public string Name { get; }
        public Archetype Background { get; }
        public int BirthDay { get; }
        public bool Alive { get; internal set; } = true;
        /// <summary>How they take to orders, and whether they would rise against you (D52). Fixed at birth.</summary>
        public Temperament Temperament { get; internal set; }
        /// <summary>Loyalty to you, 0–100 (D52). It moves only while they govern a settlement of your realm.</summary>
        public int Loyalty { get; internal set; }
        /// <summary>The settlement they rose with and now rule against you, or −1 (D52). A rebel has left your court.</summary>
        public int RebelOf { get; internal set; } = -1;
        /// <summary>Alive and still one of yours: not a rebel.</summary>
        public bool InCourt => Alive && RebelOf < 0;
        public int DiedDay { get; internal set; } = -1;
        public Post Post { get; internal set; }
        /// <summary>Day the present post was taken.</summary>
        public int PostSince { get; internal set; }
        /// <summary>Whole years served in posts, all told.</summary>
        public int YearsServed { get; internal set; }

        /// <summary>The V63 appearance seed: face, skin, hair and beard never change.</summary>
        public ulong AppearanceSeed { get; }
        /// <summary>The clothes the character wears now, by archetype: the post's, or their background's when out of office.</summary>
        public Archetype Dress { get; internal set; }
        /// <summary>Bumped each time the clothes change, so the new wardrobe is rolled deterministically.</summary>
        public int WardrobeRevision { get; internal set; }

        internal readonly int[] Skills = new int[5];
        internal readonly List<CharacterEvent> History = new List<CharacterEvent>();

        internal Character(int id, string name, Archetype background, int birthDay, ulong appearanceSeed)
        {
            Id = id; Name = name; Background = background; BirthDay = birthDay; AppearanceSeed = appearanceSeed;
            Dress = background;
            // From the appearance seed, not the court's random stream, so adding it changed nobody else's draws.
            ulong h = StableHash.Combine(appearanceSeed, 0x7E3E7A3E);
            Temperament = Temperaments.FromRoll((int)(h % 100));
            Loyalty = Math.Max(0, Math.Min(100, Temperaments.StartingLoyalty(Temperament) + (int)(h / 100 % 11) - 5));
        }

        public int SkillOf(Skill s) => Skills[(int)s];
        public IReadOnlyList<CharacterEvent> Events => History;

        public int AgeOn(int day) => Math.Max(0, (day - BirthDay) / GameDate.DaysPerYear);

        /// <summary>The skill the present post uses, or 0 out of office.</summary>
        public int PostSkill => Post.IsNone ? 0 : SkillOf(Post.Skill);

        /// <summary>
        /// The character's V63 appearance at <paramref name="day"/>: identity from the seed, clothes for the present
        /// dress, age stage from the age. Deterministic; the caller caches the composed portrait.
        /// </summary>
        public CharacterAppearance Appearance(AppearanceGenerator generator, int day)
        {
            var a = generator.Create(AppearanceSeed, Archetypes.Key(Background), AgeStages.FromYears(AgeOn(day)));
            if (WardrobeRevision > 0)
            {
                a.WardrobeRevision = WardrobeRevision - 1;
                generator.AssignRole(a, Archetypes.Key(Dress));
            }
            return a;
        }

        public override string ToString() => Name;
    }

    /// <summary>The archetypes' skill boosts, their V63 role keys and what each seat and post asks for.</summary>
    public static class Archetypes
    {
        public static readonly Archetype[] All =
            { Archetype.Aristocrat, Archetype.Military, Archetype.Merchant, Archetype.Religious, Archetype.Diplomat };
        public static readonly Skill[] Skills =
            { Skill.Administration, Skill.Commerce, Skill.Military, Skill.Diplomacy, Skill.Influence };
        public static readonly Seat[] Seats = { Seat.Steward, Seat.Treasurer, Seat.Marshal, Seat.Envoy, Seat.HighPriest };

        /// <summary>
        /// Points added to the starting skills (D42, PROVISIONAL): a main skill +4 and a second +1 (aristocrats +3
        /// and +2: they are raised to rule and to be seen). Indexed by archetype, then skill.
        /// </summary>
        private static readonly int[][] Boosts =
        {
            //          Adm Com Mil Dip Inf
            new[] {      3,  0,  0,  0,  2 },   // Aristocrat
            new[] {      1,  0,  4,  0,  0 },   // Military
            new[] {      0,  4,  0,  1,  0 },   // Merchant
            new[] {      0,  0,  0,  1,  4 },   // Religious
            new[] {      0,  1,  0,  4,  0 },   // Diplomat
        };

        public static int Boost(Archetype a, Skill s) => Boosts[(int)a][(int)s];

        public static string Key(Archetype a) => a switch
        {
            Archetype.Aristocrat => "aristocrat",
            Archetype.Military => "military",
            Archetype.Merchant => "merchant",
            Archetype.Religious => "religious",
            _ => "diplomat",
        };

        public static string Name(Archetype a) => a switch
        {
            Archetype.Aristocrat => "Aristocrat",
            Archetype.Military => "Soldier",
            Archetype.Merchant => "Merchant",
            Archetype.Religious => "Priest",
            _ => "Diplomat",
        };

        public static string Name(Skill s) => s switch
        {
            Skill.Administration => "Administration",
            Skill.Commerce => "Commerce",
            Skill.Military => "Military",
            Skill.Diplomacy => "Diplomacy",
            _ => "Influence",
        };

        public static string Short(Skill s) => s switch
        {
            Skill.Administration => "Adm",
            Skill.Commerce => "Com",
            Skill.Military => "Mil",
            Skill.Diplomacy => "Dip",
            _ => "Inf",
        };

        public static string Name(Seat s) => s switch
        {
            Seat.Steward => "Steward",
            Seat.Treasurer => "Treasurer",
            Seat.Marshal => "Marshal",
            Seat.Envoy => "Envoy",
            _ => "High Priest",
        };

        public static Skill SeatSkill(Seat s) => (Skill)(int)s;

        /// <summary>The clothes a post is worn in.</summary>
        public static Archetype DressFor(Post p, Archetype background) => p.Kind switch
        {
            PostKind.Council => p.Seat switch
            {
                Seat.Steward => Archetype.Aristocrat,
                Seat.Treasurer => Archetype.Merchant,
                Seat.Marshal => Archetype.Military,
                Seat.Envoy => Archetype.Diplomat,
                _ => Archetype.Religious,
            },
            PostKind.Governor => Archetype.Aristocrat,
            PostKind.General => Archetype.Military,
            _ => background,
        };
    }

    /// <summary>Roman-style names (the portraits are the Roman character creator's). PROVISIONAL until cultures (brief §57).</summary>
    internal static class CharacterNames
    {
        private static readonly string[] Praenomina =
        {
            "Gaius", "Lucius", "Marcus", "Publius", "Quintus", "Titus", "Gnaeus", "Aulus", "Sextus", "Decimus",
            "Servius", "Spurius", "Tiberius", "Manius", "Appius", "Numerius",
        };

        private static readonly string[] Nomina =
        {
            "Cornelius", "Julius", "Claudius", "Fabius", "Valerius", "Aemilius", "Licinius", "Sempronius", "Junius",
            "Tullius", "Caecilius", "Domitius", "Flavius", "Antonius", "Fulvius", "Calpurnius", "Porcius", "Sulpicius",
            "Furius", "Postumius", "Hortensius", "Marcius", "Octavius", "Pompeius", "Sergius", "Terentius",
        };

        private static readonly string[] Cognomina =
        {
            "Rufus", "Crassus", "Longus", "Niger", "Paullus", "Scaevola", "Severus", "Maximus", "Varro", "Cato",
            "Lentulus", "Metellus", "Balbus", "Brutus", "Capito", "Cicero", "Galba", "Naso", "Piso", "Strabo",
            "Albinus", "Celer", "Dives", "Felix", "Gallus", "Lepidus", "Macer", "Nerva", "Sabinus", "Tuditanus",
        };

        public static string New(Pcg32 rng, HashSet<string> used)
        {
            for (int tries = 0; tries < 40; tries++)
            {
                string n = rng.Pick(Praenomina) + " " + rng.Pick(Nomina) + " " + rng.Pick(Cognomina);
                if (used.Add(n)) return n;
            }
            string fallback = rng.Pick(Praenomina) + " " + rng.Pick(Nomina) + " " + (used.Count + 1);
            used.Add(fallback);
            return fallback;
        }
    }
}
