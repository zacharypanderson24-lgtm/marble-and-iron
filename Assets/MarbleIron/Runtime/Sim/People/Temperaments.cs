using MarbleIron.Sim.Geography;

namespace MarbleIron.Sim.People
{
    /// <summary>
    /// What each temperament means for a governor (D52): how common it is, how loyal they start, which orders
    /// please or gall them, how their loyalty drifts and how readily they rise against you. Every number PROVISIONAL.
    /// </summary>
    public static class Temperaments
    {
        public static readonly Temperament[] All =
        {
            Temperament.Steadfast, Temperament.Ambitious, Temperament.Greedy, Temperament.Cautious, Temperament.Proud, Temperament.Pious,
        };

        /// <summary>Share of people with each temperament, in % (adds to 100).</summary>
        private static readonly int[] Weights = { 20, 15, 20, 20, 15, 10 };

        public static Temperament FromRoll(int roll0to99)
        {
            int acc = 0;
            for (int i = 0; i < All.Length; i++) { acc += Weights[i]; if (roll0to99 < acc) return All[i]; }
            return Temperament.Steadfast;
        }

        public static int StartingLoyalty(Temperament t) => t switch
        {
            Temperament.Steadfast => 75,
            Temperament.Ambitious => 45,
            Temperament.Greedy => 55,
            Temperament.Cautious => 60,
            Temperament.Proud => 50,
            _ => 60,
        };

        /// <summary>Loyalty a month from temperament alone: the steadfast warm to you, the ambitious cool.</summary>
        public static int Drift(Temperament t) => t == Temperament.Steadfast ? 1 : t == Temperament.Ambitious ? -1 : 0;

        /// <summary>+1 if the order suits them, −1 if it galls them, 0 if they don't mind.</summary>
        public static int Likes(Temperament t, ProvinceOrder o)
        {
            switch (t)
            {
                case Temperament.Ambitious: return o == ProvinceOrder.Levy || o == ProvinceOrder.Fortify ? 1 : o == ProvinceOrder.Tribute || o == ProvinceOrder.Peace ? -1 : 0;
                case Temperament.Greedy: return o == ProvinceOrder.Tribute || o == ProvinceOrder.Growth ? 1 : o == ProvinceOrder.Peace ? -1 : 0;
                case Temperament.Cautious: return o == ProvinceOrder.Peace || o == ProvinceOrder.Fortify ? 1 : o == ProvinceOrder.Levy ? -1 : 0;
                case Temperament.Proud: return o == ProvinceOrder.Growth || o == ProvinceOrder.Fortify ? 1 : o == ProvinceOrder.Tribute ? -1 : 0;
                case Temperament.Pious: return o == ProvinceOrder.Peace || o == ProvinceOrder.Growth ? 1 : o == ProvinceOrder.Levy ? -1 : 0;
                default: return 0;
            }
        }

        /// <summary>
        /// How readily they rise once loyalty is under <see cref="Provinces.RevoltBelow"/>: % a month for each point
        /// below it. The steadfast never do.
        /// </summary>
        public static int RevoltFactor(Temperament t) => t switch
        {
            Temperament.Steadfast => 0,
            Temperament.Ambitious => 4,
            Temperament.Proud => 3,
            Temperament.Pious => 2,
            _ => 1,
        };

        public static string Name(Temperament t) => t switch
        {
            Temperament.Steadfast => "Steadfast",
            Temperament.Ambitious => "Ambitious",
            Temperament.Greedy => "Greedy",
            Temperament.Cautious => "Cautious",
            Temperament.Proud => "Proud",
            _ => "Pious",
        };

        /// <summary>One line for the court screen.</summary>
        public static string Blurb(Temperament t) => t switch
        {
            Temperament.Steadfast => "Loyal to a fault; grows fonder of you every year and never rebels.",
            Temperament.Ambitious => "Wants power of his own: likes raising troops and walls, hates squeezing tribute or keeping quiet; cools as his town grows. Most likely to rebel.",
            Temperament.Greedy => "Keeps a fifth of the tribute for himself; likes tribute and growth, hates spending on peace. Gifts of gold win him over.",
            Temperament.Cautious => "Likes peace and walls, dislikes raising troops. Rarely rebels.",
            Temperament.Proud => "Likes growth and walls, resents squeezing tribute and being given new orders.",
            _ => "Likes peace and growth, dislikes raising troops; a good High Priest keeps him content.",
        };
    }
}
