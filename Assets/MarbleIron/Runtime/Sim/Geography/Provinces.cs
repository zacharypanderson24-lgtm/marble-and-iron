using System;
using System.Collections.Generic;
using MarbleIron.Core;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.People;

namespace MarbleIron.Sim.Geography
{
    /// <summary>The broad goal you give a tributary settlement and its governor (D52).</summary>
    public enum ProvinceOrder : byte
    {
        /// <summary>Keep the peace: lighter tribute, the people settle under your rule fastest. The default for a conquest.</summary>
        Peace = 0,
        /// <summary>Squeeze tribute: half as much again, slower growth, the people resent it.</summary>
        Tribute = 1,
        /// <summary>Grow: half the tribute, faster growth. The default for a settlement you found.</summary>
        Growth = 2,
        /// <summary>Build walls: lighter tribute, and every 3 months its defences rise a level (up to 5).</summary>
        Fortify = 3,
        /// <summary>Raise troops: lighter tribute, the people dislike it, and its men can serve in your formations.</summary>
        Levy = 4,
    }

    /// <summary>A settlement of your realm other than your home (D52): how content its people are, its orders, its history.</summary>
    public sealed class Province
    {
        public int SettlementId { get; }
        public ProvinceOrder Order { get; internal set; }
        /// <summary>How well its people accept your rule, 0–100. Under <see cref="Provinces.UnrestBelow"/> they may throw it off.</summary>
        public int Contentment { get; internal set; }
        /// <summary>Taken by force (rather than founded by you).</summary>
        public bool Conquered { get; }
        /// <summary>The overlord it had before you took it (−1 free), where it goes back if its people rise.</summary>
        public int PreviousOverlordId { get; }
        public int SinceDay { get; }
        /// <summary>Day its orders last changed.</summary>
        public int OrderDay { get; internal set; }
        /// <summary>Grain a greedy governor kept for himself last month.</summary>
        public int Skimmed { get; internal set; }
        /// <summary>Month-on-month change last month, for the screens.</summary>
        public int ContentmentChange { get; internal set; }
        public int LoyaltyChange { get; internal set; }

        internal Province(int settlementId, ProvinceOrder order, int contentment, bool conquered, int previousOverlordId, int day)
        {
            SettlementId = settlementId; Order = order; Contentment = contentment; Conquered = conquered;
            PreviousOverlordId = previousOverlordId; SinceDay = day; OrderDay = day;
        }
    }

    /// <summary>
    /// Ruling the settlements of your realm (D52, owner 2026-12-15: "properly conquer other settlements and appoint a
    /// governor... they can potentially revolt against you if their personality would dictate that... give them broad
    /// commands on what their goals are in the new tributary settlement").
    /// Every settlement of your realm but your home is a province with an order (peace, tribute, growth, walls or
    /// troops), the contentment of its people and, if you appoint one, a governor whose temperament decides which
    /// orders he likes and how his loyalty moves. Once a month, before tribute: contentment and loyalty move, walls
    /// rise, and then a disloyal governor may rise and take the town out of your realm as its own ruler, or a
    /// discontented people may throw off your rule and go back to their old overlord. Your army holding the town
    /// stops both. Engine-free; changed only by commands and the monthly task. Every number PROVISIONAL.
    /// </summary>
    public sealed class Provinces
    {
        public const int ConqueredContentment = 25, FoundedContentment = 70, JoinedContentment = 35;
        /// <summary>Under this a people may rise: (UnrestBelow − contentment) × 3 % a month.</summary>
        public const int UnrestBelow = 15, UnrestFactor = 3;
        /// <summary>Under this a governor may rise: (RevoltBelow − loyalty) × his temperament's factor % a month.</summary>
        public const int RevoltBelow = 25;
        public const int MaxFortification = 5, MonthsPerWallLevel = 3;
        /// <summary>A governor's gift: gold, and the loyalty it buys (more for the greedy).</summary>
        public const int GiftGold = 40, GiftLoyalty = 15, GreedyGiftLoyalty = 25;
        /// <summary>% of the tribute a greedy governor keeps.</summary>
        public const int GreedySkimPercent = 20;
        /// <summary>A levying settlement's men who may serve in your formations: one in this many.</summary>
        public const int LevyShare = 20;
        /// <summary>Loyalty a proud governor loses when you change his orders.</summary>
        public const int ProudOrderChange = 5;

