using System;
using System.Collections.Generic;
using MarbleIron.Core;
using MarbleIron.Sim.Economy;

namespace MarbleIron.Sim.Geography
{
    /// <summary>Where a rival realm stands with you (D51).</summary>
    public enum Stance : byte { Peace = 0, War = 1, Alliance = 2 }

    /// <summary>What a marching rival army means to do (D51).</summary>
    public enum ThreatKind : byte
    {
        /// <summary>Raid your home town: a battle you fight, and plunder if they win.</summary>
        Raid = 0,
        /// <summary>Besiege your home town (D45): camp, push the lines, storm the walls.</summary>
        Siege = 1,
        /// <summary>Take one of your tributaries from you.</summary>
        Conquest = 2,
        /// <summary>Plunder one of your tributaries: it loses people and pays nothing that month.</summary>
        Plunder = 3,
    }

    /// <summary>How one rival realm feels about you and what is agreed between you (D51).</summary>
    public sealed class Relation
    {
        /// <summary>The realm's capital.</summary>
        public int CapitalId { get; internal set; }
        /// <summary>−100 (hatred) to 100 (friendship). Drifts towards what its personality makes of you.</summary>
        public int Attitude { get; internal set; }
        public Stance Stance { get; internal set; }
        /// <summary>Day the current stance began.</summary>
        public int SinceDay { get; internal set; }
        /// <summary>No war before this day (after a peace).</summary>
        public int TruceUntil { get; internal set; }
        /// <summary>Their attacks you beat off in this war.</summary>
        public int Defeats { get; internal set; }
        /// <summary>Their attacks that won in this war.</summary>
        public int Victories { get; internal set; }
        /// <summary>Gifts lose their effect when sent too often.</summary>
        public int LastGiftDay { get; internal set; } = -100000;
        /// <summary>Gold their merchants brought you last month (Traders at peace).</summary>
        public int MerchantGold { get; internal set; }
    }

    /// <summary>A rival army on the march against you (D51), shown on the map and by the advisor until it arrives.</summary>
    public sealed class Threat
    {
        public int Id { get; internal set; }
        public ThreatKind Kind { get; internal set; }
        /// <summary>The settlement it marched from.</summary>
        public int FromId { get; internal set; }
        public int CapitalId { get; internal set; }
        /// <summary>Your settlement it marches on.</summary>
        public int TargetId { get; internal set; }
        public int Men { get; internal set; }
        public int ArriveDay { get; internal set; }
        /// <summary>"The army of X", for battles and messages.</summary>
        public string Leader { get; internal set; }
    }

    /// <summary>
    /// Rival realms that act (D51, owner 2026-12-15: "rival towns that act ... some are aggressive conquerors, some are
    /// traders, etc."). Each realm acts by its capital's <see cref="Personality"/>. Once a month every realm within
    /// reach of you reconsiders: its attitude drifts towards what its personality makes of you (your strength, your
    /// size, gifts, wars); below its war line it declares war; at war it marches on you now and then (a raid on your
    /// town, a siege, or an attack on one of your tributaries); war-weary, it sues for peace. Traders at peace send
    /// merchants who bring gold and ask a lighter tariff; allies ask none. Among themselves, conquerors subjugate,
    /// raiders plunder, builders found villages (see <see cref="WorldPolitics"/>'s yearly changes). Nothing marches
    /// on you in the first <see cref="GraceYears"/> years, and every march gives warning. Engine-free; changed only by
    /// commands and its scheduled tasks. Every number is PROVISIONAL.
    /// </summary>
    public sealed class RivalRealms
    {
        /// <summary>No rival declares war on you before this many years have passed.</summary>
        public const int GraceYears = 3;
        /// <summary>Realms with a settlement within this many cells (288 km) of yours take notice of you.</summary>
        public const int Reach = 36;
        /// <summary>How fast a rival army marches, km a day (cells are 8 km).</summary>
        public const int MarchKmPerDay = 20;
        public const int MinMarchDays = 8;
        public const int GiftGold = 50, GiftAttitude = 15, GiftCooldownDays = 180;
        public const int AllianceAttitude = 50;
        public const int TruceDays = 2 * GameDate.DaysPerYear;
        public const int MaxNews = 30;

