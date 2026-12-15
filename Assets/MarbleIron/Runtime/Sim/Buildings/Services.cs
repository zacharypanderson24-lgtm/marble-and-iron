using System;
using System.Collections.Generic;
using MarbleIron.Core;
using MarbleIron.Sim.Economy;

namespace MarbleIron.Sim.Buildings
{
    /// <summary>
    /// What a home wants (D47). The first six come from service buildings within reach of the home; the last
    /// four are household goods a market within reach hands out each month from the stores. Bit positions are
    /// the enum values.
    /// </summary>
    public enum Need : byte
    {
        Water = 0, Market = 1, Temple = 2, Healer = 3, Baths = 4, Theatre = 5,
        Pottery = 6, Cloth = 7, Wine = 8, OliveOil = 9,
    }

    /// <summary>One kind of service building: which model ids it covers, what it gives, and how far it reaches.</summary>
    public sealed class ServiceType
    {
        /// <summary>Text the building type's id must contain, e.g. "Fountain".</summary>
        public string IdContains { get; }
        public string Name { get; }
        /// <summary>The need it meets in homes it reaches, or null for an office that collects taxes.</summary>
        public Need? Gives { get; }
        /// <summary>True for the forum and tax office: homes in reach pay taxes.</summary>
        public bool CollectsTaxes { get; }
        /// <summary>How far it reaches, in tiles from the edge of its footprint to the edge of a home's (chessboard).</summary>
        public int Reach { get; }

        public ServiceType(string idContains, string name, Need? gives, bool taxes, int reach)
        {
            IdContains = idContains; Name = name; Gives = gives; CollectsTaxes = taxes; Reach = reach;
        }

        public bool Fits(BuildingType t) => t != null && t.Id.IndexOf(IdContains, StringComparison.Ordinal) >= 0;
    }

    /// <summary>
    /// Town services and household needs (D47, owner 2026-12-15: "the buildings a town actually needs to
    /// function"). Service buildings with a road reach the homes round them: fountains give water (D50), markets food and
    /// goods, temples worship, healers health, baths hygiene, theatres entertainment; the forum and tax offices
    /// collect taxes from the homes they reach. Each housing level wants more (<see cref="Required"/>): common
    /// people only water; working citizens a market and a temple too; merchants a healer, baths, pottery and
    /// cloth; the aristocracy a theatre, wine and olive oil. A home holds its full number of people only when
    /// everything its level wants is met: <see cref="Beds"/> = beds × (1 + needs met) / (1 + needs wanted), so a
    /// common home without water holds half, and each service added fills homes further.
    /// Once a month every home reached by a market takes the goods its level wants from the stores (1 unit of
    /// each per 10 people, rounded up); a good the stores can't supply is unmet until next month. Then homes
    /// reached by a forum or tax office pay taxes in gold by class.
    /// All integer maths. PROVISIONAL: reaches, rates and taxes are first guesses.
    /// </summary>
    public sealed class Services
    {
        public const int NeedCount = 10;

        /// <summary>The public fountain on an aqueduct gives water (D50; wells are gone).</summary>
        public static readonly ServiceType Fountain = new ServiceType(WaterSupply.FountainId, "Fountain", Need.Water, false, 8);
        public static readonly ServiceType Market = new ServiceType("com_2x2_Market", "Market", Need.Market, false, 12);
        public static readonly ServiceType Temple = new ServiceType("Temple", "Temple", Need.Temple, false, 12);
        public static readonly ServiceType Healer = new ServiceType("Healer", "Healer", Need.Healer, false, 10);
        public static readonly ServiceType Baths = new ServiceType("Baths", "Baths", Need.Baths, false, 14);
        public static readonly ServiceType Theatre = new ServiceType("Theatre", "Theatre", Need.Theatre, false, 18);
        public static readonly ServiceType Forum = new ServiceType("Forum", "Forum", null, true, 20);
        public static readonly ServiceType TaxOffice = new ServiceType("TaxOffice", "Tax office", null, true, 12);

        public static readonly IReadOnlyList<ServiceType> Types = new[] { Fountain, Market, Temple, Healer, Baths, Theatre, Forum, TaxOffice };

        /// <summary>Gold a month per 10 residents, by housing level 1–4 (index 0 unused).</summary>
        public static readonly int[] TaxPerTen = { 0, 1, 2, 4, 8 };

        /// <summary>Which good meets each goods need.</summary>
        public static ResourceKind GoodFor(Need n) => n switch
        {
            Need.Pottery => ResourceKind.Pottery,
            Need.Cloth => ResourceKind.Cloth,
            Need.Wine => ResourceKind.Wine,
            Need.OliveOil => ResourceKind.OliveOil,
            _ => ResourceKind.None,
        };

