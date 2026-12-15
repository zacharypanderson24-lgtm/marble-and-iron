using System;
using System.Collections.Generic;
using MarbleIron.Core;

namespace MarbleIron.Sim.Buildings
{
    /// <summary>The four broad economic classes of brief §17. Housing level n houses class n−1 (D26).</summary>
    public enum SocialClass { Common = 0, Working = 1, Merchants = 2, Aristocracy = 3 }

    /// <summary>One monthly record of the population, for the population graph.</summary>
    public readonly struct PopulationRecord
    {
        public readonly int Day;
        private readonly int _c0, _c1, _c2, _c3;

        public PopulationRecord(int day, int[] byClass)
        {
            Day = day;
            _c0 = byClass[0]; _c1 = byClass[1]; _c2 = byClass[2]; _c3 = byClass[3];
        }

        public int this[SocialClass c] => c == SocialClass.Common ? _c0 : c == SocialClass.Working ? _c1 : c == SocialClass.Merchants ? _c2 : _c3;
        public int Total => _c0 + _c1 + _c2 + _c3;
    }

    /// <summary>
    /// Aggregated population (brief §16: households, not individual agents), by class (D26).
    /// Each day: work out how many people of each class the settlement can support (its <see cref="Target"/>,
    /// from jobs, food and the other classes), let people move in to free homes of their class or leave when
    /// there are more than that, and when a class has more demand than homes, build a home on that class's
    /// zones. Housing level 1 is the common population, 2 working citizens, 3 merchants, 4 aristocracy, in
    /// houses or apartments alike (apartments hold more people per tile).
    /// All integer maths, so the result is the same on every device. Every number here is PROVISIONAL.
    /// </summary>
    public sealed class Population
    {
        public const int ClassCount = 4;
        public static readonly string[] ClassNames = { "Common", "Working citizens", "Merchants", "Aristocracy" };

        /// <summary>People per tile of footprint, by housing level 1–4: houses (low density) and apartments (dense).</summary>
        private static readonly int[] LowPerTile = { 6, 5, 4, 3 }, DensePerTile = { 16, 14, 12, 10 };

        /// <summary>Settlers the land supports with no buildings at all (foraging, the founding families).</summary>
        public const int BaseCommon = 40;
        /// <summary>Stand-in for worlds without a food system (bare tests): people fed with no fields, and by each field.</summary>
        public const int BaseFood = 60, FoodPerField = 12;

        private readonly World _world;
        private readonly int[] _count = new int[ClassCount], _capacity = new int[ClassCount], _target = new int[ClassCount];
        /// <summary>Extra people of each class the settlement supports, on top of the economy. Tests use it to drive housing directly.</summary>
        internal readonly int[] ExtraTarget = new int[ClassCount];
        private readonly bool[] _noRoom = new bool[ClassCount];
        private readonly List<PopulationRecord> _history = new List<PopulationRecord>();

        public Population(World world) { _world = world ?? throw new ArgumentNullException(nameof(world)); }

        public static void Register(Simulation sim)
        {
            if (sim.World.Population == null) return;
            sim.Scheduler.Daily("population", w => w.Population.Daily());
        }

        /// <summary>People living in homes of this class.</summary>
        public int Count(SocialClass c) => _count[(int)c];
        public int Total => _count[0] + _count[1] + _count[2] + _count[3];
        /// <summary>Beds in homes of this class.</summary>
        public int Capacity(SocialClass c) => _capacity[(int)c];
        /// <summary>How many people of this class the settlement supports now.</summary>
        public int Target(SocialClass c) => _target[(int)c];
        /// <summary>
        /// People the settlement's food can keep fed until the next harvest and beyond (see FoodSupported):
        /// production from fields, herds, fishing, hunting and gathering, and the store. No class has housing
        /// demand beyond this, and people leave when it falls below the population.
        /// </summary>
        public int Food { get; private set; }
        /// <summary>True when food, not jobs or homes, is what stops the town growing.</summary>
        public bool FoodLimited { get; private set; }
        /// <summary>Places for labourers (common), craftsmen (working citizens) and merchants at workplaces at work (D53, from <see cref="Jobs"/>).</summary>
        public int CommonJobs { get; private set; }
        public int SkilledJobs { get; private set; }
        public int MerchantJobs { get; private set; }