        private readonly World _world;
        private readonly Pcg32 _rng;
        private readonly Dictionary<int, Relation> _relations = new Dictionary<int, Relation>();
        private readonly List<Threat> _threats = new List<Threat>();
        private readonly List<string> _news = new List<string>();
        private int _nextThreatId = 1;
        // The raid or siege a rival brought to your town, watched until it ends.
        private Combat.Battle _raid;
        private Combat.Siege _siege;
        private Threat _raidThreat, _siegeThreat;

        public RivalRealms(World world)
        {
            _world = world;
            _rng = new Pcg32(StableHash.Combine(world.Seed, 0x52495641UL), RandomStreams.Rivals);
        }

        /// <summary>When true no rival marches on you or declares war (a peaceful game, and tests of other things).</summary>
        public bool Peaceful { get; set; }
        public int Revision { get; private set; }
        public IReadOnlyList<Threat> Threats => _threats;
        /// <summary>What happened lately, newest first, each with its date.</summary>
        public IReadOnlyList<string> News => _news;
        /// <summary>Gold merchants of trading realms brought last month.</summary>
        public int MerchantGoldLastMonth { get; private set; }

        private WorldPolitics P => _world.Politics;
        private void Touch() => Revision++;

        private void Say(string text)
        {
            _news.Insert(0, $"Year {_world.Date.Year}, month {_world.Date.Month}: {text}");
            if (_news.Count > MaxNews) _news.RemoveAt(_news.Count - 1);
            Touch();
        }

        public static void Register(Simulation sim)
        {
            if (sim.World.Rivals == null) return;
            sim.Scheduler.Daily("rival armies", w => w.Rivals.Daily());
            sim.Scheduler.Monthly("rival realms", w => w.Rivals.Monthly(), dayOfMonth: 15);
        }

        // ---- Questions --------------------------------------------------------------------------

        /// <summary>
        /// How a realm stands with you; null for your own realm. Only reads: a realm you have had nothing to do with
        /// gets a fresh relation that is not kept, so looking at the map never changes the game.
        /// </summary>
        public Relation RelationWith(MapSettlement s)
        {
            if (s == null || P.InPlayerRealm(s)) return null;
            var cap = P.RealmOf(s);
            return _relations.TryGetValue(cap.Id, out var r) ? r
                : new Relation { CapitalId = cap.Id, Attitude = Baseline(cap), Stance = Stance.Peace, SinceDay = _world.Date.Day };
        }

        /// <summary>The kept relation with a realm, made on first dealings.</summary>
        internal Relation Ensure(MapSettlement s)
        {
            var r = RelationWith(s);
            if (r != null && !_relations.ContainsKey(r.CapitalId)) _relations[r.CapitalId] = r;
            return r;
        }

        public Stance StanceWith(MapSettlement s) => RelationWith(s)?.Stance ?? Stance.Alliance;

        public bool AtWar(MapSettlement s) => StanceWith(s) == Stance.War;

        /// <summary>The men a realm can put in the field: one in twenty of its people.</summary>
        public int LevyOf(MapSettlement capital) => P.RealmPeople(capital) / 20;

        /// <summary>Your town's strength in rivals' eyes: soldiers at home, one in ten people armed, and the walls.</summary>
        public int HomeDefence()
        {
            int n = 0;
            if (_world.Army != null)
                foreach (var f in _world.Army.Formations) if (f.AtHome && !f.Type.IsBaggage) n += f.Strength;
            n += (_world.Population?.Total ?? P.PlayerHome.Size) / 10;
            n += (_world.Walls?.Count ?? 0) / 4;
            return n;
        }

