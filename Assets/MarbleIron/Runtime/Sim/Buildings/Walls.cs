using System;
using System.Collections.Generic;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim.Buildings
{
    /// <summary>Pieces of fortification, one per tile (D36). Numbers are fixed for saves: append, never renumber.</summary>
    public enum WallKind : byte
    {
        None = 0, Palisade = 1, StoneWall = 2, Rampart = 3, Ditch = 4,
        TimberGate = 5, StoneGate = 6, TimberTower = 7, StoneTower = 8,
    }

    /// <summary>
    /// The settlement's fortifications (D36): palisades, stone walls, earth ramparts, ditches, gates and towers,
    /// drawn tile by tile like roads. Each piece has hit points; damage from a battle stays until it is repaired
    /// (a little every day). A wall with no hit points left is a breach: rubble anyone can scramble through.
    /// Gates go on roads (that is what they are for); everything else keeps off roads, water and mountains.
    /// Battles (<see cref="Combat.Battle"/>) read this map for who can go where.
    /// </summary>
    public sealed class WallMap
    {
        /// <summary>Model neighbour bits, the building art's road mask: 1 = −y, 2 = −x, 4 = +y, 8 = +x.</summary>
        public const int MinusY = 1, MinusX = 2, PlusY = 4, PlusX = 8;
        /// <summary>Hit points repaired a day, in hundredths of a piece's full strength.</summary>
        public const int RepairPercentPerDay = 2;

        private readonly TerrainMap _map;
        private readonly byte[] _kind;
        private readonly int[] _hp;

        public int Revision { get; private set; }
        public int Count { get; private set; }

        public WallMap(TerrainMap map)
        {
            _map = map ?? throw new ArgumentNullException(nameof(map));
            _kind = new byte[map.Width * map.Height];
            _hp = new int[map.Width * map.Height];
        }

        public static void Register(Simulation sim)
        {
            if (sim.World.Walls == null) return;
            sim.Scheduler.Daily("wall repairs", w => w.Walls.Repair());
        }

        public static int MaxHp(WallKind k) => k switch
        {
            WallKind.Palisade => 300,
            WallKind.StoneWall => 1200,
            WallKind.Rampart => 800,
            WallKind.TimberGate => 400,
            WallKind.StoneGate => 1000,
            WallKind.TimberTower => 500,
            WallKind.StoneTower => 1500,
            _ => 0,
        };

        public static string Name(WallKind k) => k switch
        {
            WallKind.Palisade => "Palisade",
            WallKind.StoneWall => "Stone wall",
            WallKind.Rampart => "Earth rampart",
            WallKind.Ditch => "Ditch",
            WallKind.TimberGate => "Timber gate",
            WallKind.StoneGate => "Stone gate",
            WallKind.TimberTower => "Timber tower",
            WallKind.StoneTower => "Stone tower",
            _ => "",
        };

        /// <summary>The technology a piece needs (D37); palisades and timber gates are known from the start.</summary>
        public static Tech.TechId RequiredTech(WallKind k) => k switch
        {
            WallKind.Ditch => Tech.TechId.Earthworks,
            WallKind.Rampart => Tech.TechId.Earthworks,
            WallKind.TimberTower => Tech.TechId.WatchTowers,
            WallKind.StoneWall => Tech.TechId.StoneFortification,
            WallKind.StoneGate => Tech.TechId.StoneFortification,
            WallKind.StoneTower => Tech.TechId.StoneFortification,
            _ => Tech.TechId.None,
        };

        public static bool IsGate(WallKind k) => k == WallKind.TimberGate || k == WallKind.StoneGate;
        public static bool IsTower(WallKind k) => k == WallKind.TimberTower || k == WallKind.StoneTower;
        /// <summary>A piece men stand on and fight from, that blocks the way while it stands (all but ditches).</summary>
        public static bool IsBarrier(WallKind k) => k != WallKind.None && k != WallKind.Ditch;

        public WallKind At(int x, int y) => _map.InBounds(x, y) ? (WallKind)_kind[y * _map.Width + x] : WallKind.None;
        public bool Has(int x, int y) => At(x, y) != WallKind.None;
        public int Hp(int x, int y) => _map.InBounds(x, y) ? _hp[y * _map.Width + x] : 0;
        /// <summary>A barrier battered down to nothing: rubble until repaired.</summary>
        public bool IsBreached(int x, int y) { var k = At(x, y); return IsBarrier(k) && Hp(x, y) <= 0; }

        /// <summary>Which neighbours join this piece, in the model's bits. Ditches join ditches; everything else joins every barrier.</summary>
        public int Mask(int x, int y)
        {
            var k = At(x, y);
            if (k == WallKind.None) return 0;
            bool ditch = k == WallKind.Ditch;
            bool J(int a, int b) { var n = At(a, b); return ditch ? n == WallKind.Ditch : IsBarrier(n); }
            return (J(x, y - 1) ? MinusY : 0) | (J(x - 1, y) ? MinusX : 0) | (J(x, y + 1) ? PlusY : 0) | (J(x + 1, y) ? PlusX : 0);
        }

        /// <summary>The model for the piece on this tile, and its quarter turns (gates turn to lie across their wall).</summary>
        public string ModelId(int x, int y, out int rotation)
        {
            rotation = 0;
            var k = At(x, y);
            int m = Mask(x, y);
            switch (k)
            {
                case WallKind.Palisade: return $"def_1x1_Palisade_{m:00}";
                case WallKind.StoneWall: return $"def_1x1_StoneWall_{m:00}";
                case WallKind.Rampart: return $"def_1x1_Rampart_{m:00}";
                case WallKind.Ditch: return $"def_1x1_Ditch_{m:00}";
                case WallKind.TimberTower: return $"def_1x1_WallTower_{m:00}";
                case WallKind.StoneTower: return $"def_1x1_StoneTower_{m:00}";
                case WallKind.TimberGate:
                case WallKind.StoneGate:
                    // The gatehouse carries its wall along y; when the wall runs along x, turn it a quarter.
                    if ((m & (MinusX | PlusX)) != 0 && (m & (MinusY | PlusY)) == 0) rotation = 1;
                    return k == WallKind.TimberGate ? "def_1x1_Gatehouse" : "def_1x1_StoneGatehouse";
                default: return null;
            }
        }

        /// <summary>Why this piece can't go here, or null if it can (ignoring a piece already there).</summary>
        public string Blocker(World world, int x, int y, WallKind kind)
        {
            if (!_map.InBounds(x, y)) return "Off the map";
            if (_map.IsWater(x, y)) return "Can't build on water";
            if (_map.IsMountain(x, y)) return "The mountain is wall enough";
            if (world.Buildings != null && world.Buildings.At(x, y) != null) return "A building is in the way";
            bool road = world.Roads != null && world.Roads.Has(x, y);
            if (road && !IsGate(kind)) return "Put a gate where a wall crosses a road";
            return null;
        }

        internal bool Set(int x, int y, WallKind kind)
        {
            int i = y * _map.Width + x;
            if (_kind[i] == (byte)kind && _hp[i] == MaxHp(kind)) return false;
            if (_kind[i] == 0 && kind != 0) Count++;
            else if (_kind[i] != 0 && kind == 0) Count--;
            _kind[i] = (byte)kind;
            _hp[i] = MaxHp(kind);
            return true;
        }

        /// <summary>Takes hit points off a piece (from a battle). Returns true when this blow brought it down.</summary>
        public bool Damage(int x, int y, int amount)
        {
            if (!IsBarrier(At(x, y)) || amount <= 0) return false;
            int i = y * _map.Width + x;
            if (_hp[i] <= 0) return false;
            _hp[i] = Math.Max(0, _hp[i] - amount);
            Revision++;
            return _hp[i] == 0;
        }

        public void Repair()
        {
            bool any = false;
            for (int i = 0; i < _kind.Length; i++)
            {
                int max = MaxHp((WallKind)_kind[i]);
                if (max == 0 || _hp[i] >= max) continue;
                _hp[i] = Math.Min(max, _hp[i] + Math.Max(1, max * RepairPercentPerDay / 100));
                any = true;
            }
            if (any) Revision++;
        }

        internal void Bump() => Revision++;
    }

    /// <summary>Lays a line of one kind of fortification (a straight drag or one corner, like roads), or clears it with <see cref="WallKind.None"/>.</summary>
    public sealed class BuildWallCommand : ICommand
    {
        public IReadOnlyList<TileCoord> Tiles { get; }
        public WallKind Kind { get; }

        public BuildWallCommand(IReadOnlyList<TileCoord> tiles, WallKind kind) { Tiles = tiles ?? Array.Empty<TileCoord>(); Kind = kind; }

        public CommandResult Validate(World world)
        {
            if (world.Walls == null) return CommandResult.Reject("This world has no map");
            if (Kind == WallKind.None)
            {
                foreach (var t in Tiles) if (world.Walls.Has(t.X, t.Y)) return CommandResult.Ok;
                return CommandResult.Reject("No walls here");
            }
            var tech = WallMap.RequiredTech(Kind);
            if (world.Research != null && !world.Research.Knows(tech))
                return CommandResult.Reject($"{WallMap.Name(Kind)}: needs {Tech.TechTree.Get(tech).Name}");
            string reason = null;
            foreach (var t in Tiles)
            {
                if (world.Walls.At(t.X, t.Y) == Kind) continue;
                var b = world.Control != null && world.Control.EnemyHeld(t.X, t.Y) ? ControlMap.HeldReason : world.Walls.Blocker(world, t.X, t.Y, Kind);
                if (b == null) return CommandResult.Ok;
                reason ??= b;
            }
            return CommandResult.Reject(reason ?? "That is already built");
        }

        public void Apply(World world)
        {
            var walls = world.Walls;
            var map = world.Terrain;
            bool any = false, zones = false;
            foreach (var t in Tiles)
            {
                if (Kind == WallKind.None) { if (walls.Has(t.X, t.Y)) any |= walls.Set(t.X, t.Y, WallKind.None); continue; }
                if (walls.At(t.X, t.Y) == Kind || walls.Blocker(world, t.X, t.Y, Kind) != null) continue;
                any |= walls.Set(t.X, t.Y, Kind);
                if (map.Trees(t.X, t.Y) > 0) { map.SetTrees(t.X, t.Y, 0); map.Touch(t.X, t.Y); }
                if (world.Zones != null) zones |= world.Zones.Set(t.X, t.Y, ZoneKind.None, 0);
            }
            if (any) walls.Bump();
            if (zones) world.Zones.Bump();
        }
    }
}