        /// <summary>
        /// Housing demand, −100…100: how far the class's supported number is above (+) or below (−) the beds it
        /// has. Above 0, homes for it build on its zones.
        /// </summary>
        public int Demand(SocialClass c)
        {
            int t = _target[(int)c], cap = _capacity[(int)c];
            if (t == 0 && cap == 0) return 0;
            int d = (t - cap) * 100 / Math.Max(1, Math.Max(t, cap));
            if (d > 0 && !FoodForMoreHomes) d = 0;   // the homes there are already hold all the food can feed
            return d < -100 ? -100 : d > 100 ? 100 : d;
        }

        /// <summary>
        /// False when the beds in all homes already reach what the food can feed: then no class has housing
        /// demand and no home is built, whatever jobs there are (owner, 2026-12-14).
        /// </summary>
        public bool FoodForMoreHomes => (long)_capacity[0] + _capacity[1] + _capacity[2] + _capacity[3] < (long)Food + ExtraTarget[0] + ExtraTarget[1] + ExtraTarget[2] + ExtraTarget[3];

        /// <summary>Monthly records, oldest first, starting on day 0.</summary>
        public IReadOnlyList<PopulationRecord> History => _history;

        public static SocialClass ClassOfLevel(int level) => (SocialClass)(Math.Max(1, Math.Min(4, level)) - 1);

        /// <summary>Beds in a home: footprint tiles × people per tile for its kind and level.</summary>
        public static int HomeCapacity(Building home)
        {
            if (!home.Type.IsHousing) return 0;
            int level = Math.Max(1, Math.Min(4, home.Level));
            int perTile = home.Type.Density == HousingDensity.Dense ? DensePerTile[level - 1] : LowPerTile[level - 1];
            return home.Footprint * home.Footprint * perTile;
        }

        /// <summary>People a home holds now: its beds, cut while the needs of its level are unmet (D47, <see cref="Services.Beds"/>).</summary>
        public int Beds(Building home) => _world.Services != null ? _world.Services.Beds(home) : HomeCapacity(home);

        /// <summary>
        /// Under siege a home with no water loses one person in this many a day to thirst (at least one), and of
        /// those who went hungry at the month's meal one in this many dies (at least one). PROVISIONAL (D50).
        /// </summary>
        public const int ThirstShare = 25, HungerShare = 3;

        /// <summary>Deaths from thirst and from hunger this month and last (D50: only under siege, when nobody can leave).</summary>
        public int ThirstThisMonth { get; private set; }
        public int HungerThisMonth { get; private set; }
        public int ThirstLastMonth { get; private set; }
        public int HungerLastMonth { get; private set; }
        /// <summary>Everyone who died of thirst or hunger since the town was founded.</summary>
        public int DiedTotal { get; private set; }

        /// <summary>True while besieged: nobody can move in or leave, so want of water or food kills (D50).</summary>
        public bool Trapped => _world.Siege != null;

        public void Daily()
        {
            if (_world.Date.Day % GameDate.DaysPerMonth == 0)
            {
                ThirstLastMonth = ThirstThisMonth; HungerLastMonth = HungerThisMonth;
                ThirstThisMonth = 0; HungerThisMonth = 0;
            }
            Measure();
            ComputeTargets();
            if (Trapped) Perish(); else MovePeople();
            Measure();
            BuildForDemand();
            if (_world.Date.Day % GameDate.DaysPerMonth == 0) _history.Add(new PopulationRecord(_world.Date.Day, _count));
        }