        /// <summary>Whether a realm is near enough to you to care.</summary>
        public bool InReach(MapSettlement capital) =>
            P.RealmDistance2(capital, P.PlayerHome.Cell.X, P.PlayerHome.Cell.Y) <= Reach * Reach;

        /// <summary>What a realm's personality makes of you, the attitude it drifts towards.</summary>
        public int Baseline(MapSettlement capital)
        {
            int b = capital.Personality switch
            {
                Personality.Conqueror => -25,
                Personality.Raider => -30,
                Personality.Trader => 30,
                Personality.Builder => 15,
                Personality.Devout => 0,
                _ => 10,   // Schemer
            };
            int levy = Math.Max(1, LevyOf(capital)), you = HomeDefence() + P.RealmPeople(P.RealmOf(P.PlayerHome)) / 40;
            // Conquerors and schemers resent a strong rival and despise a weak one; traders like a big market.
            if (capital.Personality == Personality.Conqueror && you > levy) b -= 10;
            if (capital.Personality == Personality.Schemer && you * 3 < levy) b -= 40;
            if (capital.Personality == Personality.Trader && P.RealmPeople(P.RealmOf(P.PlayerHome)) > 1000) b += 10;
            return b;
        }

        /// <summary>Below this attitude a realm at peace declares war: the more aggressive, the sooner.</summary>
        public static int WarLine(Personality p) => Personalities.Traits(p).Aggression * 8 - 85;

        /// <summary>Gold a realm asks to make peace: its levy over four, raiders and conquerors ask double.</summary>
        public int PeacePrice(MapSettlement capital)
        {
            int price = 20 + LevyOf(capital) / 4;
            var p = capital.Personality;
            if (p == Personality.Raider || p == Personality.Conqueror) price *= 2;
            return price;
        }

        /// <summary>Gold to turn a marching army back: raiders take half a coin a man, others a coin; a conqueror won't sell a siege.</summary>
        public int BuyOffPrice(Threat t)
        {
            var cap = P.Settlements[t.CapitalId];
            return cap.Personality == Personality.Raider ? Math.Max(10, t.Men / 2) : Math.Max(20, t.Men);
        }

        public CommandResult CanBuyOff(Threat t)
        {
            if (t == null || !_threats.Contains(t)) return CommandResult.Reject("That army is not marching");
            if (t.Kind == ThreatKind.Siege && P.Settlements[t.CapitalId].Personality == Personality.Conqueror)
                return CommandResult.Reject("Conquerors want your town, not your gold");
            int price = BuyOffPrice(t);
            if (_world.Stockpile.Amount(ResourceKind.GoldMetal) < price) return CommandResult.Reject($"Needs {price} gold");
            return CommandResult.Ok;
        }

        /// <summary>Tariff a market of this settlement's realm keeps on what you sell there, in percent (D40 with D51).</summary>
        public int TariffPercent(MapSettlement partner, int standard)
        {
            var r = RelationWith(partner);
            if (r == null) return 0;
            if (r.Stance == Stance.Alliance) return 0;
            if (r.Stance == Stance.War) return standard * 3;
            return P.RealmOf(partner).Personality == Personality.Trader ? standard / 2 : standard;
        }

        // ---- Each day: armies arrive, battles end ----------------------------------------------

        internal void Daily()
        {
            WatchBattles();
            int today = _world.Date.Day;
            for (int i = 0; i < _threats.Count; i++)
            {
                var t = _threats[i];
                if (t.ArriveDay > today) continue;
                if (Arrive(t)) { _threats.RemoveAt(i); i--; Touch(); }
                else t.ArriveDay = today + 5;   // held up: a battle or siege is on; it waits nearby
            }
            NoticePlayerAttacks();
        }

