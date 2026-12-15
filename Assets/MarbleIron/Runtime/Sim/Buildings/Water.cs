using System;
using System.Collections.Generic;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim.Buildings
{
    /// <summary>
    /// Aqueduct tiles (D50). An aqueduct is drawn like a road and carries water from a spring house to the town.
    /// It runs on raised arches, so it may cross roads, walls, rivers and fords, but not the sea, mountains or
    /// buildings. Changed only by <see cref="BuildAqueductCommand"/> and <see cref="DemolishCommand"/>.
    /// </summary>
    public sealed class AqueductMap
    {
        private readonly TerrainMap _map;
        private readonly bool[] _on;

        public int Revision { get; private set; }
        public int Count { get; private set; }

        public AqueductMap(TerrainMap map)
        {
            _map = map ?? throw new ArgumentNullException(nameof(map));
            _on = new bool[map.Width * map.Height];
        }

        public bool Has(int x, int y) => _map.InBounds(x, y) && _on[y * _map.Width + x];

        /// <summary>Which of the four neighbours also carry an aqueduct (<see cref="RoadMap.East"/>…<see cref="RoadMap.South"/>).</summary>
        public int Mask(int x, int y) =>
            (Has(x + 1, y) ? RoadMap.East : 0) | (Has(x, y + 1) ? RoadMap.North : 0) | (Has(x - 1, y) ? RoadMap.West : 0) | (Has(x, y - 1) ? RoadMap.South : 0);

        /// <summary>An aqueduct on a tile touching the <paramref name="f"/>×<paramref name="f"/> footprint from (x, y) (a side or a corner).</summary>
        public bool TouchesFootprint(int x, int y, int f)
        {
            for (int ty = y - 1; ty <= y + f; ty++)
                for (int tx = x - 1; tx <= x + f; tx++)
                    if ((tx < x || ty < y || tx >= x + f || ty >= y + f) && Has(tx, ty)) return true;
            return false;
        }

        public bool Touches(Building b) => TouchesFootprint(b.Origin.X, b.Origin.Y, b.Footprint);

        /// <summary>Why an aqueduct can't go on this tile, or null if it can (ignoring one already there).</summary>
        public string Blocker(World world, int x, int y)
        {
            if (!_map.InBounds(x, y)) return "Off the map";
            if (_map.Water(x, y) == WaterKind.Sea) return "Aqueducts can't cross the sea";
            if (_map.IsMountain(x, y)) return "Aqueducts can't climb mountains: start one at a spring house by their foot";
            if (world.Buildings.At(x, y) != null) return "A building is in the way";
            return null;
        }

        internal bool Set(int x, int y, bool on)
        {
            int i = y * _map.Width + x;
            if (_on[i] == on) return false;
            _on[i] = on;
            Count += on ? 1 : -1;
            return true;
        }

        internal void Bump() => Revision++;
    }

    /// <summary>Lays aqueduct on every tile of <see cref="Tiles"/> that can take one (others are skipped). Clears trees and the zone under it.</summary>
    public sealed class BuildAqueductCommand : ICommand
    {
        public IReadOnlyList<TileCoord> Tiles { get; }

        public BuildAqueductCommand(IReadOnlyList<TileCoord> tiles) { Tiles = tiles ?? Array.Empty<TileCoord>(); }

        public CommandResult Validate(World world)
        {
            if (world.Aqueducts == null) return CommandResult.Reject("This world has no map");
            string reason = null;
            foreach (var t in Tiles)
            {
                if (world.Aqueducts.Has(t.X, t.Y)) continue;
                var blocker = world.Control != null && world.Control.EnemyHeld(t.X, t.Y) ? ControlMap.HeldReason : world.Aqueducts.Blocker(world, t.X, t.Y);
                if (blocker == null) return CommandResult.Ok;
                reason ??= blocker;
            }
            return CommandResult.Reject(reason ?? "There's already an aqueduct here");
        }

        public void Apply(World world)
        {
            var map = world.Terrain;
            bool any = false, zones = false;
            foreach (var t in Tiles)
            {
                if (world.Aqueducts.Has(t.X, t.Y) || world.Aqueducts.Blocker(world, t.X, t.Y) != null) continue;
                if (world.Control != null && world.Control.EnemyHeld(t.X, t.Y)) continue;
                any |= world.Aqueducts.Set(t.X, t.Y, true);
                if (map.Trees(t.X, t.Y) > 0) { map.SetTrees(t.X, t.Y, 0); map.Touch(t.X, t.Y); }
                zones |= world.Zones.Set(t.X, t.Y, ZoneKind.None, 0);
            }
            if (any) world.Aqueducts.Bump();
            if (zones) world.Zones.Bump();
        }

        public override string ToString() => $"Aqueduct of {Tiles.Count} tiles";
    }

    /// <summary>
    /// The Roman water supply (D50, owner 2026-12-15: "instead of wells we should have irrigation... that feels
    /// much more roman"; "if water is not accessible due to a siege people start to die"). Wells are gone. Water
    /// rises at a <b>spring house</b> built beside a river or at the foot of the mountains, runs along an
    /// <b>aqueduct</b> drawn like a road, and reaches homes from <b>fountains</b> standing on the aqueduct (homes
    /// within <see cref="Services.Fountain"/>'s reach have water). <b>Cisterns</b> on the aqueduct fill while water
    /// flows and keep their fountains running when it stops: the store of water inside the walls. Fields near a
    /// flowing aqueduct are irrigated and yield more.
    /// Water stops where the enemy holds ground: a spring house on besieged ground gives nothing, and an aqueduct
    /// tile the besiegers hold cuts the channel there, so everything downstream runs on its cisterns until they
    /// are dry or the ground is retaken. Under siege nobody can leave, so homes without water lose people to
    /// thirst (<see cref="Population"/>).
    /// All integer maths. PROVISIONAL: capacities, rates and the irrigation bonus are first guesses.
    /// </summary>
    public sealed class WaterSupply
    {
        /// <summary>Water a cistern holds, in person-days (one person drinks one a day): 200 people for a month.</summary>
        public const int CisternCapacity = 6000;
        /// <summary>Person-days a cistern takes in each day while its aqueduct flows: full in ten days.</summary>
        public const int CisternFillPerDay = 600;
        /// <summary>Fields within this many tiles of a flowing aqueduct are irrigated.</summary>
        public const int IrrigationReach = 3;
        /// <summary>Extra harvest from an irrigated field, percent.</summary>
        public const int IrrigationBonus = 25;

        public const string SpringId = "SpringHouse", CisternId = "Cistern", FountainId = "Fountain";
        public const string NoSource = "A spring house goes beside a river or at the foot of the mountains";
        public const string NoAqueduct = "Place it touching an aqueduct: draw one from a spring house first";

        public static bool IsSpring(BuildingType t) => t != null && t.Id.IndexOf(SpringId, StringComparison.Ordinal) >= 0;
        public static bool IsCistern(BuildingType t) => t != null && t.Id.IndexOf(CisternId, StringComparison.Ordinal) >= 0;
        public static bool IsFountain(BuildingType t) => t != null && t.Id.IndexOf(FountainId, StringComparison.Ordinal) >= 0;
        /// <summary>Spring houses, cisterns and fountains: the buildings of the water supply.</summary>
        public static bool IsWaterworks(BuildingType t) => IsSpring(t) || IsCistern(t) || IsFountain(t);

        private readonly World _world;
        private readonly Dictionary<int, int> _stored = new Dictionary<int, int>();   // cistern id → person-days
        private int[] _channel;            // channel (connected aqueduct on held ground) of each tile, 0 for none
        private bool[] _flowing;           // by channel
        private bool[] _irrigated;         // by tile
        private readonly List<Building> _springs = new List<Building>(), _cisterns = new List<Building>(), _fountains = new List<Building>();
        private readonly Dictionary<int, List<int>> _touching = new Dictionary<int, List<int>>();   // building id → channels it touches
        private readonly HashSet<int> _supplied = new HashSet<int>();   // fountains with water now
        private int _aqRev = -1, _buildingRev = -1, _roadRev = -1, _controlRev = -1;

        /// <summary>Bumped when the water reaching fountains or fields changes.</summary>
        public int Revision { get; private set; }
        /// <summary>Fountains running on their cisterns because the aqueduct above them is cut or has no spring.</summary>
        public int OnCisterns { get; private set; }
        /// <summary>Fountains with no water at all.</summary>
        public int DryFountains { get; private set; }
        /// <summary>Days the water left in the cisterns lasts at today's use, for the fountains on cisterns (99 when none are).</summary>
        public int DaysLeft { get; private set; } = 99;

        public WaterSupply(World world) { _world = world ?? throw new ArgumentNullException(nameof(world)); }

        public static void Register(Simulation sim)
        {
            if (sim.World.Water == null) return;
            sim.Scheduler.Daily("water", w => w.Water.Daily());   // before services, which read the fountains
        }

        // ---- Placement ----

        /// <summary>Why a waterworks building can't go here (beyond the usual rules), or null.</summary>
        public static string Blocker(World world, BuildingType type, int x, int y)
        {
            int f = type.Footprint;
            if (IsSpring(type))
            {
                var map = world.Terrain;
                for (int ty = y - 1; ty <= y + f; ty++)
                    for (int tx = x - 1; tx <= x + f; tx++)
                        if ((tx < x || ty < y || tx >= x + f || ty >= y + f) && map.InBounds(tx, ty) && (map.IsFreshWater(tx, ty) || map.IsMountain(tx, ty))) return null;
                return NoSource;
            }
            if (IsCistern(type) || IsFountain(type))
                return world.Aqueducts.TouchesFootprint(x, y, f) || Planned(world, x, y, f) ? null : NoAqueduct;
            return null;
        }

        private static bool Planned(World world, int x, int y, int f)
        {
            if (world.PlannedAqueducts.Count == 0) return false;
            for (int ty = y - 1; ty <= y + f; ty++)
                for (int tx = x - 1; tx <= x + f; tx++)
                    if (world.PlannedAqueducts.Contains(((long)ty << 32) | (uint)tx)) return true;
            return false;
        }

        // ---- Queries ----

        /// <summary>True if the aqueduct on this tile carries water from a working spring house.</summary>
        public bool Flowing(int x, int y)
        {
            Refresh();
            if (!_world.Terrain.InBounds(x, y)) return false;
            int c = _channel[y * _world.Terrain.Width + x];
            return c > 0 && _flowing[c];
        }

        /// <summary>A field here is irrigated: a flowing aqueduct within <see cref="IrrigationReach"/> tiles.</summary>
        public bool Irrigated(int x, int y)
        {
            Refresh();
            return _world.Terrain.InBounds(x, y) && _irrigated[y * _world.Terrain.Width + x];
        }

        /// <summary>A fountain that has water now (flowing, or from a cistern on its channel).</summary>
        public bool Supplies(Building fountain)
        {
            Refresh();
            return _supplied.Contains(fountain.Id);
        }

        /// <summary>Water in a cistern, person-days.</summary>
        public int Stored(Building cistern) => _stored.TryGetValue(cistern.Id, out var v) ? v : 0;

        /// <summary>Water in all cisterns, person-days.</summary>
        public int StoredTotal { get { int n = 0; foreach (var c in _cisterns) n += Stored(c); return n; } }

        /// <summary>True if any channel the building touches is fed by a working spring house.</summary>
        public bool OnFlowingChannel(Building b)
        {
            Refresh();
            if (!_touching.TryGetValue(b.Id, out var list)) return false;
            foreach (int c in list) if (_flowing[c]) return true;
            return false;
        }

        /// <summary>A spring house that sends water: it has a road, its ground is held, and an aqueduct touches it.</summary>
        public bool SpringWorks(Building b) =>
            IsSpring(b.Type) && _world.Roads.Touches(b) && !EnemyOn(b) && _world.Aqueducts.Touches(b);

        private bool EnemyOn(Building b) => _world.Control != null && _world.Control.AnyEnemy(b.Origin.X, b.Origin.Y, b.Footprint);

        // ---- Network ----

        /// <summary>Works out the channels and which of them flow, when aqueducts, buildings, roads or the front line have changed.</summary>
        internal void Refresh()
        {
            var aq = _world.Aqueducts;
            int controlRev = _world.Control?.Revision ?? 0;
            if (_aqRev == aq.Revision && _buildingRev == _world.Buildings.Revision && _roadRev == _world.Roads.Revision && _controlRev == controlRev && _channel != null) return;
            _aqRev = aq.Revision; _buildingRev = _world.Buildings.Revision; _roadRev = _world.Roads.Revision; _controlRev = controlRev;

            var map = _world.Terrain;
            int w = map.Width, h = map.Height;
            if (_channel == null) { _channel = new int[w * h]; _irrigated = new bool[w * h]; }
            else { Array.Clear(_channel, 0, _channel.Length); Array.Clear(_irrigated, 0, _irrigated.Length); }

            // Channels: aqueduct tiles joined side to side, broken where the enemy holds a tile.
            int channels = 0;
            var stack = new Stack<int>();
            if (aq.Count > 0)
                for (int i = 0; i < w * h; i++)
                {
                    int x = i % w, y = i / w;
                    if (_channel[i] != 0 || !aq.Has(x, y) || Held(x, y)) continue;
                    channels++;
                    _channel[i] = channels;
                    stack.Push(i);
                    while (stack.Count > 0)
                    {
                        int k = stack.Pop(), kx = k % w, ky = k / w;
                        Visit(kx + 1, ky); Visit(kx - 1, ky); Visit(kx, ky + 1); Visit(kx, ky - 1);
                    }
                }
            void Visit(int vx, int vy)
            {
                if (!map.InBounds(vx, vy) || !aq.Has(vx, vy) || Held(vx, vy)) return;
                int j = vy * w + vx;
                if (_channel[j] != 0) return;
                _channel[j] = channels;
                stack.Push(j);
            }

            // Which channel each waterworks building touches, and which channels a working spring house feeds.
            _flowing = new bool[channels + 1];
            _springs.Clear(); _cisterns.Clear(); _fountains.Clear(); _touching.Clear();
            var alive = new HashSet<int>();
            foreach (var b in _world.Buildings.All)
            {
                if (!IsWaterworks(b.Type)) continue;
                var list = new List<int>();
                int f = b.Footprint;
                for (int ty = b.Origin.Y - 1; ty <= b.Origin.Y + f; ty++)
                    for (int tx = b.Origin.X - 1; tx <= b.Origin.X + f; tx++)
                    {
                        if (!map.InBounds(tx, ty)) continue;
                        int c = _channel[ty * w + tx];
                        if (c > 0 && !list.Contains(c)) list.Add(c);
                    }
                _touching[b.Id] = list;
                if (IsSpring(b.Type)) { _springs.Add(b); if (SpringWorks(b)) foreach (int c in list) _flowing[c] = true; }
                else if (IsCistern(b.Type)) { _cisterns.Add(b); alive.Add(b.Id); }
                else _fountains.Add(b);
            }
            // Forget demolished cisterns.
            if (_stored.Count > alive.Count)
            {
                var gone = new List<int>();
                foreach (var id in _stored.Keys) if (!alive.Contains(id)) gone.Add(id);
                foreach (var id in gone) _stored.Remove(id);
            }

            // Irrigation: land within reach of a flowing aqueduct tile.
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int c = _channel[y * w + x];
                    if (c == 0 || !_flowing[c]) continue;
                    for (int iy = Math.Max(0, y - IrrigationReach); iy <= Math.Min(h - 1, y + IrrigationReach); iy++)
                        for (int ix = Math.Max(0, x - IrrigationReach); ix <= Math.Min(w - 1, x + IrrigationReach); ix++)
                            _irrigated[iy * w + ix] = true;
                }
            UpdateSupplied();
            Revision++;
        }

        private bool Held(int x, int y) => _world.Control != null && _world.Control.EnemyHeld(x, y);

        /// <summary>Water stored on each channel.</summary>
        private long[] StoredByChannel()
        {
            var s = new long[_flowing.Length];
            foreach (var c in _cisterns)
            {
                int v = Stored(c);
                if (v <= 0 || EnemyOn(c)) continue;
                foreach (int ch in _touching[c.Id]) { s[ch] += v; break; }   // a cistern serves the first channel it touches
            }
            return s;
        }

        /// <summary>Which fountains have water now. Bumps <see cref="Revision"/> when that changes.</summary>
        private bool UpdateSupplied()
        {
            var stored = StoredByChannel();
            bool changed = false;
            int onCisterns = 0, dry = 0;
            var now = new HashSet<int>();
            foreach (var f in _fountains)
            {
                bool flows = false, store = false;
                if (!EnemyOn(f))
                    foreach (int c in _touching[f.Id]) { flows |= _flowing[c]; store |= stored[c] > 0; }
                if (flows || store) now.Add(f.Id); else dry++;
                if (!flows && store) onCisterns++;
            }
            if (!now.SetEquals(_supplied)) { _supplied.Clear(); _supplied.UnionWith(now); changed = true; }
            OnCisterns = onCisterns;
            DryFountains = dry;
            return changed;
        }

        // ---- Daily ----

        public void Daily()
        {
            Refresh();
            if (_cisterns.Count == 0) { DaysLeft = 99; return; }

            // Flowing channels fill their cisterns.
            foreach (var c in _cisterns)
            {
                if (EnemyOn(c)) continue;
                foreach (int ch in _touching[c.Id])
                    if (_flowing[ch]) { _stored[c.Id] = Math.Min(CisternCapacity, Stored(c) + CisternFillPerDay); break; }
            }

            // Channels with no spring drink from their cisterns: one person-day for each person in a home their fountains reach.
            var stored = StoredByChannel();
            long drinking = 0, left = 0;
            for (int ch = 1; ch < _flowing.Length; ch++)
            {
                if (_flowing[ch] || stored[ch] <= 0) continue;
                int people = PeopleServed(ch);
                if (people == 0) continue;
                drinking += people;
                left += stored[ch];
                int need = people;
                foreach (var c in _cisterns)
                {
                    if (need == 0) break;
                    if (EnemyOn(c) || _touching[c.Id].Count == 0 || _touching[c.Id][0] != ch) continue;
                    int take = Math.Min(need, Stored(c));
                    _stored[c.Id] = Stored(c) - take;
                    need -= take;
                }
            }
            DaysLeft = drinking == 0 ? 99 : (int)Math.Min(99, left / drinking);
            if (UpdateSupplied()) Revision++;
        }

        /// <summary>People in homes reached by the fountains on a channel.</summary>
        private int PeopleServed(int channel)
        {
            var homes = new HashSet<int>();
            int people = 0;
            foreach (var f in _fountains)
            {
                if (EnemyOn(f) || !_touching[f.Id].Contains(channel) || !_world.Roads.Touches(f)) continue;
                foreach (var h in _world.Buildings.All)
                    if (h.Type.IsHousing && h.Residents > 0 && Services.InReach(f, Services.Fountain.Reach, h) && homes.Add(h.Id)) people += h.Residents;
            }
            return people;
        }

        /// <summary>Tests: fill every cistern.</summary>
        internal void FillCisterns() { Refresh(); foreach (var c in _cisterns) _stored[c.Id] = CisternCapacity; UpdateSupplied(); }
    }
}
