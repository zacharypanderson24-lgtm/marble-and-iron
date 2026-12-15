using System;
using System.Collections.Generic;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Military;
using MarbleIron.Sim.Tech;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim.Combat
{
    public enum BattleKind : byte { Raid = 0, Assault = 1, Expedition = 2, Siege = 3, Sally = 4 }
    public enum BattleOutcome : byte { Undecided = 0, AttackersWon = 1, DefendersWon = 2 }

    /// <summary>
    /// A raid or siege fought on the settlement's real map (D37, SIEGE.md). The field is a window of the local
    /// map round the town; who can go where comes from the same rules as everything else: mountains, sea, rivers
    /// (except fords) and cliffs stop everyone (<see cref="TerrainMovement"/>), buildings block, roads are quicker,
    /// and the town's walls (<see cref="WallMap"/>) shut attackers out. Closed gates must be battered in (a ram
    /// does it fast, men with axes slowly); walls are crossed by ladders or a siege tower, or through a breach;
    /// ditches stop engines and slow men; towers can't be climbed. Each group follows a shared flow field to its
    /// target (Dijkstra from the target over the field, cached per target, side and kit), and a tile holds one
    /// group, so gates, streets, passes and breaches are real choke points. Everything is integer maths with no
    /// randomness in the fighting, so a battle replays exactly. Every number is PROVISIONAL.
    /// </summary>
    public sealed partial class Battle
    {
        // ---- Tuning (PROVISIONAL) ----
        /// <summary>Largest side of the field, in tiles (SIEGE.md budget: a 128-ish window round the town).</summary>
        public const int MaxSide = 160, Margin = 18;
        /// <summary>The attackers have this many steps to take the town; then they give up and the defenders have won.</summary>
        public const int StepLimit = 1500;
        /// <summary>Steps attackers must hold the heart of the town, with no defender near, to take it.</summary>
        public const int HoldHeartSteps = 20, HeartGuardRange = 3;
        /// <summary>How far a defending group goes from its post to meet attackers, in the open and behind walls.</summary>
        public const int GuardRange = 7, WallGuardRange = 12;
        /// <summary>Raiders give up once they have lost this share of their men (PROVISIONAL): they came for plunder, not to die.</summary>
        public const int RaidGiveUpPercent = 40;
        public const int RoutMorale = 15, RallyMorale = 35, RoutStrengthPercent = 15;
        public const int ClimbSteps = 8, MinCrew = 10;
        public const int RamDamage = 20, RamWallDamage = 10, StoneThrowerDamage = 40;
        public const int BallistaHundredths = 150, TowerArtilleryHundredths = 120, BoilingOilHundredths = 160, LiliaHundredths = 100;
        /// <summary>Steps an engine needs to wind and load between shots (PROVISIONAL guesses).</summary>
        public const int StoneThrowerReload = 6, BallistaReload = 2;
        public const int BallistaRange = 10, StoneThrowerRange = 12, TowerArtilleryRange = 10, TowerRangeBonus = 2;

        private const int Inf = int.MaxValue / 4;
        private const int AbLadders = 1, AbTower = 2, AbRam = 4, AbHeavy = 8;
        private static readonly int[] DX = { 1, 0, -1, 0 }, DY = { 0, 1, 0, -1 };

        private readonly World _world;
        /// <summary>The place being fought over: the home world for raids and exercises, a generated town for an expedition (D38).</summary>
        public World Site { get; }
        /// <summary>True when the fight is somewhere else (an expedition): views show <see cref="Site"/>, not the city.</summary>
        public bool IsAway => Site != _world;
        private readonly TerrainMap _map;
        private readonly int _ox, _oy, _w, _h;
        private readonly int[] _occupant;      // group id per field tile, 0 = empty
        private readonly bool[] _building;
        private readonly WallKind[] _wall;
        private readonly int[] _wallHp, _wallHpStart;
        private readonly List<BattleGroup> _groups = new List<BattleGroup>();
        private readonly Dictionary<long, int[]> _fields = new Dictionary<long, int[]>();
        private readonly List<long> _fieldOrder = new List<long>();
        private readonly Stack<int[]> _spare = new Stack<int[]>();
        private MinHeap _heap;
        private readonly bool _boilingOil, _lilia, _towerArtillery;
        private int _nextId = 1, _heartHeld, _wallVersion, _fieldVersion = -1;
        private bool[] _outside;

        public BattleKind Kind { get; }
        /// <summary>The side the player commands; the other side is run by the AI.</summary>
        public Side PlayerSide { get; }
        public TileCoord Heart { get; }
        /// <summary>Where the attackers came from and run back to.</summary>
        public TileCoord AttackerEntry { get; private set; }
        public int Step { get; private set; }
        public BattleOutcome Outcome { get; private set; }
        public bool Finished => Outcome != BattleOutcome.Undecided;
        /// <summary>What happened, in a few lines for the result screen. Set when the battle ends.</summary>
        public string Summary { get; private set; } = "";
        /// <summary>Bumped on every change, for views.</summary>
        public int Revision { get; private set; }
        public int FieldsComputed { get; private set; }

        /// <summary>The field: a window of the local map.</summary>
        public int OriginX => _ox;
        public int OriginY => _oy;
        public int Width => _w;
        public int Height => _h;
        public IReadOnlyList<BattleGroup> Groups => _groups;
        public int HeartHeld => _heartHeld;

        internal Battle(World world, BattleKind kind, Side playerSide, TileCoord heart, World site = null)
        {
            _world = world ?? throw new ArgumentNullException(nameof(world));
            Site = site ?? world;
            world = Site;   // the field is laid out from the place being fought over
            _map = world.Terrain ?? throw new ArgumentException("A battle needs a map");
            Kind = kind;
            PlayerSide = playerSide;
            Heart = heart;

            // The field: everything built, plus a margin, at most MaxSide across, centred on the heart if bigger.
            int minX = heart.X, minY = heart.Y, maxX = heart.X, maxY = heart.Y;
            void Grow(int x, int y) { if (x < minX) minX = x; if (y < minY) minY = y; if (x > maxX) maxX = x; if (y > maxY) maxY = y; }
            if (world.Buildings != null) foreach (var b in world.Buildings.All) { Grow(b.Origin.X, b.Origin.Y); Grow(b.Origin.X + b.Footprint - 1, b.Origin.Y + b.Footprint - 1); }
            if (world.Walls != null && world.Walls.Count > 0)
                for (int y = 0; y < _map.Height; y++)
                    for (int x = 0; x < _map.Width; x++)
                        if (world.Walls.Has(x, y)) Grow(x, y);
            minX -= Margin; minY -= Margin; maxX += Margin; maxY += Margin;
            if (maxX - minX + 1 > MaxSide) { minX = heart.X - MaxSide / 2; maxX = minX + MaxSide - 1; }
            if (maxY - minY + 1 > MaxSide) { minY = heart.Y - MaxSide / 2; maxY = minY + MaxSide - 1; }
            minX = Math.Max(0, minX); minY = Math.Max(0, minY);
            maxX = Math.Min(_map.Width - 1, maxX); maxY = Math.Min(_map.Height - 1, maxY);
            _ox = minX; _oy = minY; _w = maxX - minX + 1; _h = maxY - minY + 1;

            int n = _w * _h;
            _occupant = new int[n];
            _building = new bool[n];
            _wall = new WallKind[n];
            _wallHp = new int[n];
            _wallHpStart = new int[n];
            var research = world.Research;
            bool ironbound = research != null && research.Knows(TechId.IronboundGates);
            for (int ly = 0; ly < _h; ly++)
                for (int lx = 0; lx < _w; lx++)
                {
                    int i = ly * _w + lx, x = lx + _ox, y = ly + _oy;
                    _building[i] = world.Buildings != null && world.Buildings.At(x, y) != null;
                    if (world.Walls == null) continue;
                    _wall[i] = world.Walls.At(x, y);
                    int hp = world.Walls.Hp(x, y);
                    if (ironbound && WallMap.IsGate(_wall[i])) hp *= 2;
                    _wallHp[i] = _wallHpStart[i] = hp;
                }
            // The defenders hold the town, so its technology is theirs.
            _boilingOil = research != null && research.Knows(TechId.BoilingOil);
            _lilia = research != null && research.Knows(TechId.Lilia);
            _towerArtillery = research != null && research.Knows(TechId.TowerArtillery);
        }

        // ---- Reading the field ----

        public bool InField(int x, int y) => x >= _ox && y >= _oy && x < _ox + _w && y < _oy + _h;
        private int Local(int x, int y) => (y - _oy) * _w + (x - _ox);
        private int Local(TileCoord t) => Local(t.X, t.Y);
        private TileCoord World(int i) => new TileCoord(i % _w + _ox, i / _w + _oy);

        /// <summary>The fortification on a tile and what is left of it.</summary>
        public WallKind WallAt(int x, int y) => InField(x, y) ? _wall[Local(x, y)] : WallKind.None;
        public int WallHp(int x, int y) => InField(x, y) ? _wallHp[Local(x, y)] : 0;
        public int WallHpStart(int x, int y) => InField(x, y) ? _wallHpStart[Local(x, y)] : 0;
        private bool Intact(int i) => WallMap.IsBarrier(_wall[i]) && _wallHp[i] > 0;
        /// <summary>A standing wall, rampart or tower: men on it are above the ground. Men in a gateway fight at ground level.</summary>
        public bool IsRaised(int x, int y) => InField(x, y) && Intact(Local(x, y)) && !WallMap.IsGate(_wall[Local(x, y)]);

        public BattleGroup GroupAt(int x, int y)
        {
            if (!InField(x, y)) return null;
            int id = _occupant[Local(x, y)];
            return id == 0 ? null : Find(id);
        }

        public BattleGroup Find(int id)
        {
            foreach (var g in _groups) if (g.Id == id) return g;
            return null;
        }

        public int ActiveCount(Side side)
        {
            int n = 0;
            foreach (var g in _groups) if (g.Side == side && g.Active) n++;
            return n;
        }

        public int MenLeft(Side side)
        {
            int n = 0;
            foreach (var g in _groups) if (g.Side == side && !g.Gone) n += g.Strength;
            return n;
        }

        /// <summary>Whether a group could get to this tile at all, by its own kit and the walls as they stand now.</summary>
        public bool CanReach(BattleGroup g, TileCoord target)
        {
            if (!InField(target.X, target.Y)) return false;
            var f = Field(Local(target), g.Side, Abilities(g));
            return f[Local(g.Tile)] < Inf;
        }


        /// <summary>
        /// Outside the walls: tiles an enemy could walk to from the attackers' way in without going through a wall,
        /// gate or tower as they stood when the fight began. With no closed ring, everything is outside. Worked out
        /// once: a breach doesn't turn the town into open country (defenders still hold the inside of the ring).
        /// </summary>
        public bool IsOutside(int x, int y)
        {
            if (!InField(x, y)) return true;
            if (_outside == null)
            {
                _outside ??= new bool[_w * _h];
                System.Array.Clear(_outside, 0, _outside.Length);
                var queue = new Queue<int>();
                int start = Local(AttackerEntry);
                _outside[start] = true;
                queue.Enqueue(start);
                while (queue.Count > 0)
                {
                    int u = queue.Dequeue(), ux = u % _w, uy = u / _w;
                    for (int d = 0; d < 4; d++)
                    {
                        int vx = ux + DX[d], vy = uy + DY[d];
                        if (vx < 0 || vy < 0 || vx >= _w || vy >= _h) continue;
                        int v = vy * _w + vx;
                        if (_outside[v] || (WallMap.IsBarrier(_wall[v]) && _wallHpStart[v] > 0) || _building[v]) continue;
                        if (TerrainMovement.StepCost(_map, ux + _ox, uy + _oy, vx + _ox, vy + _oy) == TerrainMovement.Impassable) continue;
                        _outside[v] = true;
                        queue.Enqueue(v);
                    }
                }
            }
            return _outside[Local(x, y)];
        }

        // ---- Setting up ----

        internal BattleGroup Add(Side side, GroupSpec spec, TileCoord near)
        {
            int at = FreeTileNear(Local(Clamp(near)), side, spec.HasEngine ? AbilitiesOf(spec.Engine) : 0);
            if (at < 0) return null;
            var g = new BattleGroup(_nextId++, side, spec.Name, spec.Kind, Math.Max(1, spec.Strength), spec.Morale, spec.Experience,
                spec.FormationId, spec.HasEngine, spec.Engine, World(at));
            g.Post = g.Tile;
            _groups.Add(g);
            _occupant[at] = g.Id;
            Revision++;
            return g;
        }

        internal void SetEntry(TileCoord entry) => AttackerEntry = Clamp(entry);

        private TileCoord Clamp(TileCoord t) =>
            new TileCoord(Math.Max(_ox, Math.Min(_ox + _w - 1, t.X)), Math.Max(_oy, Math.Min(_oy + _h - 1, t.Y)));

        /// <summary>The nearest empty tile a group of this side can stand on (breadth-first over tiles it can walk).</summary>
        private int FreeTileNear(int start, Side side, int ab)
        {
            var seen = new bool[_w * _h];
            var queue = new Queue<int>();
            queue.Enqueue(start);
            seen[start] = true;
            int guard = 0;
            while (queue.Count > 0 && guard++ < _w * _h)
            {
                int i = queue.Dequeue();
                if (_occupant[i] == 0 && CanStand(i, side, ab)) return i;
                int x = i % _w, y = i / _w;
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + DX[d], ny = y + DY[d];
                    if (nx < 0 || ny < 0 || nx >= _w || ny >= _h) continue;
                    int j = ny * _w + nx;
                    if (seen[j]) continue;
                    seen[j] = true;
                    if (_building[j] || !TerrainMovement.IsPassable(_map, nx + _ox, ny + _oy)) continue;
                    queue.Enqueue(j);
                }
            }
            return -1;
        }

        private bool CanStand(int i, Side side, int ab)
        {
            if (_building[i]) return false;
            var t = World(i);
            if (!TerrainMovement.IsPassable(_map, t.X, t.Y)) return false;
            if (Intact(i)) return side == Side.Defenders && (ab & AbHeavy) == 0;
            if (_wall[i] == WallKind.Ditch && (ab & AbHeavy) != 0) return false;
            return true;
        }

        // ---- Orders ----

        /// <summary>
        /// The player's order to one of their groups. Hold ignores the target. Bombard needs a stone-thrower or
        /// ballista. Returns false (and changes nothing) for the other side's groups or a finished battle.
        /// </summary>
        public bool Command(int groupId, OrderKind order, TileCoord target)
        {
            var g = Find(groupId);
            if (g == null || Finished || g.Side != PlayerSide || !g.Active) return false;
            if (order == OrderKind.Bombard && !IsArtillery(g)) return false;
            SetOrder(g, order, target);
            return true;
        }

        /// <summary>The player gives up: their side withdraws and the other side wins.</summary>
        public void Concede()
        {
            if (Finished) return;
            foreach (var g in _groups) if (g.Side == PlayerSide && g.Active) SetOrder(g, OrderKind.Retreat, g.Tile);
            Finish(PlayerSide == Side.Attackers ? BattleOutcome.DefendersWon : BattleOutcome.AttackersWon, "You withdrew.");
        }

        private void SetOrder(BattleGroup g, OrderKind order, TileCoord target)
        {
            g.Order = order;
            g.Target = order == OrderKind.Hold ? g.Tile : Clamp(target);
            if (order == OrderKind.Defend) g.Post = g.Target;
            g.Climb = 0;
            Revision++;
        }

        // ---- Kit ----

        private static int AbilitiesOf(SiegeEngine e) => e switch
        {
            SiegeEngine.Ladders => AbLadders,
            SiegeEngine.SiegeTower => AbTower | AbHeavy,
            SiegeEngine.Ram => AbRam | AbHeavy,
            SiegeEngine.CoveredRam => AbRam | AbHeavy,
            SiegeEngine.Ballista => AbHeavy,
            SiegeEngine.StoneThrower => AbHeavy,
            _ => 0,   // mantlets are carried
        };

        private static int Abilities(BattleGroup g) => g.HasEngine && g.Strength >= MinCrew ? AbilitiesOf(g.Engine) : g.HasEngine ? AbilitiesOf(g.Engine) & AbHeavy : 0;

        public static bool IsArtillery(BattleGroup g) => g.HasEngine && (g.Engine == SiegeEngine.Ballista || g.Engine == SiegeEngine.StoneThrower);

        private static int StepPoints(BattleGroup g)
        {
            int speed = g.Type.Speed;
            if (g.HasEngine && g.Engine != SiegeEngine.Ladders && g.Engine != SiegeEngine.Mantlet) speed = 1;
            return 4 + 2 * speed;
        }

        // ---- Movement costs and flow fields ----

        /// <summary>
        /// Cost for a group of this side and kit to step from tile a into neighbouring tile b, in eighths of a flat
        /// step, or Inf. Includes the time to batter a gate or climb a wall, so routes weigh them against going round.
        /// </summary>
        private int Cost(int a, int b, Side side, int ab)
        {
            if (_building[b]) return Inf;
            var ta = World(a);
            var tb = World(b);
            int c = TerrainMovement.StepCost(_map, ta.X, ta.Y, tb.X, tb.Y);
            if (c == TerrainMovement.Impassable) return Inf;
            if (Site.Roads != null && Site.Roads.Has(tb.X, tb.Y)) c = Math.Max(4, c - 2);
            var k = _wall[b];
            if (k == WallKind.None) return c;
            bool heavy = (ab & AbHeavy) != 0;
            if (k == WallKind.Ditch) return heavy ? Inf : c + 24 + (side == Side.Attackers && _lilia ? 16 : 0);
            if (_wallHp[b] <= 0)   // a breach: rubble
                return (ab & AbTower) != 0 ? Inf : c + 16;
            if (side == Side.Defenders) return heavy ? Inf : c + 6;   // their own walls: up the stairs
            if (WallMap.IsGate(k)) return (ab & AbRam) != 0 ? c + 40 : heavy ? Inf : c + 300;
            if (k == WallKind.Rampart) return heavy ? Inf : c + 32;
            if (WallMap.IsTower(k)) return Inf;
            // Palisade or stone wall.
            if ((ab & AbTower) != 0) return c + 50;
            if ((ab & AbLadders) != 0) return c + 80;
            return Inf;
        }

        /// <summary>
        /// Distance to the target from every tile for a side and kit; cached until a wall or gate falls. A near
        /// field (for chasing an enemy a few tiles off) stops searching at <see cref="NearLimit"/>, so a moving
        /// target costs a small search a step, not the whole field: tiles beyond it read as unreachable.
        /// </summary>
        private int[] Field(int target, Side side, int ab, bool near = false)
        {
            if (_fieldVersion != _wallVersion)
            {
                foreach (var old in _fields.Values) _spare.Push(old);
                _fields.Clear(); _fieldOrder.Clear(); _fieldVersion = _wallVersion;
            }
            long key = ((long)target << 9) | (near ? 256L : 0L) | ((long)side << 4) | (long)ab;
            if (_fields.TryGetValue(key, out var f)) return f;
            f = ComputeField(target, side, ab, near ? NearLimit : Inf);
            _fields[key] = f;
            _fieldOrder.Add(key);
            if (_fieldOrder.Count > MaxFields)
            {
                _spare.Push(_fields[_fieldOrder[0]]);   // reuse the array: no garbage per field on phones
                _fields.Remove(_fieldOrder[0]);
                _fieldOrder.RemoveAt(0);
            }
            FieldsComputed++;
            return f;
        }

        /// <summary>Fields kept at once, and the reach of a near field (about 20 flat steps).</summary>
        public const int MaxFields = 32, NearLimit = 160, NearRange = 10;

        private int[] ComputeField(int target, Side side, int ab, int limit)
        {
            int n = _w * _h;
            var dist = _spare.Count > 0 ? _spare.Pop() : new int[n];
            for (int i = 0; i < n; i++) dist[i] = Inf;
            var heap = _heap ??= new MinHeap(n / 4 + 16);
            heap.Clear();
            dist[target] = 0;
            heap.Push(target, 0);
            while (heap.Count > 0)
            {
                heap.Pop(out int u, out int du);
                if (du > dist[u]) continue;
                int ux = u % _w, uy = u / _w;
                for (int d = 0; d < 4; d++)
                {
                    int vx = ux + DX[d], vy = uy + DY[d];
                    if (vx < 0 || vy < 0 || vx >= _w || vy >= _h) continue;
                    int v = vy * _w + vx;
                    int c = Cost(v, u, side, ab);   // walking from v into u
                    if (c >= Inf && u == target && TerrainMovement.IsPassable(_map, ux + _ox, uy + _oy)) c = 8;   // a building or tower as the goal: go up to it
                    if (c >= Inf) continue;
                    int nd = du + c;
                    if (nd > limit) continue;
                    if (nd < dist[v]) { dist[v] = nd; heap.Push(v, nd); }
                }
            }
            return dist;
        }

        /// <summary>A binary heap of (tile, distance), smallest first. Ties come out in a fixed order, so fields are deterministic.</summary>
        private sealed class MinHeap
        {
            private int[] _node, _key;
            public int Count { get; private set; }
            public MinHeap(int capacity) { _node = new int[capacity]; _key = new int[capacity]; }
            public void Clear() => Count = 0;

            public void Push(int node, int key)
            {
                if (Count == _node.Length) { Array.Resize(ref _node, Count * 2); Array.Resize(ref _key, Count * 2); }
                int i = Count++;
                while (i > 0)
                {
                    int p = (i - 1) / 2;
                    if (Less(_key[p], _node[p], key, node)) break;
                    _node[i] = _node[p]; _key[i] = _key[p]; i = p;
                }
                _node[i] = node; _key[i] = key;
            }

            public void Pop(out int node, out int key)
            {
                node = _node[0]; key = _key[0];
                int lastN = _node[--Count], lastK = _key[Count], i = 0;
                while (true)
                {
                    int c = 2 * i + 1;
                    if (c >= Count) break;
                    if (c + 1 < Count && Less(_key[c + 1], _node[c + 1], _key[c], _node[c])) c++;
                    if (Less(lastK, lastN, _key[c], _node[c])) break;
                    _node[i] = _node[c]; _key[i] = _key[c]; i = c;
                }
                _node[i] = lastN; _key[i] = lastK;
            }

            private static bool Less(int ka, int na, int kb, int nb) => ka < kb || (ka == kb && na <= nb);
        }

        // ---- Small helpers ----

        private static int Dist2(TileCoord a, TileCoord b) { int dx = a.X - b.X, dy = a.Y - b.Y; return dx * dx + dy * dy; }

        private void Finish(BattleOutcome outcome, string why)
        {
            if (Finished) return;
            Outcome = outcome;
            Summary = why;
            Revision++;
            ApplyResult();
        }
    }
}