        /// <summary>Your armies marching on a realm at peace with you start a war with it.</summary>
        private void NoticePlayerAttacks()
        {
            if (_world.Expeditions == null) return;
            foreach (var e in _world.Expeditions.All)
            {
                if (e.Stage != Military.ExpeditionStage.Marching && e.Stage != Military.ExpeditionStage.Fighting) continue;
                var target = P.Settlements[e.TargetId];
                var r = RelationWith(target);
                if (r == null || r.Stance == Stance.War) continue;
                r = Ensure(target);
                string was = r.Stance == Stance.Alliance ? "Your ally " : "";
                SetStance(r, Stance.War);
                r.Attitude = Math.Min(r.Attitude, -60);
                Say($"{was}{P.RealmName(P.Settlements[r.CapitalId])} is at war with you: you marched on {target.Name}.");
            }
        }

        private bool Arrive(Threat t)
        {
            var target = P.Settlements[t.TargetId];
            var r = _relations.TryGetValue(t.CapitalId, out var rel) ? rel : null;
            bool stillWar = r != null && r.Stance == Stance.War && P.Settlements[t.CapitalId].IsIndependent;
            if (!stillWar || !P.InPlayerRealm(target)) { Say($"{t.Leader} turned back before reaching {target.Name}."); return true; }
            switch (t.Kind)
            {
                case ThreatKind.Raid:
                    if (_world.Battle != null || _world.Siege != null || _world.Terrain == null) return false;
                    _world.Battle = Combat.Battle.CreateRaid(_world, t.Leader, t.Men);
                    _raid = _world.Battle;
                    _raidThreat = t;
                    return true;
                case ThreatKind.Siege:
                    if (_world.Battle != null || _world.Terrain == null || _world.Control == null) return false;
                    if (_world.Siege != null) return false;
                    _siege = Combat.Siege.Start(_world, t.Leader, t.Men);
                    _siegeThreat = t;
                    Say($"{t.Leader} has laid siege to {target.Name} with {_siege.Men:N0} men.");
                    return true;
                default:
                    FightForTributary(t, target, r);
                    return true;
            }
        }

        /// <summary>An attack on one of your tributaries: their men against its defence and any garrison of yours.</summary>
        private void FightForTributary(Threat t, MapSettlement target, Relation r)
        {
            int defence = P.DefenceOf(target);
            var held = _world.Expeditions?.HoldingAt(target.Id);
            if (held != null)
                foreach (int id in held.FormationIds) { var f = _world.Army?.Find(id); if (f != null) defence += f.Strength * 2; }
            int roll = 75 + _rng.NextInt(51);   // 75..125 percent: luck of the day
            bool won = t.Men * roll / 100 > defence;
            if (!won)
            {
                r.Defeats++;
                Say($"{target.Name} beat off {t.Leader}.");
                return;
            }
            r.Victories++;
            if (t.Kind == ThreatKind.Conquest)
            {
                P.Subjugate(target, NearestOf(P.Settlements[t.CapitalId], target));
                Say($"{t.Leader} took {target.Name} from you. It now pays tribute to {P.Settlements[target.OverlordId].Name}.");
            }
            else
            {
                int lost = target.Size / 10;
                target.Size -= lost;
                P.Touch();
                Say($"{t.Leader} plundered {target.Name}: {lost:N0} people were killed or carried off.");
            }
        }

        /// <summary>Raids and sieges a rival brought to your town: when they end, the war remembers.</summary>
        private void WatchBattles()
        {
            if (_raid != null && _raid.Finished && _world.Battle != _raid)
            {
                if (_relations.TryGetValue(_raidThreat.CapitalId, out var r))
                {
                    bool youWon = _raid.Outcome == Combat.BattleOutcome.DefendersWon;
                    if (youWon) { r.Defeats++; r.Attitude += 5; Say($"You beat off {_raidThreat.Leader}'s raid."); }
                    else { r.Victories++; Say($"{_raidThreat.Leader} raided your town and carried off {_raid.LootedGold} gold and {_raid.LootedFood} food."); }
                }
                _raid = null; _raidThreat = null;
            }
            if (_siege != null && _siege.Ended != null)
            {
                if (_relations.TryGetValue(_siegeThreat.CapitalId, out var r))
                {
                    if (_siege.Sacked)
                    {
                        r.Victories++;
                        var cap = P.Settlements[_siegeThreat.CapitalId];
                        var taken = NearestTributary(P.Settlements[_siegeThreat.FromId]);
                        if (taken != null)
                        {
                            P.Subjugate(taken, NearestOf(cap, taken));
                            Say($"{_siegeThreat.Leader} sacked your town and took {taken.Name} from you as the price of peace.");
                        }
                        else Say($"{_siegeThreat.Leader} sacked your town.");
                        MakePeace(r, "They have what they came for: peace");
                    }
                    else { r.Defeats++; r.Attitude += 5; Say(_siege.Ended); }
                }
                _siege = null; _siegeThreat = null;
            }
        }

