using System;
using System.Collections.Generic;
using MarbleIron.Core;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Geography;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim.Military
{
    /// <summary>Marching time across the world map (D39). Shared with trade caravans.</summary>
    public static class March
    {
        /// <summary>Days for a column of these kinds from one world-map cell to another: the slowest sets the pace.
        /// Hills and mountains on the way cost carts half their pace and everyone else a third; mules don't mind.
        /// At least one day. PROVISIONAL.</summary>
        public static int Days(WorldMap map, TileCoord from, TileCoord to, IEnumerable<UnitType> kinds)
        {
            int dx = to.X - from.X, dy = to.Y - from.Y;
            int cells = Math.Max(Math.Abs(dx), Math.Abs(dy));
            if (cells == 0) return 1;
            int km = Isqrt(dx * dx + dy * dy) * WorldMap.CellKm;
            if (km == 0) km = WorldMap.CellKm;
            int rough = 0;
            if (map != null)
                for (int i = 1; i <= cells; i++)
                {
                    int x = from.X + dx * i / cells, y = from.Y + dy * i / cells;
                    if (!map.InBounds(x, y)) continue;
                    var t = map.Terrain(x, y);
                    if (t == MapTerrain.Hills || t == MapTerrain.Mountains) rough++;
                }
            int roughKm = km * rough / cells, flatKm = km - roughKm;
            // Hundredths of a day, for the slowest kind.
            long worst = 0;
            bool any = false;
            foreach (var k in kinds)
            {
                any = true;
                int pace = Math.Max(1, k.MarchKm);
                int roughPace = k.SureFooted ? pace : k.Carry >= 350 ? pace / 2 : pace * 2 / 3;
                long t = (long)flatKm * 100 / pace + (long)roughKm * 100 / Math.Max(1, roughPace);
                if (t > worst) worst = t;
            }
            if (!any) worst = (long)km * 100 / 25;
            return (int)Math.Max(1, (worst + 99) / 100);
        }

        private static int Isqrt(int n)
        {
            int r = 0;
            while ((r + 1) * (r + 1) <= n) r++;
            return r;
        }
    }

    public enum ExpeditionStage : byte { Marching = 0, Fighting = 1, Holding = 2, Returning = 3, Home = 4 }

    /// <summary>An army sent against another settlement on the world map (D39).</summary>
    public sealed class Expedition
    {
        public int Id { get; }
        public int TargetId { get; }
        public string TargetName { get; }
        public ExpeditionStage Stage { get; internal set; }
        /// <summary>Days until it arrives (marching) or gets home (returning).</summary>
        public int DaysLeft { get; internal set; }
        /// <summary>Days of marching one way.</summary>
        public int MarchDays { get; internal set; }
        public List<int> FormationIds { get; } = new List<int>();
        /// <summary>Siege engines it took, by <see cref="SiegeEngine"/>.</summary>
        internal int[] Engines;
        /// <summary>Goods on the beasts and carts, by <see cref="ResourceKind"/>.</summary>
        internal readonly int[] Cargo = new int[64];
        public int CargoTotal { get { int n = 0; foreach (var c in Cargo) n += c; return n; } }
        public int CargoOf(ResourceKind k) => Cargo[(int)k];
        /// <summary>Whether it took the forum.</summary>
        public bool Won { get; internal set; }
        /// <summary>What happened, for the Army window.</summary>
        public string Report { get; internal set; } = "";

        internal Expedition(int id, MapSettlement target) { Id = id; TargetId = target.Id; TargetName = target.Name; }
    }

    /// <summary>
    /// Expeditions against other settlements (D39, owner 2026-12-14): choose a settlement on the world map and the
    /// formations to send; they march there (time by distance, terrain and the slowest kind), fight a battle on a
    /// street plan of that town (see Combat.SettlementSite); taking its forum conquers it, for now, and lets the
    /// baggage (pack donkeys, mules, ox carts, horse wagons) and the men carry off its stores up to what they can
    /// carry. The army holds the town until sent home; one formation can stay as a garrison. A conquered town
    /// with no garrison may go back to its old overlord any month. Loot goes into the stockpile when they get
    /// home (what doesn't fit is lost). Every number is PROVISIONAL.
    /// </summary>
    public sealed class Expeditions
    {
        public const int MaxActive = 4;
        /// <summary>Goods a fighting man carries home himself.</summary>
        public const int CarryPerSoldier = 1;
        /// <summary>Chance a month that an ungarrisoned conquest goes back to its old overlord.</summary>
        public const int SlipBackPercent = 20;

        private readonly World _world;
        private readonly List<Expedition> _list = new List<Expedition>();
        private readonly Dictionary<int, int> _previousOverlord = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _plunderedDay = new Dictionary<int, int>();
        private int _nextId = 1;
        private Pcg32 _rng;

        public Expeditions(World world) { _world = world; }

        public IReadOnlyList<Expedition> All => _list;
        public int Revision { get; private set; }
        internal void Touch() { Revision++; _world.Army?.Touch(); }

        public static void Register(Simulation sim)
        {
            if (sim.World.Expeditions == null) return;
            sim.Scheduler.Daily("expeditions", w => w.Expeditions.Daily());
            sim.Scheduler.Monthly("conquests", w => w.Expeditions.Monthly());
        }

        public Expedition Find(int id) { foreach (var e in _list) if (e.Id == id) return e; return null; }

        /// <summary>The expedition holding this settlement now, if any.</summary>
        public Expedition HoldingAt(int settlementId)
        {
            foreach (var e in _list) if (e.Stage == ExpeditionStage.Holding && e.TargetId == settlementId) return e;
            return null;
        }

        /// <summary>Settlements taken by expeditions, with the overlord they had before (-1 = free).</summary>
        public IReadOnlyDictionary<int, int> Conquests => _previousOverlord;

        public int PlunderedDay(int settlementId) => _plunderedDay.TryGetValue(settlementId, out var d) ? d : -1;

        public int Capacity(IEnumerable<int> formationIds)
        {
            int n = 0;
            foreach (int id in formationIds)
            {
                var f = _world.Army?.Find(id);
                if (f == null) continue;
                n += f.Type.IsBaggage ? f.Strength * f.Type.Carry : f.Strength * CarryPerSoldier;
            }
            return n;
        }

        public int MarchDays(MapSettlement target, IEnumerable<int> formationIds)
        {
            var kinds = new List<UnitType>();
            foreach (int id in formationIds) { var f = _world.Army?.Find(id); if (f != null && f.Strength > 0) kinds.Add(f.Type); }
            var politics = _world.Politics;
            var from = politics?.PlayerHome.Cell ?? target.Cell;
            int days = March.Days(_world.Map, from, target.Cell, kinds);
            // Siege engines go at an ox's pace.
            var army = _world.Army;
            bool engines = false;
            if (army != null) foreach (var e in SiegeEngines.All) if (army.SiegeTrain(e.Engine) > 0) engines = true;
            if (engines) days = Math.Max(days, March.Days(_world.Map, from, target.Cell, new[] { UnitTypes.Get(UnitKind.OxCart) }));
            return days;
        }

        public CommandResult CanLaunch(int targetId, IReadOnlyList<int> formationIds)
        {
            var politics = _world.Politics;
            if (politics == null || _world.Army == null) return CommandResult.Reject("There is no world map");
            if (targetId < 0 || targetId >= politics.Settlements.Count) return CommandResult.Reject("No such settlement");
            var target = politics.Settlements[targetId];
            if (target.IsPlayerHome) return CommandResult.Reject("That is your own town");
            if (politics.InPlayerRealm(target)) return CommandResult.Reject($"{target.Name} is already in your realm");
            if (WorldPolitics.Distance2(target, politics.PlayerHome.Cell.X, politics.PlayerHome.Cell.Y) > WorldPolitics.ConquerRange * WorldPolitics.ConquerRange)
                return CommandResult.Reject($"Too far: at most {WorldPolitics.ConquerRange * WorldMap.CellKm} km");
            if (_world.Battle != null) return CommandResult.Reject("A battle is being fought");
            int active = 0;
            foreach (var e in _list) if (e.Stage != ExpeditionStage.Home) active++;
            if (active >= MaxActive) return CommandResult.Reject($"At most {MaxActive} expeditions at once");
            if (formationIds == null || formationIds.Count == 0) return CommandResult.Reject("Choose the formations to send");
            int fighters = 0;
            foreach (int id in formationIds)
            {
                var f = _world.Army.Find(id);
                if (f == null) return CommandResult.Reject("No such formation");
                if (!f.AtHome) return CommandResult.Reject($"{f.Name} is away");
                if (f.Strength == 0) return CommandResult.Reject($"{f.Name} has no men yet");
                if (!f.Type.IsBaggage) fighters += f.Strength;
            }
            if (fighters == 0) return CommandResult.Reject("Send some fighting men, not only baggage");
            return CommandResult.Ok;
        }

        internal Expedition Launch(int targetId, IReadOnlyList<int> formationIds)
        {
            var target = _world.Politics.Settlements[targetId];
            var e = new Expedition(_nextId++, target);
            foreach (int id in formationIds) { e.FormationIds.Add(id); _world.Army.Find(id).AwayOn = e.Id; }
            e.MarchDays = MarchDays(target, formationIds);
            e.Engines = _world.Army.TakeSiegeTrain();
            e.DaysLeft = e.MarchDays;
            e.Stage = ExpeditionStage.Marching;
            e.Report = $"Marching on {target.Name}: {e.MarchDays} days.";
            _list.Add(e);
            Touch();
            return e;
        }

        public void Daily()
        {
            foreach (var e in _list.ToArray())
            {
                if (e.Stage == ExpeditionStage.Marching)
                {
                    if (e.DaysLeft > 0) e.DaysLeft--;
                    if (e.DaysLeft == 0 && _world.Battle == null) Arrive(e);
                }
                else if (e.Stage == ExpeditionStage.Returning)
                {
                    if (e.DaysLeft > 0) e.DaysLeft--;
                    if (e.DaysLeft == 0) ComeHome(e);
                }
            }
            // Formations wiped out on the way drop off the list; an expedition with nobody left ends.
            foreach (var e in _list)
            {
                if (e.Stage == ExpeditionStage.Home) continue;
                e.FormationIds.RemoveAll(id => _world.Army.Find(id) == null);
                if (e.FormationIds.Count == 0 && e.Stage != ExpeditionStage.Fighting) { e.Stage = ExpeditionStage.Home; e.Report += " Nobody came back."; Touch(); }
            }
        }

        private void Arrive(Expedition e)
        {
            var target = _world.Politics.Settlements[e.TargetId];
            if (_world.Politics.InPlayerRealm(target))
            {
                e.Report = $"{target.Name} is in your realm now; the army turns for home.";
                StartHome(e);
                return;
            }
            e.Stage = ExpeditionStage.Fighting;
            _world.Battle = Combat.Battle.CreateExpedition(_world, e, target);
            Touch();
        }

        /// <summary>Called by the battle when it is over.</summary>
        internal void BattleOver(Expedition e, bool won, string summary)
        {
            var target = _world.Politics.Settlements[e.TargetId];
            e.Won = won;
            e.FormationIds.RemoveAll(id => { var f = _world.Army.Find(id); return f == null || f.Strength == 0; });
            if (!won)
            {
                e.Report = summary;
                StartHome(e);
                return;
            }
            // The forum is ours: the town is conquered (for now), and the stores are there for the taking.
            if (!_previousOverlord.ContainsKey(target.Id)) _previousOverlord[target.Id] = target.OverlordId;
            _world.Politics.Subjugate(target, _world.Politics.PlayerHome);
            int room = Capacity(e.FormationIds), taken = 0;
            foreach (var (kind, units) in Combat.SettlementSite.Stores(target, _world.Date.Day, PlunderedDay(target.Id)))
            {
                int n = Math.Min(units, room);
                if (n <= 0) continue;
                e.Cargo[(int)kind] += n;
                room -= n;
                taken += n;
            }
            _plunderedDay[target.Id] = _world.Date.Day;
            e.Stage = ExpeditionStage.Holding;
            e.Report = $"{summary} {target.Name} is yours. Loaded {taken} goods.";
            Touch();
        }

        /// <summary>Sends the army home, leaving one formation as a garrison if given (it stays and holds the town).</summary>
        internal void SendHome(Expedition e, int garrisonFormationId)
        {
            if (garrisonFormationId != 0 && e.FormationIds.Contains(garrisonFormationId) && e.FormationIds.Count > 1)
            {
                var back = new Expedition(_nextId++, _world.Politics.Settlements[e.TargetId]);
                foreach (int id in e.FormationIds) if (id != garrisonFormationId) { back.FormationIds.Add(id); _world.Army.Find(id).AwayOn = back.Id; }
                Array.Copy(e.Cargo, back.Cargo, e.Cargo.Length);
                Array.Clear(e.Cargo, 0, e.Cargo.Length);
                back.Engines = e.Engines; e.Engines = null;
                back.MarchDays = e.MarchDays;
                back.Won = true;
                e.FormationIds.Clear();
                e.FormationIds.Add(garrisonFormationId);
                e.Report = $"{_world.Army.Find(garrisonFormationId).Name} holds {e.TargetName}.";
                _list.Add(back);
                back.Report = $"Coming home from {e.TargetName}.";
                StartHome(back);
                return;
            }
            StartHome(e);
        }

        private void StartHome(Expedition e)
        {
            e.Stage = ExpeditionStage.Returning;
            var target = _world.Politics.Settlements[e.TargetId];
            e.DaysLeft = MarchDays(target, e.FormationIds);
            if (e.Engines != null) foreach (int n in e.Engines) if (n > 0) e.DaysLeft = Math.Max(e.DaysLeft, e.MarchDays);
            Touch();
        }

        private void ComeHome(Expedition e)
        {
            foreach (int id in e.FormationIds) { var f = _world.Army.Find(id); if (f != null) f.AwayOn = 0; }
            _world.Army.ReturnSiegeTrain(e.Engines);
            e.Engines = null;
            int kept = 0, carried = 0;
            for (int k = 0; k < e.Cargo.Length; k++)
            {
                if (e.Cargo[k] <= 0) continue;
                carried += e.Cargo[k];
                kept += _world.Stockpile.Add((ResourceKind)k, e.Cargo[k]);   // storage (D38): what doesn't fit is lost
                e.Cargo[k] = 0;
            }
            e.Stage = ExpeditionStage.Home;
            e.Report += carried > 0 ? $" Home with {carried} goods" + (kept < carried ? $"; {carried - kept} didn't fit in the stores." : ".") : " Home.";
            Touch();
        }

        /// <summary>Monthly: conquests with nobody holding them may go back to their old overlord.</summary>
        public void Monthly()
        {
            if (_world.Politics == null || _previousOverlord.Count == 0) return;
            _rng ??= _world.Random(RandomStreams.Combat ^ 0x39UL);
            var politics = _world.Politics;
            foreach (var id in new List<int>(_previousOverlord.Keys))
            {
                var s = politics.Settlements[id];
                if (!politics.InPlayerRealm(s)) { _previousOverlord.Remove(id); continue; }
                if (HoldingAt(id) != null) continue;
                if (_rng.NextInt(100) >= SlipBackPercent) continue;
                int old = _previousOverlord[id];
                _previousOverlord.Remove(id);
                s.OverlordId = old >= 0 && old != s.Id && !politics.InPlayerRealm(politics.Settlements[old]) ? old : -1;
                politics.Touch();
                LastNews = old >= 0 && s.OverlordId == old ? $"{s.Name} has gone back to {politics.Settlements[old].Name}." : $"{s.Name} has thrown off your rule.";
                Touch();
            }
        }

        /// <summary>The last conquest that slipped away, for a message.</summary>
        public string LastNews { get; private set; } = "";
    }

    public sealed class LaunchExpeditionCommand : ICommand
    {
        public int TargetId { get; }
        public IReadOnlyList<int> FormationIds { get; }
        public LaunchExpeditionCommand(int targetId, IReadOnlyList<int> formationIds) { TargetId = targetId; FormationIds = formationIds; }

        public CommandResult Validate(World world) =>
            world.Expeditions == null ? CommandResult.Reject("No expeditions in this world") : world.Expeditions.CanLaunch(TargetId, FormationIds);

        public void Apply(World world) => world.Expeditions.Launch(TargetId, FormationIds);
    }

    /// <summary>Brings an expedition that holds a town home with its loot, leaving one formation as a garrison if given.</summary>
    public sealed class SendExpeditionHomeCommand : ICommand
    {
        public int ExpeditionId { get; }
        public int GarrisonFormationId { get; }
        public SendExpeditionHomeCommand(int expeditionId, int garrisonFormationId = 0) { ExpeditionId = expeditionId; GarrisonFormationId = garrisonFormationId; }

        public CommandResult Validate(World world)
        {
            var e = world.Expeditions?.Find(ExpeditionId);
            if (e == null) return CommandResult.Reject("No such expedition");
            if (e.Stage != ExpeditionStage.Holding) return CommandResult.Reject("It isn't holding a town");
            return CommandResult.Ok;
        }

        public void Apply(World world) => world.Expeditions.SendHome(world.Expeditions.Find(ExpeditionId), GarrisonFormationId);
    }
}
