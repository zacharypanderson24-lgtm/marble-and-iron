using System;
using System.Collections.Generic;
using MarbleIron.Core;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim.Geography
{
    public enum SettlementKind : byte { Village, Town, City }

    /// <summary>
    /// A settlement on the world map (D35): the player's own, a city, town or village of another people, or one
    /// founded later. A settlement may owe tribute to an overlord settlement, and may have tributaries of its own,
    /// so realms are chains of settlements under one capital (a settlement with no overlord).
    /// </summary>
    public sealed class MapSettlement
    {
        public int Id { get; internal set; }
        public string Name { get; internal set; }
        public TileCoord Cell { get; internal set; }
        public int RegionId { get; internal set; }
        public SettlementKind Kind { get; internal set; }
        /// <summary>People living there. The player's settlement shows its real population.</summary>
        public int Size { get; internal set; }
        /// <summary>The settlement this one pays tribute to, or −1 if it is independent (a realm's capital).</summary>
        public int OverlordId { get; internal set; } = -1;
        /// <summary>The player's own settlement (the local map).</summary>
        public bool IsPlayerHome { get; internal set; }
        /// <summary>Day it was founded; 0 for those that were there at the start.</summary>
        public int FoundedDay { get; internal set; }
        /// <summary>Walls raised on your orders (D52), 0–5; they stay if it leaves your realm.</summary>
        public int Fortification { get; internal set; }
        /// <summary>Grain paid to the overlord last month.</summary>
        public int TributePaid { get; internal set; }
        /// <summary>Grain received from direct tributaries last month.</summary>
        public int TributeReceived { get; internal set; }
        /// <summary>The tutorial's practice town (D46): a small free village close to home, held by a handful of men.</summary>
        public bool Practice { get; internal set; }
        /// <summary>What drives its rulers (D51). A realm acts by its capital's. Set with <see cref="WorldPolitics.SetPersonality"/>.</summary>
        public Personality Personality { get; internal set; }

        public bool IsIndependent => OverlordId < 0;

        /// <summary>How hard it is to take, a stand-in until armies march on the map: its people and its walls.</summary>
        public int Defence => Size / 8 + (Kind == SettlementKind.City ? 60 : Kind == SettlementKind.Town ? 20 : 0) + Fortification * FortificationDefence;

        /// <summary>Defence each level of walls adds (D52). PROVISIONAL.</summary>
        public const int FortificationDefence = 15;

        public static string KindName(SettlementKind k) => k == SettlementKind.City ? "City" : k == SettlementKind.Town ? "Town" : "Village";
    }

    /// <summary>
    /// Who rules what on the world map (D35, owner 2026-12-14): many settlements, realms of settlements under a
    /// capital, tribute flowing up to overlords every month, new settlements founded, others subjugated. Other
    /// realms grow, found villages and subjugate neighbours once a year. Engine-free; changed only by commands
    /// and the scheduled tasks registered by <see cref="Register"/>. <see cref="Revision"/> bumps on any change
    /// of who rules what, so the map view knows when to repaint.
    /// PROVISIONAL: every number, and conquest's stand-in strength until armies (the army thread) act on the map.
    /// </summary>
    public sealed class WorldPolitics
    {
        public const int FoundRange = 30;          // cells (240 km) from a settlement of your realm
        public const int ConquerRange = 40;        // cells (320 km)
        public const int MinSpacing = 3;           // cells between settlements
        public const int FoundFood = 300, FoundStone = 60, ConquerFood = 150;
        public const int TributeDivisor = 10;      // a tributary pays Size / 10 grain a month
        public const int NewVillageSize = 60;

        private readonly WorldMap _map;
        internal readonly List<MapSettlement> List = new List<MapSettlement>();
        internal readonly HashSet<string> UsedNames = new HashSet<string>();
        private ushort[] _territory;
        private int _territoryRevision = -1;
        private readonly Pcg32 _rng;
        private readonly ulong _seed;

        public IReadOnlyList<MapSettlement> Settlements => List;
        public int PlayerHomeId { get; internal set; }
        public MapSettlement PlayerHome => List[PlayerHomeId];
        public int Revision { get; private set; }

        internal WorldPolitics(WorldMap map, ulong seed)
        {
            _map = map;
            _seed = seed;
            _rng = new Pcg32(StableHash.Combine(seed, 1), RandomStreams.WorldPolitics);
        }

        internal Pcg32 Rng => _rng;
        internal WorldMap Map => _map;

        /// <summary>Gives a settlement its starting personality (D51): from the seed and its id, never from a random stream.</summary>
        internal void AssignPersonality(MapSettlement s) =>
            s.Personality = s.Practice ? Personality.Devout : Personalities.Initial(_seed, s, _map.IsCoast(s.Cell.X, s.Cell.Y));

        /// <summary>Changes what drives a settlement's rulers (D51), e.g. a town that revolts under an ambitious governor (D52).</summary>
        public void SetPersonality(MapSettlement s, Personality p)
        {
            if (s == null || s.Personality == p) return;
            s.Personality = p;
            Touch();
        }

        /// <summary>What drives a realm: its capital's personality.</summary>
        public Personality PersonalityOf(MapSettlement s) => RealmOf(s).Personality;
        internal void Touch() => Revision++;

        // ---- Questions ------------------------------------------------------------------------

        /// <summary>The capital at the top of the settlement's chain of overlords.</summary>
        public MapSettlement RealmOf(MapSettlement s)
        {
            for (int guard = 0; guard < List.Count && s.OverlordId >= 0; guard++) s = List[s.OverlordId];
            return s;
        }

        public bool InPlayerRealm(MapSettlement s) => RealmOf(s) == RealmOf(PlayerHome);

        public IEnumerable<MapSettlement> TributariesOf(MapSettlement s)
        {
            foreach (var t in List) if (t.OverlordId == s.Id) yield return t;
        }

        public IEnumerable<MapSettlement> MembersOf(MapSettlement capital)
        {
            foreach (var t in List) if (RealmOf(t) == capital) yield return t;
        }

        public int RealmPeople(MapSettlement capital)
        {
            int n = 0;
            foreach (var t in MembersOf(capital)) n += t.Size;
            return n;
        }

        /// <summary>A realm's name from its capital and where it lies (a nod to brief §57's cultures; PROVISIONAL).</summary>
        public string RealmName(MapSettlement capital)
        {
            if (capital.IsPlayerHome) return "Your realm";
            int members = 0;
            foreach (var _ in MembersOf(capital)) members++;
            if (members <= 1) return "Free " + MapSettlement.KindName(capital.Kind).ToLowerInvariant() + " of " + capital.Name;
            int x = capital.Cell.X * 100 / _map.Width, y = capital.Cell.Y * 100 / _map.Height;
            string title = y >= 55 && x < 72 ? "Dominion" : x >= 72 ? "Kingdom" : x < 33 ? "Chiefdom" : x < 55 ? "Republic" : "League";
            return title + " of " + capital.Name;
        }

        public MapSettlement At(int x, int y)
        {
            foreach (var s in List) if (s.Cell.X == x && s.Cell.Y == y) return s;
            return null;
        }

        /// <summary>The settlement nearest to (x, y) within <paramref name="radius"/> cells, or null.</summary>
        public MapSettlement Nearest(int x, int y, int radius)
        {
            MapSettlement best = null; int bestD = radius * radius + 1;
            foreach (var s in List)
            {
                int dx = s.Cell.X - x, dy = s.Cell.Y - y, d = dx * dx + dy * dy;
                if (d < bestD) { bestD = d; best = s; }
            }
            return best;
        }

        public static int Distance2(MapSettlement a, int x, int y)
        {
            int dx = a.Cell.X - x, dy = a.Cell.Y - y;
            return dx * dx + dy * dy;
        }

        /// <summary>Squared distance from (x, y) to the nearest settlement of <paramref name="capital"/>'s realm.</summary>
        public int RealmDistance2(MapSettlement capital, int x, int y)
        {
            int best = int.MaxValue;
            foreach (var s in MembersOf(capital)) best = Math.Min(best, Distance2(s, x, y));
            return best;
        }

        /// <summary>The settlement whose land a cell is (nearest within its reach over land), or null for wild land and water.</summary>
        public MapSettlement TerritoryAt(int x, int y)
        {
            EnsureTerritory();
            int id = _territory[y * _map.Width + x];
            return id == 0 ? null : List[id - 1];
        }

        /// <summary>Land each settlement holds: spreading over land from each, cities furthest, until another's land is met.</summary>
        private void EnsureTerritory()
        {
            if (_territory != null && _territoryRevision == Revision) return;
            int w = _map.Width, h = _map.Height;
            _territory ??= new ushort[w * h];
            Array.Clear(_territory, 0, _territory.Length);
            var dist = new int[w * h];
            var q = new Queue<int>();
            foreach (var s in List)
            {
                int k = s.Cell.Y * w + s.Cell.X;
                if (_territory[k] != 0) continue;
                _territory[k] = (ushort)(s.Id + 1);
                dist[k] = 0;
                q.Enqueue(k);
            }
            while (q.Count > 0)
            {
                int k = q.Dequeue(), x = k % w, y = k / w;
                var owner = List[_territory[k] - 1];
                int reach = owner.Kind == SettlementKind.City ? 12 : owner.Kind == SettlementKind.Town ? 8 : 5;
                if (dist[k] >= reach) continue;
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + WorldMap.Dx[d], ny = y + WorldMap.Dy[d];
                    if (!_map.InBounds(nx, ny) || _map.IsWater(nx, ny)) continue;
                    int nk = ny * w + nx;
                    if (_territory[nk] != 0) continue;
                    _territory[nk] = _territory[k];
                    dist[nk] = dist[k] + 1;
                    q.Enqueue(nk);
                }
            }
            _territoryRevision = Revision;
        }

        // ---- Player actions ---------------------------------------------------------------------

        /// <summary>Your levy, a stand-in for an army: a fifth of your people and a twentieth of your tributaries'.</summary>
        public int PlayerStrength(World world)
        {
            var home = RealmOf(PlayerHome);
            int s = 0;
            foreach (var m in MembersOf(home)) s += m.IsPlayerHome ? (world.Population != null ? world.Population.Total : m.Size) / 5 : m.Size / 20;
            return s + s * (world.Court?.LevyBonusPercent ?? 0) / 100;   // Marshal (D42)
        }

        /// <summary>What it takes to subjugate <paramref name="target"/>: its own defence plus a share of its realm's people.</summary>
        public int DefenceOf(MapSettlement target)
        {
            var realm = RealmOf(target);
            return target.Defence + (realm == target ? 0 : RealmPeople(realm) / 60);
        }

        public CommandResult CanFound(World world, int x, int y)
        {
            if (!_map.InBounds(x, y) || _map.IsWater(x, y)) return CommandResult.Reject("Settlements are built on land");
            if (_map.Terrain(x, y) == MapTerrain.Mountains) return CommandResult.Reject("Too high in the mountains");
            var near = Nearest(x, y, MinSpacing - 1);
            if (near != null) return CommandResult.Reject($"Too close to {near.Name}");
            int range2 = RealmDistance2(RealmOf(PlayerHome), x, y);
            if (range2 > FoundRange * FoundRange) return CommandResult.Reject($"Too far: within {FoundRange * WorldMap.CellKm} km of your settlements");
            if (Grain(world.Stockpile) < FoundFood) return CommandResult.Reject($"Needs {FoundFood} grain for the settlers");
            if (world.Stockpile.Amount(ResourceKind.Stone) < FoundStone) return CommandResult.Reject($"Needs {FoundStone} stone");
            return CommandResult.Ok;
        }

        internal MapSettlement Found(World world, int x, int y, int overlordId)
        {
            TakeGrain(world.Stockpile, FoundFood);
            world.Stockpile.TryTake(ResourceKind.Stone, FoundStone);
            return AddSettlement(x, y, SettlementKind.Village, NewVillageSize, overlordId, world.Date.Day);
        }

        /// <summary>Size of the tutorial's practice town (D46).</summary>
        public const int PracticeTownSize = 60;

        /// <summary>The tutorial's practice town (D46), or null if there is none yet.</summary>
        public MapSettlement PracticeTown
        {
            get { foreach (var s in List) if (s.Practice) return s; return null; }
        }

        /// <summary>
        /// Places the tutorial's practice town (D46): a small free village on open land 3–8 cells (24–64 km) from
        /// home, the nearest such spot, searched ring by ring in a fixed order so a seed always gives the same one.
        /// Returns the existing one if it is already there, or null if no spot is free.
        /// </summary>
        internal MapSettlement AddPracticeTown(World world)
        {
            var existing = PracticeTown;
            if (existing != null) return existing;
            var home = PlayerHome.Cell;
            for (int r = MinSpacing; r <= 8; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;   // this ring only
                        int x = home.X + dx, y = home.Y + dy;
                        if (!_map.InBounds(x, y) || _map.IsWater(x, y)) continue;
                        var t = _map.Terrain(x, y);
                        if (t == MapTerrain.Mountains || t == MapTerrain.Desert) continue;
                        if (Nearest(x, y, MinSpacing - 1) != null) continue;
                        var s = AddSettlement(x, y, SettlementKind.Village, PracticeTownSize, -1, world.Date.Day);
                        s.Practice = true;
                        s.Personality = Personality.Devout;   // it never marches on anyone
                        return s;
                    }
            return null;
        }

        /// <summary>The defence you must beat to take <paramref name="target"/>: less with a good Envoy (D42), as some submit without a fight.</summary>
        public int DefenceAgainstPlayer(World world, MapSettlement target)
        {
            int d = DefenceOf(target);
            return d - d * (world.Court?.ConquestDiscountPercent ?? 0) / 100;
        }

        /// <summary>Grain the march needs, less with a good Envoy (D42).</summary>
        public int ConquerGrain(World world) => ConquerFood - ConquerFood * (world.Court?.ConquestDiscountPercent ?? 0) / 100;

        public CommandResult CanConquer(World world, MapSettlement target)
        {
            if (target == null) return CommandResult.Reject("No settlement there");
            if (InPlayerRealm(target)) return CommandResult.Reject("Already yours");
            if (RealmDistance2(RealmOf(PlayerHome), target.Cell.X, target.Cell.Y) > ConquerRange * ConquerRange)
                return CommandResult.Reject($"Too far: within {ConquerRange * WorldMap.CellKm} km of your settlements");
            int strength = PlayerStrength(world), defence = DefenceAgainstPlayer(world, target);
            if (strength <= defence) return CommandResult.Reject($"Too strong: your levy {strength} against their {defence}");
            if (Grain(world.Stockpile) < ConquerGrain(world)) return CommandResult.Reject($"Needs {ConquerGrain(world)} grain to supply the march");
            return CommandResult.Ok;
        }

        internal void ConquerForPlayer(World world, MapSettlement target)
        {
            TakeGrain(world.Stockpile, ConquerGrain(world));
            int before = target.OverlordId;
            Subjugate(target, PlayerHome);
            world.Provinces?.Annexed(target, before);   // D52
        }

        /// <summary>
        /// <paramref name="target"/> now pays tribute to <paramref name="overlord"/>, keeping its own tributaries
        /// (they come with it). For conquest by armies later: call this when a siege or battle is won.
        /// </summary>
        public void Subjugate(MapSettlement target, MapSettlement overlord)
        {
            if (target == null || overlord == null || target == overlord) return;
            if (IsAbove(target, overlord)) overlord.OverlordId = -1; // the new overlord was the target's own tributary: it breaks free first
            target.OverlordId = overlord.Id;
            Touch();
        }

        /// <summary>True if <paramref name="upper"/> is somewhere in <paramref name="lower"/>'s chain of overlords.</summary>
        private bool IsAbove(MapSettlement upper, MapSettlement lower)
        {
            for (var s = lower; s.OverlordId >= 0; s = List[s.OverlordId]) if (s.OverlordId == upper.Id) return true;
            return false;
        }

        internal MapSettlement AddSettlement(int x, int y, SettlementKind kind, int size, int overlordId, int day)
        {
            var s = new MapSettlement
            {
                Id = List.Count, Name = PlaceNames.NewCity(_rng, UsedNames), Cell = new TileCoord(x, y),
                RegionId = _map.RegionId(x, y), Kind = kind, Size = size, OverlordId = overlordId, FoundedDay = day,
            };
            List.Add(s);
            if (overlordId >= 0) s.Personality = RealmOf(s).Personality;   // settlers share their rulers' ways
            else AssignPersonality(s);
            Touch();
            return s;
        }

        // ---- Scheduled tasks -------------------------------------------------------------------

        public static void Register(Simulation sim)
        {
            if (sim.World.Politics == null) return;
            sim.Scheduler.Monthly("World tribute", w => w.Politics.MonthlyTribute(w), dayOfMonth: 29);
            sim.Scheduler.Yearly("World realms", w => w.Politics.YearlyChanges(w), dayOfYear: 180);
        }

        /// <summary>Every tributary pays its overlord grain; what reaches your home goes into your stores.</summary>
        internal void MonthlyTribute(World world)
        {
            var home = PlayerHome;
            if (world.Population != null) home.Size = world.Population.Total;
            home.Kind = home.Size >= 2500 ? SettlementKind.City : home.Size >= 600 ? SettlementKind.Town : SettlementKind.Village;
            foreach (var s in List) s.TributeReceived = 0;
            foreach (var s in List)
            {
                if (s.OverlordId < 0 || s.IsPlayerHome) { s.TributePaid = 0; continue; }
                int t = s.Size / TributeDivisor;
                if (world.Court != null) t += t * world.Court.GovernorTributePercent(s.Id) / 100;   // its governor (D42)
                if (world.Provinces != null && RealmOf(s) == RealmOf(home)) t = world.Provinces.Tribute(s, t);   // its orders (D52)
                s.TributePaid = t;
                List[s.OverlordId].TributeReceived += t;
            }
            if (home.TributeReceived > 0) world.Stockpile.Add(ResourceKind.Wheat, home.TributeReceived);
        }

        /// <summary>Other settlements grow; other realms found villages and subjugate weaker free settlements nearby.</summary>
        internal void YearlyChanges(World world)
        {
            var playerRealm = RealmOf(PlayerHome);
            foreach (var s in List)
            {
                if (s.IsPlayerHome) continue;
                int fert = _map.Fertility(s.Cell.X, s.Cell.Y);
                int governed = world.Court != null ? world.Court.GovernorGrowthPercent(s.Id) : 0;   // its governor (D42)
                governed += world.Provinces?.GrowthPercent(s.Id) ?? 0;   // its orders (D52)
                // Builders build up; trading ports grow rich (D51).
                var ways = RealmOf(s).Personality;
                int bent = ways == Personality.Builder ? 1 : ways == Personality.Trader && _map.IsCoast(s.Cell.X, s.Cell.Y) ? 1 : 0;
                s.Size += s.Size * (1 + fert / 40 + governed + bent) / 100 + _rng.NextInt(3);
                var before = s.Kind;
                if (s.Kind == SettlementKind.Village && s.Size >= 1000) s.Kind = SettlementKind.Town;
                else if (s.Kind == SettlementKind.Town && s.Size >= 4000) s.Kind = SettlementKind.City;
                if (s.Kind != before) Touch();
            }

            // Now and then a tributary city of another realm breaks free, taking its own tributaries with it.
            foreach (var s in List)
                if (s.Kind == SettlementKind.City && s.OverlordId >= 0 && RealmOf(s) != playerRealm && _rng.NextInt(100) < 4)
                {
                    s.OverlordId = -1;
                    Touch();
                }

            var capitals = new List<MapSettlement>();
            foreach (var s in List) if (s.OverlordId < 0 && s != playerRealm) capitals.Add(s);
            foreach (var cap in capitals)
            {
                if (cap.OverlordId >= 0) continue; // taken earlier this year
                int people = RealmPeople(cap);
                int roll = _rng.NextInt(100);
                // What it does depends on its personality (D51): conquerors and raiders strike, builders found villages.
                var traits = Personalities.Traits(cap.Personality);
                int strike = traits.Aggression * 2, found = 10 + traits.Ambition * 2 + (cap.Personality == Personality.Builder ? 10 : 0);
                if (roll < strike)
                {
                    // The weakest free settlement within reach; conquerors also take from realms half their size.
                    // Never the player's realm here: rival realms march on you through RivalRealms (D51).
                    bool conqueror = cap.Personality == Personality.Conqueror;
                    MapSettlement best = null; int bestDef = int.MaxValue;
                    foreach (var t in List)
                    {
                        if (t == cap || t == playerRealm || t.IsPlayerHome) continue;
                        var tr = RealmOf(t);
                        if (tr == playerRealm || tr == cap) continue;
                        if (t.OverlordId >= 0 && !(conqueror && RealmPeople(tr) * 2 < people)) continue;
                        if (RealmDistance2(cap, t.Cell.X, t.Cell.Y) > 24 * 24) continue;
                        int def = DefenceOf(t);
                        if (def < people / 20 && def < bestDef) { bestDef = def; best = t; }
                    }
                    if (best == null) { }
                    else if (cap.Personality == Personality.Raider)
                    {
                        best.Size -= best.Size / 10;   // plundered, not held
                        Touch();
                    }
                    else Subjugate(best, NearestMember(cap, best.Cell.X, best.Cell.Y, best));
                }
                else if (roll < strike + found && List.Count < 1000)
                {
                    // Found a village on free land near one of its settlements.
                    var members = new List<MapSettlement>(MembersOf(cap));
                    var from = members[_rng.NextInt(members.Count)];
                    for (int tries = 0; tries < 12; tries++)
                    {
                        int x = from.Cell.X + _rng.NextInt(17) - 8, y = from.Cell.Y + _rng.NextInt(17) - 8;
                        if (!_map.InBounds(x, y) || _map.IsWater(x, y)) continue;
                        var t = _map.Terrain(x, y);
                        if (t == MapTerrain.Mountains || (t == MapTerrain.Desert && !_map.IsRiver(x, y))) continue;
                        if (Nearest(x, y, MinSpacing + 1) != null) continue;
                        var owner = TerritoryAt(x, y);
                        if (owner != null && RealmOf(owner) != cap) continue;
                        AddSettlement(x, y, SettlementKind.Village, NewVillageSize, from.Id, world.Date.Day);
                        break;
                    }
                }
            }
        }

        private MapSettlement NearestMember(MapSettlement capital, int x, int y, MapSettlement except)
        {
            MapSettlement best = capital; int bestD = int.MaxValue;
            foreach (var m in MembersOf(capital))
            {
                if (m == except || m.Kind == SettlementKind.Village) continue;
                int d = Distance2(m, x, y);
                if (d < bestD) { bestD = d; best = m; }
            }
            return best;
        }

        private static int Grain(Stockpile s) => s.Amount(ResourceKind.Wheat) + s.Amount(ResourceKind.Barley);

        private static void TakeGrain(Stockpile s, int units)
        {
            int wheat = Math.Min(units, s.Amount(ResourceKind.Wheat));
            s.TryTake(ResourceKind.Wheat, wheat);
            s.TryTake(ResourceKind.Barley, units - wheat);
        }

        /// <summary>Stable hash of who is where and who rules whom, for the pinned-output test.</summary>
        public ulong ComputeHash()
        {
            ulong h = (ulong)List.Count;
            foreach (var s in List)
                h = StableHash.Combine(h, StableHash.Combine(StableHash.OfString(s.Name),
                    (ulong)(s.Cell.X * 65536 + s.Cell.Y) ^ (ulong)(s.OverlordId + 1) << 32 ^ (ulong)s.Size << 44 ^ (ulong)s.Kind << 62));
            return h;
        }
    }

    /// <summary>Founds a new village of your realm on the world map (D35). It pays tribute to your home settlement.</summary>
    public sealed class FoundSettlementCommand : ICommand
    {
        public readonly int X, Y;
        public FoundSettlementCommand(int x, int y) { X = x; Y = y; }

        public CommandResult Validate(World world) =>
            world.Politics == null ? CommandResult.Reject("No world map") : world.Politics.CanFound(world, X, Y);

        public void Apply(World world)
        {
            var s = world.Politics.Found(world, X, Y, world.Politics.PlayerHomeId);
            world.Provinces?.Founded(s);   // D52
        }
    }

    /// <summary>
    /// Makes another settlement pay tribute to yours (D35). Until armies march on the world map this compares your
    /// levy with its defence (PROVISIONAL stand-in, to be replaced by the army thread's campaigns).
    /// </summary>
    public sealed class ConquerSettlementCommand : ICommand
    {
        public readonly int TargetId;
        public ConquerSettlementCommand(int targetId) { TargetId = targetId; }

        private MapSettlement Target(World world) =>
            world.Politics != null && TargetId >= 0 && TargetId < world.Politics.Settlements.Count ? world.Politics.Settlements[TargetId] : null;

        public CommandResult Validate(World world) =>
            world.Politics == null ? CommandResult.Reject("No world map") : world.Politics.CanConquer(world, Target(world));

        public void Apply(World world) => world.Politics.ConquerForPlayer(world, Target(world));
    }
}