        // ---- Each month: realms reconsider ------------------------------------------------------

        internal void Monthly()
        {
            MerchantGoldLastMonth = 0;
            int today = _world.Date.Day;
            bool grace = Peaceful || _world.Date.Year <= GraceYears;
            foreach (var cap in RivalCapitals())
            {
                var r = Ensure(cap);
                var traits = Personalities.Traits(cap.Personality);
                // Attitude drifts a quarter of the way to what it makes of you; old wounds heal slowly for the devout.
                int target = Baseline(cap), step = (target - r.Attitude) / (cap.Personality == Personality.Devout ? 8 : 4);
                if (step == 0 && target != r.Attitude) step = Math.Sign(target - r.Attitude);
                r.Attitude = Clamp(r.Attitude + step);
                r.MerchantGold = 0;

                switch (r.Stance)
                {
                    case Stance.Peace:
                    case Stance.Alliance:
                        // Merchants: realms that love trade bring coin to your market while there is peace.
                        if (traits.Commerce >= 6 && r.Attitude >= 10 && (_world.Trade?.Markets ?? 0) > 0)
                        {
                            int gold = Math.Min(25, 2 + P.RealmPeople(cap) * traits.Commerce / 40000) * (r.Stance == Stance.Alliance ? 2 : 1);
                            r.MerchantGold = _world.Stockpile.Add(ResourceKind.GoldMetal, gold);
                            MerchantGoldLastMonth += r.MerchantGold;
                        }
                        if (r.Stance == Stance.Alliance)
                        {
                            bool weak = HomeDefence() * 3 < LevyOf(cap);
                            if (r.Attitude < 0 || (weak && _rng.NextInt(100) < (10 - traits.Loyalty) * 2))
                            {
                                SetStance(r, Stance.Peace);
                                Say($"{P.RealmName(cap)} broke its alliance with you.");
                            }
                            break;
                        }
                        if (grace || today < r.TruceUntil) break;
                        int line = WarLine(cap.Personality);
                        if (cap.Personality == Personality.Schemer && HomeDefence() * 2 < LevyOf(cap)) line += 40;   // you look weak
                        if (r.Attitude < line && LevyOf(cap) > 0)
                        {
                            SetStance(r, Stance.War);
                            Say($"{P.RealmName(cap)} ({Personalities.Name(cap.Personality).ToLowerInvariant()}) has declared war on you.");
                        }
                        break;

                    case Stance.War:
                        r.Attitude = Math.Min(r.Attitude, 0);
                        int months = (today - r.SinceDay) / GameDate.DaysPerMonth;
                        // War-weary: beaten twice, or two years of war, or a peaceful people.
                        int weary = r.Defeats * 15 + months * 2 + (10 - traits.Aggression) * 2 - r.Victories * 10;
                        if (months >= 6 && _rng.NextInt(100) < weary)
                        {
                            MakePeace(r, $"{P.RealmName(cap)} sues for peace");
                            break;
                        }
                        if (grace || Marching(cap.Id)) break;
                        if (_rng.NextInt(100) < traits.Aggression * 5) Launch(cap, r);
                        break;
                }
            }
        }