        private readonly World _world;
        private readonly Dictionary<int, Province> _byId = new Dictionary<int, Province>();
        private readonly List<string> _news = new List<string>();
        private Pcg32 _rng;

        public Provinces(World world) { _world = world; }

        public static void Register(Simulation sim)
        {
            if (sim.World.Provinces == null) return;
            // Day 28, before the world's tribute on day 29, so this month's orders and skimming count.
            sim.Scheduler.Monthly("provinces", w => w.Provinces.Monthly(), dayOfMonth: 28);
        }

        public int Revision { get; private set; }
        private void Touch() => Revision++;

        /// <summary>The latest news first: revolts, walls finished, governors won over.</summary>
        public IReadOnlyList<string> News => _news;

        private WorldPolitics Politics => _world.Politics;

        private bool IsProvince(MapSettlement s) => s != null && !s.IsPlayerHome && Politics.InPlayerRealm(s);

        /// <summary>The province for a settlement of your realm (made on first sight), or null if it isn't one.</summary>
        public Province Of(int settlementId)
        {
            var p = Politics;
            if (p == null || settlementId < 0 || settlementId >= p.Settlements.Count) return null;
            var s = p.Settlements[settlementId];
            if (!IsProvince(s)) return null;
            if (_byId.TryGetValue(settlementId, out var prov)) return prov;
            // Brought along with a conquest (its own tributaries come with it), or made yours some other way.
            prov = new Province(settlementId, ProvinceOrder.Peace, JoinedContentment, true, -1, _world.Date.Day);
            _byId[settlementId] = prov;
            return prov;
        }

        /// <summary>A village you founded: content, told to grow.</summary>
        internal Province Founded(MapSettlement s)
        {
            if (!IsProvince(s)) return null;
            var prov = new Province(s.Id, ProvinceOrder.Growth, FoundedContentment, false, -1, _world.Date.Day);
            _byId[s.Id] = prov;
            Touch();
            return prov;
        }

        public IEnumerable<Province> All
        {
            get
            {
                var p = Politics;
                if (p == null) yield break;
                foreach (var s in p.Settlements) if (IsProvince(s)) yield return Of(s.Id);
            }
        }

        /// <summary>
        /// A settlement just taken by force (by an army taking its forum, or the levy stand-in): it starts resentful,
        /// told to keep the peace, and remembers its old overlord. Call after <see cref="WorldPolitics.Subjugate"/>.
        /// </summary>
        public Province Annexed(MapSettlement s, int previousOverlordId)
        {
            if (!IsProvince(s)) return null;
            var prov = new Province(s.Id, ProvinceOrder.Peace, ConqueredContentment, true, previousOverlordId, _world.Date.Day);
            _byId[s.Id] = prov;
            AddNews($"{s.Name} is your tributary. Its people resent you; keep the peace and appoint a governor.");
            Touch();
            return prov;
        }

        /// <summary>Whether your army holds the town now (an expedition, or a formation left as garrison).</summary>
        public bool Garrisoned(int settlementId) => _world.Expeditions?.HoldingAt(settlementId) != null;

        // ---- Effects, read by tribute, growth and the army ----

        /// <summary>% of the plain tribute paid under each order.</summary>
        public static int TributePercent(ProvinceOrder o) => o switch
        {
            ProvinceOrder.Tribute => 150,
            ProvinceOrder.Growth => 50,
            _ => 75,
        };

        /// <summary>Extra growth a year, in % points, under each order.</summary>
        public static int GrowthPoints(ProvinceOrder o) => o == ProvinceOrder.Growth ? 2 : o == ProvinceOrder.Tribute ? -1 : 0;

        /// <summary>
        /// The tribute a province pays this month from <paramref name="plain"/> (size and governor already counted):
        /// its order's share, less what a greedy governor keeps. Records the skim.
        /// </summary>
        internal int Tribute(MapSettlement s, int plain)
        {
            var prov = Of(s.Id);
            if (prov == null) return plain;
            int t = plain * TributePercent(prov.Order) / 100;
            var gov = _world.Court?.GovernorOf(s.Id);
            prov.Skimmed = gov != null && gov.Temperament == Temperament.Greedy ? t * GreedySkimPercent / 100 : 0;
            return t - prov.Skimmed;
        }