        private void Measure()
        {
            Array.Clear(_count, 0, ClassCount);
            Array.Clear(_capacity, 0, ClassCount);
            foreach (var b in _world.Buildings.All)
            {
                if (!b.Type.IsHousing) continue;
                int c = (int)ClassOfLevel(b.Level);
                if (b.Residents > HomeCapacity(b)) b.Residents = HomeCapacity(b);
                _count[c] += b.Residents;
                _capacity[c] += Beds(b);
            }
        }

        /// <summary>
        /// The people each class's work supports (D53): two in three people work (<see cref="Military.Army.AdultPercent"/>),
        /// so every place a class has to fill draws three people for two jobs, and soldiers' empty places are filled the
        /// same way. Common = 40 foragers and founding families + (labourers' places + soldiers) × 3/2; working citizens
        /// = craftsmen's places × 3/2 + 1 per 6 common (small trades living off the town); merchants = merchants' places
        /// × 3/2 + 1 per 12 common and working (1 per 8 with a civic building); aristocracy = 1 per 30 of everyone else,
        /// only with a civic building. Then everyone together is held to the food supply (<see cref="Food"/>), every
        /// class cut by the same share. PROVISIONAL.
        /// </summary>
        private void ComputeTargets()
        {
            int fields = 0;
            bool civic = false;
            foreach (var b in _world.Buildings.All)
            {
                var t = b.Type;
                if (Farmland.IsField(t) || Farmland.IsPasture(t)) fields++;
                else if (t.Category == "civic") civic = true;
            }
            var jobs = _world.Jobs;
            int soldiers = _world.Army?.Soldiers ?? 0;
            CommonJobs = jobs != null ? jobs.JobsFor(SocialClass.Common) : 0;
            SkilledJobs = jobs != null ? jobs.JobsFor(SocialClass.Working) : 0;
            MerchantJobs = jobs != null ? jobs.JobsFor(SocialClass.Merchants) : 0;
            Food = FoodSupported(fields);

            int common = BaseCommon + (CommonJobs + soldiers) * 3 / 2;
            int working = SkilledJobs * 3 / 2 + _count[0] / 6;
            int merchants = MerchantJobs * 3 / 2 + (_count[0] + _count[1]) / (civic ? 8 : 12);
            int aristocracy = civic ? (_count[0] + _count[1] + _count[2]) / 30 : 0;

            // Food: when it can't feed everyone the economy would draw, every class is cut by the same share,
            // so a hungry town keeps its mix of classes.
            int[] t4 = { common, working, merchants, aristocracy };
            long wanted = (long)common + working + merchants + aristocracy;
            FoodLimited = wanted > Food;
            if (FoodLimited)
                for (int c = 0; c < ClassCount; c++) t4[c] = (int)(t4[c] * (long)Food / wanted);
            for (int c = 0; c < ClassCount; c++) _target[c] = t4[c] + ExtraTarget[c];
        }

        /// <summary>
        /// People the food can keep fed from now on, so growth never outruns it. Field crops all come in at the
        /// harvest (the year's last day) and herds, fishing, hunting and gathering a little every month, so:
        /// what comes in monthly, plus the store shared over the months left to the next harvest; and never more
        /// than a year's production (or a year's store, while a store outlasts production) spread over the year.
        /// When anyone went hungry last month, only those who ate are supported.
        /// </summary>
        private int FoodSupported(int fields)
        {
            var supply = _world.Food;
            if (supply == null) return BaseFood + FoodPerField * fields;   // bare test worlds
            int months = GameDate.MonthsPerYear;
            int monthly = (supply.ForecastYear - supply.FieldForecastYear) / months;
            int dayOfYear = _world.Date.Day % GameDate.DaysPerYear;
            int monthsToHarvest = Math.Max(1, (GameDate.DaysPerYear - 1 - dayOfYear + GameDate.DaysPerMonth - 1) / GameDate.DaysPerMonth);
            int untilHarvest = monthly + supply.Total / monthsToHarvest;
            int sustained = Math.Max(supply.ForecastYear, supply.Total) / months;
            int fed = Math.Min(untilHarvest, sustained);
            if (supply.ShortLastMonth > 0) fed = Math.Min(fed, Math.Max(0, Total - supply.ShortLastMonth));
            return fed;
        }