        private IEnumerable<MapSettlement> RivalCapitals()
        {
            var list = new List<MapSettlement>();
            var mine = P.RealmOf(P.PlayerHome);
            foreach (var s in P.Settlements)
                if (s.IsIndependent && s != mine && !s.Practice && (InReach(s) || _relations.ContainsKey(s.Id))) list.Add(s);
            return list;
        }

        private bool Marching(int capitalId)
        {
            foreach (var t in _threats) if (t.CapitalId == capitalId) return true;
            return (_raidThreat != null && _raidThreat.CapitalId == capitalId) || (_siegeThreat != null && _siegeThreat.CapitalId == capitalId);
        }

        /// <summary>A realm at war marches on you: what it attacks depends on what it is.</summary>
        private void Launch(MapSettlement cap, Relation r)
        {
            int levy = LevyOf(cap);
            if (levy < 20) return;
            var home = P.PlayerHome;
            int people = _world.Population?.Total ?? home.Size;
            var p = cap.Personality;
            // The nearest of your tributaries, and how hard it is to take.
            var trib = NearestTributary(cap);
            ThreatKind kind;
            MapSettlement target = home;
            int men;
            bool wantsLand = p == Personality.Conqueror || p == Personality.Schemer;
            if (wantsLand && trib != null && P.DefenceOf(trib) * 2 < levy / 2 && _rng.NextInt(100) < 60)
            {
                kind = ThreatKind.Conquest; target = trib; men = Math.Min(levy / 2, P.DefenceOf(trib) * 3);
            }
            else if (p == Personality.Conqueror && levy / 2 > HomeDefence() && _world.Control != null)
            {
                kind = ThreatKind.Siege; men = Math.Min(levy / 2, 40 + people / 3);
            }
            else if (p == Personality.Raider && trib != null && _rng.NextInt(100) < 35)
            {
                kind = ThreatKind.Plunder; target = trib; men = Math.Min(levy / 3, P.DefenceOf(trib) * 2);
            }
            else
            {
                kind = ThreatKind.Raid; men = Math.Min(levy / 3, 30 + people / 5);
            }
            men = Math.Max(20, men);
            var from = NearestOf(cap, target);
            int km = (int)Math.Sqrt(WorldPolitics.Distance2(from, target.Cell.X, target.Cell.Y)) * WorldMap.CellKm;
            var t = new Threat
            {
                Id = _nextThreatId++, Kind = kind, FromId = from.Id, CapitalId = cap.Id, TargetId = target.Id, Men = men,
                ArriveDay = _world.Date.Day + Math.Max(MinMarchDays, km / MarchKmPerDay), Leader = "The army of " + cap.Name,
            };
            _threats.Add(t);
            string what = kind == ThreatKind.Siege ? "to besiege" : kind == ThreatKind.Conquest ? "to take" : kind == ThreatKind.Plunder ? "to plunder" : "to raid";
            Say($"{t.Leader} marches from {from.Name} {what} {target.Name} with {men:N0} men. It arrives in {t.ArriveDay - _world.Date.Day} days.");
        }

        /// <summary>Your tributary nearest to a settlement, or null.</summary>
        private MapSettlement NearestTributary(MapSettlement near)
        {
            MapSettlement best = null; int bestD = int.MaxValue;
            foreach (var s in P.Settlements)
            {
                if (s.IsPlayerHome || !P.InPlayerRealm(s)) continue;
                int d = WorldPolitics.Distance2(s, near.Cell.X, near.Cell.Y);
                if (d < bestD) { bestD = d; best = s; }
            }
            return best;
        }

        /// <summary>The realm's settlement nearest to a place (towns and cities before villages).</summary>
        private MapSettlement NearestOf(MapSettlement capital, MapSettlement to)
        {
            MapSettlement best = capital; int bestD = int.MaxValue;
            foreach (var m in P.MembersOf(capital))
            {
                if (m.Kind == SettlementKind.Village || m == to) continue;
                int d = WorldPolitics.Distance2(m, to.Cell.X, to.Cell.Y);
                if (d < bestD) { bestD = d; best = m; }
            }
            return best;
        }