        /// <summary>Extra growth a year for the settlement, in % points (0 if it isn't one of yours).</summary>
        public int GrowthPercent(int settlementId)
        {
            var prov = Of(settlementId);
            if (prov == null) return 0;
            return GrowthPoints(prov.Order) - (prov.Contentment < ConqueredContentment ? 1 : 0);
        }

        /// <summary>Men of levying settlements who may serve in your formations (one in <see cref="LevyShare"/>).</summary>
        public int LevyMen
        {
            get
            {
                int n = 0;
                foreach (var prov in All) if (prov.Order == ProvinceOrder.Levy) n += Politics.Settlements[prov.SettlementId].Size / LevyShare;
                return n;
            }
        }

        /// <summary>Extra recruits trained a day: one per levying settlement.</summary>
        public int LevyTrainingPerDay
        {
            get { int n = 0; foreach (var prov in All) if (prov.Order == ProvinceOrder.Levy) n++; return n; }
        }

        // ---- What next month brings (also shown on the screens) ----

        /// <summary>How the people's contentment will move this month, and the main reasons.</summary>
        public int ContentmentOutlook(Province prov, List<string> why = null)
        {
            int d = 0;
            void Add(int v, string reason) { if (v == 0) return; d += v; why?.Add((v > 0 ? "+" : "") + v + " " + reason); }
            if (prov.Contentment < 50) Add(1, "getting used to your rule");
            Add(prov.Order switch { ProvinceOrder.Peace => 4, ProvinceOrder.Growth => 1, ProvinceOrder.Tribute => -3, ProvinceOrder.Levy => -2, _ => 0 },
                "from your orders");
            var gov = _world.Court?.GovernorOf(prov.SettlementId);
            if (gov == null) Add(-1, "no governor");
            else
            {
                Add(gov.SkillOf(Skill.Influence) / 3, "governor's Influence");
                if (gov.Temperament == Temperament.Greedy) Add(-1, "a greedy governor");
            }
            if (Garrisoned(prov.SettlementId)) Add(3, "your garrison");
            return d;
        }

        /// <summary>How the governor's loyalty will move this month, and the main reasons; 0 with no governor.</summary>
        public int LoyaltyOutlook(Province prov, List<string> why = null)
        {
            var gov = _world.Court?.GovernorOf(prov.SettlementId);
            if (gov == null) return 0;
            int d = 0;
            void Add(int v, string reason) { if (v == 0) return; d += v; why?.Add((v > 0 ? "+" : "") + v + " " + reason); }
            Add(Temperaments.Drift(gov.Temperament), Temperaments.Name(gov.Temperament).ToLowerInvariant());
            int likes = Temperaments.Likes(gov.Temperament, prov.Order);
            Add(likes * 2, likes > 0 ? "likes his orders" : "dislikes his orders");
            if (prov.Contentment >= 60) Add(1, "a contented town");
            else if (prov.Contentment < ConqueredContentment) Add(-1, "a restless town");
            if (gov.Temperament == Temperament.Ambitious)
            {
                var s = Politics.Settlements[prov.SettlementId];
                if (s.Size * 4 > Math.Max(1, Politics.PlayerHome.Size)) Add(-2, "his town rivals yours");
            }
            if (gov.Temperament == Temperament.Pious && (_world.Court?.SeatSkill(Seat.HighPriest) ?? 0) >= 5) Add(1, "a worthy High Priest");
            return d;
        }

        /// <summary>% chance this month that the governor rises against you.</summary>
        public int GovernorRevoltChance(Province prov)
        {
            var gov = _world.Court?.GovernorOf(prov.SettlementId);
            if (gov == null || gov.Loyalty >= RevoltBelow || Garrisoned(prov.SettlementId)) return 0;
            int f = Temperaments.RevoltFactor(gov.Temperament);
            if (f == 0) return 0;
            int chance = (RevoltBelow - gov.Loyalty) * f;
            if (prov.Contentment < 50) chance += (50 - prov.Contentment) / 10;   // a resentful town follows him readily
            return Math.Min(90, chance);
        }