        /// <summary>
        /// People move into free beds of their class, up to the target, or leave homes above it. Homes holding
        /// more than their needs allow (a well demolished, a market out of reach) lose a tenth of the excess a day.
        /// </summary>
        private void MovePeople()
        {
            foreach (var b in _world.Buildings.All)
            {
                if (!b.Type.IsHousing) continue;
                int over = b.Residents - Beds(b);
                if (over > 0) b.Residents -= Math.Max(1, over / 10);
            }
            Measure();
            for (int c = 0; c < ClassCount; c++)
            {
                int gap = _target[c] - _count[c];
                if (gap > 0)
                {
                    int arrivals = Math.Max(1, gap / 15);   // a fifteenth of the gap a day: a few months to fill
                    foreach (var b in _world.Buildings.All)
                    {
                        if (arrivals == 0) break;
                        if (!b.Type.IsHousing || (int)ClassOfLevel(b.Level) != c) continue;
                        int room = Beds(b) - b.Residents;
                        if (room <= 0) continue;
                        int n = Math.Min(room, arrivals);
                        b.Residents += n;
                        arrivals -= n;
                    }
                }
                else if (gap < 0)
                {
                    int leaving = Math.Max(1, -gap / 30);   // leaving is slower than arriving
                    var all = _world.Buildings.All;
                    for (int i = all.Count - 1; i >= 0 && leaving > 0; i--)
                    {
                        var b = all[i];
                        if (!b.Type.IsHousing || (int)ClassOfLevel(b.Level) != c || b.Residents == 0) continue;
                        int n = Math.Min(b.Residents, leaving);
                        b.Residents -= n;
                        leaving -= n;
                    }
                }
            }
        }

        /// <summary>
        /// Under siege (D50): homes whose water is gone lose people to thirst each day, and after a month's meal that
        /// left people hungry, a share of them die. Nobody moves in or out while the town is shut in.
        /// </summary>
        private void Perish()
        {
            var services = _world.Services;
            foreach (var b in _world.Buildings.All)
            {
                if (!b.Type.IsHousing || b.Residents == 0) continue;
                if (services == null || (services.Missing(b) & Services.Bit(Need.Water)) == 0) continue;
                int dead = Math.Min(b.Residents, Math.Max(1, b.Residents / ThirstShare));
                b.Residents -= dead;
                ThirstThisMonth += dead;
                DiedTotal += dead;
            }
            var food = _world.Food;
            if (food != null && food.ShortLastMonth > 0 && food.LastMealDay == _world.Date.Day)   // the food ate earlier today
            {
                int dead = Kill(Math.Max(1, food.ShortLastMonth / HungerShare));
                HungerThisMonth += dead;
                DiedTotal += dead;
            }
        }

        /// <summary>Takes <paramref name="n"/> people from the homes, the fullest first a person at a time per home round. Returns how many it took.</summary>
        private int Kill(int n)
        {
            int taken = 0;
            while (taken < n)
            {
                bool any = false;
                foreach (var b in _world.Buildings.All)
                {
                    if (taken >= n) break;
                    if (!b.Type.IsHousing || b.Residents == 0) continue;
                    int k = Math.Min(b.Residents, Math.Max(1, (n - taken) * b.Residents / Math.Max(1, Total)));
                    k = Math.Min(k, n - taken);
                    b.Residents -= k;
                    taken += k;
                    any = true;
                }
                if (!any) break;
            }
            return taken;
        }

        /// <summary>One new home a day for each class whose supported number is above its beds.</summary>
        private void BuildForDemand()
        {
            for (int c = 0; c < ClassCount; c++)
                _noRoom[c] = FoodForMoreHomes && _target[c] > _capacity[c] && !_world.Housing.GrowOne(c + 1);
        }

        /// <summary>True when the class wants homes but no empty land zoned for its level lies by a road.</summary>
        public bool NeedsZoning(SocialClass c) => _noRoom[(int)c];
    }
}