        internal void SetStance(Relation r, Stance s)
        {
            r.Stance = s;
            r.SinceDay = _world.Date.Day;
            r.Defeats = r.Victories = 0;
            Touch();
        }

        private void MakePeace(Relation r, string why)
        {
            SetStance(r, Stance.Peace);
            r.TruceUntil = _world.Date.Day + TruceDays;
            r.Attitude = Math.Max(r.Attitude, 0);
            _threats.RemoveAll(t => t.CapitalId == r.CapitalId);
            Say($"{why}. No war for {TruceDays / GameDate.DaysPerYear} years.");
        }

        private static int Clamp(int a) => Math.Max(-100, Math.Min(100, a));

        // ---- Your diplomacy (commands) ---------------------------------------------------------

        internal void Gift(MapSettlement s)
        {
            var r = Ensure(s);
            var cap = P.Settlements[r.CapitalId];
            _world.Stockpile.TryTake(ResourceKind.GoldMetal, GiftGold);
            int gain = cap.Personality switch
            {
                Personality.Trader => GiftAttitude + 5,
                Personality.Raider => GiftAttitude + 5,   // gold talks
                Personality.Conqueror => GiftAttitude / 2,
                Personality.Devout => GiftAttitude / 2,
                _ => GiftAttitude,
            };
            if (_world.Date.Day - r.LastGiftDay < GiftCooldownDays) gain /= 3;
            r.LastGiftDay = _world.Date.Day;
            r.Attitude = Clamp(r.Attitude + gain);
            Say($"You sent {GiftGold} gold to {P.RealmName(cap)}. Their attitude is now {r.Attitude}.");
        }

        internal CommandResult CanGift(MapSettlement s)
        {
            var r = RelationWith(s);
            if (r == null) return CommandResult.Reject("Your own realm");
            if (_world.Stockpile.Amount(ResourceKind.GoldMetal) < GiftGold) return CommandResult.Reject($"Needs {GiftGold} gold");
            return CommandResult.Ok;
        }

        internal CommandResult CanMakePeace(MapSettlement s)
        {
            var r = RelationWith(s);
            if (r == null) return CommandResult.Reject("Your own realm");
            if (r.Stance != Stance.War) return CommandResult.Reject("You are not at war with them");
            var cap = P.Settlements[r.CapitalId];
            // Winning conquerors don't stop; others listen once they've been beaten or are paid.
            if (cap.Personality == Personality.Conqueror && r.Victories > r.Defeats)
                return CommandResult.Reject("They are winning and want land, not gold");
            int price = PeacePrice(cap);
            if (_world.Stockpile.Amount(ResourceKind.GoldMetal) < price) return CommandResult.Reject($"They ask {price} gold");
            return CommandResult.Ok;
        }

        internal void BuyPeace(MapSettlement s)
        {
            var r = Ensure(s);
            var cap = P.Settlements[r.CapitalId];
            _world.Stockpile.TryTake(ResourceKind.GoldMetal, PeacePrice(cap));
            MakePeace(r, $"You paid {PeacePrice(cap)} gold for peace with {P.RealmName(cap)}");
        }

        internal CommandResult CanAlly(MapSettlement s)
        {
            var r = RelationWith(s);
            if (r == null) return CommandResult.Reject("Your own realm");
            if (r.Stance == Stance.Alliance) return CommandResult.Reject("Already your ally");
            if (r.Stance == Stance.War) return CommandResult.Reject("Make peace first");
            var cap = P.Settlements[r.CapitalId];
            if (cap.Personality == Personality.Raider) return CommandResult.Reject("Raiders make no alliances");
            if (r.Attitude < AllianceAttitude) return CommandResult.Reject($"They need to like you more ({r.Attitude} of {AllianceAttitude})");
            return CommandResult.Ok;
        }

        internal void Ally(MapSettlement s)
        {
            var r = Ensure(s);
            SetStance(r, Stance.Alliance);
            Say($"{P.RealmName(P.Settlements[r.CapitalId])} is now your ally: no tariffs, and their merchants come twice as often.");
        }