        /// <summary>% chance this month that the people throw off your rule.</summary>
        public int UnrestChance(Province prov)
        {
            if (prov.Contentment >= UnrestBelow || Garrisoned(prov.SettlementId)) return 0;
            return (UnrestBelow - prov.Contentment) * UnrestFactor;
        }

        // ---- Commands ----

        public CommandResult CanOrder(int settlementId, ProvinceOrder order)
        {
            var prov = Of(settlementId);
            if (prov == null) return CommandResult.Reject("Not a settlement of your realm");
            if (prov.Order == order) return CommandResult.Reject("Those are already its orders");
            if ((int)order > (int)ProvinceOrder.Levy) return CommandResult.Reject("No such order");
            return CommandResult.Ok;
        }

        internal void SetOrder(int settlementId, ProvinceOrder order)
        {
            var prov = Of(settlementId);
            prov.Order = order;
            prov.OrderDay = _world.Date.Day;
            var gov = _world.Court?.GovernorOf(settlementId);
            if (gov != null && gov.Temperament == Temperament.Proud) gov.Loyalty = Math.Max(0, gov.Loyalty - ProudOrderChange);
            Touch();
        }

        public CommandResult CanGift(int settlementId)
        {
            if (Of(settlementId) == null) return CommandResult.Reject("Not a settlement of your realm");
            var gov = _world.Court?.GovernorOf(settlementId);
            if (gov == null) return CommandResult.Reject("It has no governor");
            if (gov.Loyalty >= 100) return CommandResult.Reject(gov.Name + " could not be more loyal");
            if (_world.Stockpile.Amount(ResourceKind.GoldMetal) < GiftGold) return CommandResult.Reject($"Needs {GiftGold} gold");
            return CommandResult.Ok;
        }

        internal void Gift(int settlementId)
        {
            var gov = _world.Court.GovernorOf(settlementId);
            _world.Stockpile.TryTake(ResourceKind.GoldMetal, GiftGold);
            gov.Loyalty = Math.Min(100, gov.Loyalty + (gov.Temperament == Temperament.Greedy ? GreedyGiftLoyalty : GiftLoyalty));
            Touch();
        }

        // ---- Monthly ----

        public void Monthly()
        {
            var p = Politics;
            if (p == null) return;
            _rng ??= _world.Random(RandomStreams.Provinces);
            // Forget settlements that left the realm.
            var gone = new List<int>();
            foreach (var id in _byId.Keys) if (!IsProvince(p.Settlements[id])) gone.Add(id);
            foreach (var id in gone) _byId.Remove(id);

            var list = new List<Province>(All);
            foreach (var prov in list)
            {
                var s = p.Settlements[prov.SettlementId];
                int dc = ContentmentOutlook(prov);
                prov.Contentment = Math.Max(0, Math.Min(100, prov.Contentment + dc));
                prov.ContentmentChange = dc;
                var gov = _world.Court?.GovernorOf(s.Id);
                int dl = LoyaltyOutlook(prov);
                if (gov != null) gov.Loyalty = Math.Max(0, Math.Min(100, gov.Loyalty + dl));
                prov.LoyaltyChange = dl;
                if (prov.Order == ProvinceOrder.Fortify && s.Fortification < MaxFortification
                    && (_world.Date.Day - prov.OrderDay) / GameDate.DaysPerMonth % MonthsPerWallLevel == MonthsPerWallLevel - 1)
                {
                    s.Fortification++;
                    p.Touch();
                    AddNews($"{s.Name} finished its walls to level {s.Fortification}.");
                }
            }

            // Then revolts: a governor's first, then the people's. Each town at most one a month.
            foreach (var prov in list)
            {
                var s = p.Settlements[prov.SettlementId];
                if (!IsProvince(s)) continue;   // gone with another that rose this month
                int g = GovernorRevoltChance(prov);
                if (g > 0 && _rng.NextInt(100) < g) { GovernorRises(s); continue; }
                int u = UnrestChance(prov);
                if (u > 0 && _rng.NextInt(100) < u) PeopleRise(s, prov);
            }
            Touch();
        }