        public static bool IsGoods(Need n) => n >= Need.Pottery;

        public static int Bit(Need n) => 1 << (int)n;

        /// <summary>What a home of housing level 1–4 wants, as a mask of <see cref="Need"/> bits. Each level wants what the one below does and more.</summary>
        public static int Required(int level)
        {
            int m = Bit(Need.Water);
            if (level >= 2) m |= Bit(Need.Market) | Bit(Need.Temple);
            if (level >= 3) m |= Bit(Need.Healer) | Bit(Need.Baths) | Bit(Need.Pottery) | Bit(Need.Cloth);
            if (level >= 4) m |= Bit(Need.Theatre) | Bit(Need.Wine) | Bit(Need.OliveOil);
            return m;
        }

        public static string Name(Need n) => n switch
        {
            Need.Water => "Water",
            Need.Market => "Market",
            Need.Temple => "Temple",
            Need.Healer => "Healer",
            Need.Baths => "Baths",
            Need.Theatre => "Theatre",
            Need.Pottery => "Pottery",
            Need.Cloth => "Cloth",
            Need.Wine => "Wine",
            Need.OliveOil => "Olive oil",
            _ => n.ToString(),
        };

        /// <summary>The building that meets a need, for hints ("Build a fountain...").</summary>
        public static string Provider(Need n) => n switch
        {
            Need.Water => "a fountain on an aqueduct from a spring house",
            Need.Market => "a market",
            Need.Temple => "a temple",
            Need.Healer => "a healer",
            Need.Baths => "baths",
            Need.Theatre => "a theatre",
            Need.Pottery => "a pottery (clay) and a market",
            Need.Cloth => "a weaver (flax or wool) and a market",
            Need.Wine => "a wine press (grapes) and a market",
            Need.OliveOil => "an olive press (olives) and a market",
            _ => "",
        };

        /// <summary>The service kind of a building type, or null if it isn't a service building.</summary>
        public static ServiceType TypeOf(BuildingType t)
        {
            if (t == null) return null;
            foreach (var s in Types) if (s.Fits(t)) return s;
            return null;
        }

        public static bool IsService(BuildingType t) => TypeOf(t) != null;

        private readonly World _world;
        private int _buildingRev = -1, _roadRev = -1, _waterRev = -1, _controlRev = -1, _jobsRev = -1;
        private readonly List<Building> _providers = new List<Building>();
        private long _taxCarry;   // tenths of gold

        public Services(World world) { _world = world ?? throw new ArgumentNullException(nameof(world)); }

        public static void Register(Simulation sim)
        {
            if (sim.World.Services == null) return;
            // On the last day of each month, before the population counts its homes for the next.
            sim.Scheduler.Daily("services", w => w.Services.Daily());
        }

        /// <summary>Gold collected in taxes last month.</summary>
        public int TaxLastMonth { get; private set; }
        /// <summary>Gold the homes with no forum or tax office in reach would have paid last month.</summary>
        public int TaxMissedLastMonth { get; private set; }

        /// <summary>Whether a service building is working: it has a road, the besiegers hold none of it, and a fountain has water (D50).</summary>
        public bool IsWorking(Building b) =>
            IsService(b.Type) && _world.Usable(b) && (!WaterSupply.IsFountain(b.Type) || (_world.Water != null && _world.Water.Supplies(b)))
            && (_world.Jobs == null || _world.Jobs.JobsAt(b) == 0 || _world.Jobs.Staffed(b) > 0);   // a temple with no priests does nothing (D53)

        /// <summary>
        /// How far a working service building reaches now: its full reach when fully staffed, shrinking with its
        /// staff to half at the fewest hands (D53).
        /// </summary>
        public int ReachOf(Building b)
        {
            var s = TypeOf(b.Type);
            if (s == null) return 0;
            int pct = _world.Jobs != null ? _world.Jobs.Percent(b) : 100;
            return pct >= 100 ? s.Reach : Math.Max(1, s.Reach * (100 + pct) / 200);
        }

        /// <summary>The needs of a home that are met now, as a mask (only the ones its level wants).</summary>
        public int Met(Building home)
        {
            Refresh();
            return (home.Covered | home.Supplied) & Required(home.Level);
        }

        /// <summary>The needs a home's level wants and doesn't have.</summary>
        public int Missing(Building home) => Required(home.Level) & ~Met(home);

        /// <summary>
        /// The people a home holds now: its beds × (1 + needs met) / (1 + needs wanted). Full when every need of
        /// its level is met; half for a common home without water.
        /// </summary>
        public int Beds(Building home)
        {
            int full = Population.HomeCapacity(home);
            if (full == 0) return 0;
            int want = Required(home.Level);
            int wanted = CountBits(want), met = CountBits(Met(home));
            return full * (1 + met) / (1 + wanted);
        }