        internal void BuyOff(Threat t)
        {
            int price = BuyOffPrice(t);
            _world.Stockpile.TryTake(ResourceKind.GoldMetal, price);
            _threats.Remove(t);
            if (_relations.TryGetValue(t.CapitalId, out var r)) r.Attitude = Clamp(r.Attitude + 5);
            Say($"You paid {t.Leader} {price} gold to turn back.");
        }

        internal Threat FindThreat(int id) { foreach (var t in _threats) if (t.Id == id) return t; return null; }

        /// <summary>Stable hash of every relation and march, for determinism tests.</summary>
        public ulong ComputeHash()
        {
            ulong h = (ulong)_relations.Count;
            var keys = new List<int>(_relations.Keys);
            keys.Sort();
            foreach (int k in keys)
            {
                var r = _relations[k];
                h = StableHash.Combine(h, (ulong)k << 40 ^ (ulong)(r.Attitude + 128) << 32 ^ (ulong)r.Stance << 24 ^ (ulong)(uint)r.SinceDay);
            }
            foreach (var t in _threats) h = StableHash.Combine(h, (ulong)t.TargetId << 32 ^ (ulong)(uint)t.ArriveDay ^ (ulong)t.Men << 48);
            return h;
        }
    }

    /// <summary>Sends a rival realm a gift of gold to warm it to you (D51).</summary>
    public sealed class SendGiftCommand : ICommand
    {
        public readonly int SettlementId;
        public SendGiftCommand(int settlementId) { SettlementId = settlementId; }
        private MapSettlement S(World w) => w.Politics != null && SettlementId >= 0 && SettlementId < w.Politics.Settlements.Count ? w.Politics.Settlements[SettlementId] : null;
        public CommandResult Validate(World world) => world.Rivals == null || S(world) == null ? CommandResult.Reject("No such realm") : world.Rivals.CanGift(S(world));
        public void Apply(World world) => world.Rivals.Gift(S(world));
    }

    /// <summary>Pays a rival realm at war with you its price for peace (D51).</summary>
    public sealed class MakePeaceCommand : ICommand
    {
        public readonly int SettlementId;
        public MakePeaceCommand(int settlementId) { SettlementId = settlementId; }
        private MapSettlement S(World w) => w.Politics != null && SettlementId >= 0 && SettlementId < w.Politics.Settlements.Count ? w.Politics.Settlements[SettlementId] : null;
        public CommandResult Validate(World world) => world.Rivals == null || S(world) == null ? CommandResult.Reject("No such realm") : world.Rivals.CanMakePeace(S(world));
        public void Apply(World world) => world.Rivals.BuyPeace(S(world));
    }

    /// <summary>Asks a friendly realm for an alliance (D51).</summary>
    public sealed class ProposeAllianceCommand : ICommand
    {
        public readonly int SettlementId;
        public ProposeAllianceCommand(int settlementId) { SettlementId = settlementId; }
        private MapSettlement S(World w) => w.Politics != null && SettlementId >= 0 && SettlementId < w.Politics.Settlements.Count ? w.Politics.Settlements[SettlementId] : null;
        public CommandResult Validate(World world) => world.Rivals == null || S(world) == null ? CommandResult.Reject("No such realm") : world.Rivals.CanAlly(S(world));
        public void Apply(World world) => world.Rivals.Ally(S(world));
    }

    /// <summary>Pays a marching rival army to turn back (D51).</summary>
    public sealed class BuyOffArmyCommand : ICommand
    {
        public readonly int ThreatId;
        public BuyOffArmyCommand(int threatId) { ThreatId = threatId; }
        public CommandResult Validate(World world) => world.Rivals == null ? CommandResult.Reject("No rivals") : world.Rivals.CanBuyOff(world.Rivals.FindThreat(ThreatId));
        public void Apply(World world) => world.Rivals.BuyOff(world.Rivals.FindThreat(ThreatId));
    }
}