        /// <summary>The governor takes the town (and its own tributaries) out of your realm, and rules it himself.</summary>
        private void GovernorRises(MapSettlement s)
        {
            var gov = _world.Court.GovernorOf(s.Id);
            s.OverlordId = -1;
            Politics.SetPersonality(s, RebelPersonality(gov.Temperament));   // the town now acts as he would (D51)
            Politics.Touch();
            _world.Court.Rebel(gov, s);
            AddNews($"{gov.Name}, your {Temperaments.Name(gov.Temperament).ToLowerInvariant()} governor, has risen and rules {s.Name} against you.");
        }

        /// <summary>The people throw you off: back to the overlord they had before, if it isn't yours now, or free.</summary>
        private void PeopleRise(MapSettlement s, Province prov)
        {
            var p = Politics;
            int old = prov.PreviousOverlordId;
            bool back = old >= 0 && old != s.Id && !p.InPlayerRealm(p.Settlements[old]);
            s.OverlordId = back ? old : -1;
            p.Touch();
            var gov = _world.Court?.GovernorOf(s.Id);
            AddNews(back ? $"The people of {s.Name} have risen and gone back to {p.Settlements[old].Name}." : $"The people of {s.Name} have risen and thrown off your rule.");
            if (gov != null) _world.Court.Dismiss(gov.Id, $"Fled {s.Name} when its people rose");
        }

        /// <summary>How a town acts once a governor of this temperament rules it against you (D51 personalities).</summary>
        public static Personality RebelPersonality(Temperament t) => t switch
        {
            Temperament.Ambitious => Personality.Conqueror,
            Temperament.Greedy => Personality.Raider,
            Temperament.Proud => Personality.Schemer,
            Temperament.Pious => Personality.Devout,
            _ => Personality.Builder,
        };

        private void AddNews(string text)
        {
            _news.Insert(0, $"Year {_world.Date.Year}, month {_world.Date.Month}: {text}");
            if (_news.Count > 12) _news.RemoveAt(_news.Count - 1);
        }

        public static string OrderName(ProvinceOrder o) => o switch
        {
            ProvinceOrder.Peace => "Keep the peace",
            ProvinceOrder.Tribute => "Squeeze tribute",
            ProvinceOrder.Growth => "Grow",
            ProvinceOrder.Fortify => "Build walls",
            _ => "Raise troops",
        };

        public static string OrderEffect(ProvinceOrder o) => o switch
        {
            ProvinceOrder.Peace => "75% tribute; people settle fastest (+4 a month)",
            ProvinceOrder.Tribute => "150% tribute; growth -1% a year; people resent it (-3 a month)",
            ProvinceOrder.Growth => "50% tribute; growth +2% a year",
            ProvinceOrder.Fortify => $"75% tribute; walls up a level every {MonthsPerWallLevel} months (to {MaxFortification})",
            _ => $"75% tribute; 1 in {LevyShare} of its people may serve in your formations; people dislike it (-2 a month)",
        };

        public static readonly ProvinceOrder[] Orders =
            { ProvinceOrder.Peace, ProvinceOrder.Tribute, ProvinceOrder.Growth, ProvinceOrder.Fortify, ProvinceOrder.Levy };
    }

    /// <summary>Gives a settlement of your realm its broad goal (D52).</summary>
    public sealed class SetProvinceOrderCommand : ICommand
    {
        public readonly int SettlementId;
        public readonly ProvinceOrder Order;
        public SetProvinceOrderCommand(int settlementId, ProvinceOrder order) { SettlementId = settlementId; Order = order; }

        public CommandResult Validate(World world) =>
            world.Provinces == null ? CommandResult.Reject("No world map") : world.Provinces.CanOrder(SettlementId, Order);

        public void Apply(World world) => world.Provinces.SetOrder(SettlementId, Order);
    }

    /// <summary>Sends a settlement's governor a gift of gold to win his loyalty (D52).</summary>
    public sealed class GiftGovernorCommand : ICommand
    {
        public readonly int SettlementId;
        public GiftGovernorCommand(int settlementId) { SettlementId = settlementId; }

        public CommandResult Validate(World world) =>
            world.Provinces == null ? CommandResult.Reject("No world map") : world.Provinces.CanGift(SettlementId);

        public void Apply(World world) => world.Provinces.Gift(SettlementId);
    }
}