        /// <summary>For homes of housing level 1–4: how many lack each need (indexed by <see cref="Need"/>), for the population window.</summary>
        public int[] MissingByNeed(int level)
        {
            var counts = new int[NeedCount];
            foreach (var h in _world.Buildings.All)
            {
                if (!h.Type.IsHousing || h.Level != level) continue;
                int missing = Missing(h);
                for (int n = 0; n < NeedCount; n++) if ((missing & (1 << n)) != 0) counts[n]++;
            }
            return counts;
        }

        /// <summary>Homes a working service building reaches now.</summary>
        public int HomesReached(Building b)
        {
            var s = TypeOf(b.Type);
            if (s == null || !IsWorking(b)) return 0;
            int n = 0;
            foreach (var h in _world.Buildings.All)
                if (h.Type.IsHousing && InReach(b, ReachOf(b), h)) n++;
            return n;
        }

        /// <summary>Chessboard distance between two footprints is at most <paramref name="reach"/> tiles.</summary>
        public static bool InReach(Building from, int reach, Building to)
        {
            int ax0 = from.Origin.X - reach, ay0 = from.Origin.Y - reach;
            int ax1 = from.Origin.X + from.Footprint - 1 + reach, ay1 = from.Origin.Y + from.Footprint - 1 + reach;
            int bx0 = to.Origin.X, by0 = to.Origin.Y, bx1 = to.Origin.X + to.Footprint - 1, by1 = to.Origin.Y + to.Footprint - 1;
            return bx1 >= ax0 && bx0 <= ax1 && by1 >= ay0 && by0 <= ay1;
        }

        /// <summary>Works out which services reach each home, when buildings, roads, the water or the front line have changed.</summary>
        internal void Refresh()
        {
            var buildings = _world.Buildings;
            _world.Water?.Refresh();
            int waterRev = _world.Water?.Revision ?? 0, controlRev = _world.Control?.Revision ?? 0;
            int jobsRev = _world.Jobs?.Revision ?? 0;
            if (_buildingRev == buildings.Revision && _roadRev == _world.Roads.Revision && _waterRev == waterRev && _controlRev == controlRev && _jobsRev == jobsRev) return;
            _jobsRev = jobsRev;
            _buildingRev = buildings.Revision;
            _roadRev = _world.Roads.Revision;
            _waterRev = waterRev;
            _controlRev = controlRev;
            _providers.Clear();
            foreach (var b in buildings.All)
                if (IsWorking(b)) _providers.Add(b);
            foreach (var h in buildings.All)
            {
                if (!h.Type.IsHousing) continue;
                int mask = 0;
                bool taxed = false;
                foreach (var p in _providers)
                {
                    var s = TypeOf(p.Type);
                    if (!InReach(p, ReachOf(p), h)) continue;
                    if (s.Gives.HasValue) mask |= Bit(s.Gives.Value);
                    if (s.CollectsTaxes) taxed = true;
                }
                h.Covered = mask;
                h.Taxed = taxed;
            }
        }

        public void Daily()
        {
            Refresh();
            // Month end: goods handed out, then taxes. Day 29 of each 30-day month.
            if (_world.Date.Day % GameDate.DaysPerMonth != GameDate.DaysPerMonth - 1) return;
            HandOutGoods();
            CollectTaxes();
        }

        private void HandOutGoods()
        {
            var stock = _world.Stockpile;
            foreach (var h in _world.Buildings.All)
            {
                if (!h.Type.IsHousing) continue;
                int supplied = 0;
                int want = Required(h.Level);
                if ((h.Covered & Bit(Need.Market)) != 0 && h.Residents > 0)
                {
                    int units = (h.Residents + 9) / 10;
                    for (var n = Need.Pottery; n <= Need.OliveOil; n++)
                        if ((want & Bit(n)) != 0 && stock.TryTake(GoodFor(n), units)) supplied |= Bit(n);
                }
                h.Supplied = supplied;
            }
        }

        private void CollectTaxes()
        {
            long paid = 0, missed = 0;
            foreach (var h in _world.Buildings.All)
            {
                if (!h.Type.IsHousing || h.Residents == 0) continue;
                long t = (long)h.Residents * TaxPerTen[Math.Max(1, Math.Min(4, h.Level))];
                if (h.Taxed) paid += t; else missed += t;
            }
            _taxCarry += paid;
            int gold = (int)(_taxCarry / 10);
            _taxCarry -= gold * 10L;
            TaxLastMonth = gold > 0 ? _world.Stockpile.Add(ResourceKind.GoldMetal, gold) : 0;
            TaxMissedLastMonth = (int)(missed / 10);
        }

        private static int CountBits(int v) { int n = 0; while (v != 0) { n += v & 1; v >>= 1; } return n; }
    }
}
