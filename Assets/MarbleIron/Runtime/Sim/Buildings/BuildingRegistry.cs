using System;
using System.Collections.Generic;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim.Buildings
{
    /// <summary>One building standing on the map.</summary>
    public sealed class Building
    {
        /// <summary>Unique within the world, never reused. 0 is never a building.</summary>
        public int Id { get; }
        public BuildingType Type { get; }
        /// <summary>The footprint's lowest-x, lowest-y tile.</summary>
        public TileCoord Origin { get; }
        /// <summary>Quarter turns, 0–3, about the footprint centre.</summary>
        public int Rotation { get; }
        /// <summary>Ground level the building stands on, in height levels (the footprint's lowest corner).</summary>
        public int BaseHeight { get; }
        /// <summary>Housing level 1–4 (0 for other buildings). Can be above the model's own level when no model of the higher level exists yet.</summary>
        public int Level { get; internal set; }
        /// <summary>The day the building reached its current level (or was built).</summary>
        public int LevelSinceDay { get; internal set; }
        /// <summary>People living here (homes only; see <see cref="Population"/>).</summary>
        public int Residents { get; internal set; }
        /// <summary>Homes: the service needs (<see cref="Need"/> bits) that working service buildings reach now (D47).</summary>
        public int Covered { get; internal set; }
        /// <summary>Homes: the goods needs a market handed out at the last month end (D47).</summary>
        public int Supplied { get; internal set; }
        /// <summary>Homes: a forum or tax office reaches it, so it pays taxes (D47).</summary>
        public bool Taxed { get; internal set; }

        public int Footprint => Type.Footprint;

        internal Building(int id, BuildingType type, TileCoord origin, int rotation, int baseHeight, int day)
        {
            Id = id; Type = type; Origin = origin; Rotation = rotation; BaseHeight = baseHeight;
            Level = type.Level;
            LevelSinceDay = day;
        }

        public bool Covers(int x, int y) =>
            x >= Origin.X && y >= Origin.Y && x < Origin.X + Footprint && y < Origin.Y + Footprint;
    }

    /// <summary>
    /// Every building on the local map, plus a tile occupancy grid. Read by presentation through
    /// <see cref="Revision"/>; changed only by commands (<see cref="PlaceBuildingCommand"/>, <see cref="DemolishCommand"/>).
    /// </summary>
    public sealed class BuildingRegistry
    {
        /// <summary>
        /// PROVISIONAL until levelling exists: the most a footprint's corners may differ in height, in levels.
        /// Generated slopes rise at most one level per tile, so 1 allows gentle ground but not hillsides.
        /// </summary>
        public const int MaxSlope = 1;

        private readonly TerrainMap _map;
        private readonly int[] _occupant;   // building id per tile, 0 = free
        private readonly Dictionary<int, Building> _byId = new Dictionary<int, Building>();
        private readonly List<Building> _all = new List<Building>();
        private int _nextId = 1;

        /// <summary>Bumped whenever a building is added or removed.</summary>
        public int Revision { get; private set; }
        public IReadOnlyList<Building> All => _all;
        public int Count => _all.Count;

        /// <summary>The current day, stamped on new buildings. Set by the simulation each tick.</summary>
        internal int Day { get; set; }

        private readonly RoadMap _roads;

        public BuildingRegistry(TerrainMap map, RoadMap roads = null)
        {
            _map = map ?? throw new ArgumentNullException(nameof(map));
            _roads = roads;
            _occupant = new int[map.Width * map.Height];
        }

        public Building At(int x, int y)
        {
            if (!_map.InBounds(x, y)) return null;
            int id = _occupant[y * _map.Width + x];
            return id == 0 ? null : _byId[id];
        }

        public Building Get(int id) => _byId.TryGetValue(id, out var b) ? b : null;

        /// <summary>Whether <paramref name="type"/> fits with its lowest-x, lowest-y tile at (x, y). Changes nothing.</summary>
        /// <summary>Fortifications (D36), which buildings can't stand on. Set by the world.</summary>
        internal WallMap Walls { get; set; }
        internal AqueductMap Aqueducts { get; set; }
        internal ControlMap Control { get; set; }

        public CommandResult CanPlace(BuildingType type, int x, int y) => CanPlace(type, x, y, null);

        /// <summary>As <see cref="CanPlace(BuildingType,int,int)"/>, but buildings for which <paramref name="replaceable"/> is true don't count as in the way.</summary>
        internal CommandResult CanPlace(BuildingType type, int x, int y, Func<Building, bool> replaceable)
        {
            if (type == null) return CommandResult.Reject("Unknown building");
            if (Food.Shore.IsShoreBuilding(type)) return Food.Shore.CanPlace(_map, this, _roads, type, x, y);   // D28: half on water
            int f = type.Footprint;
            if (!_map.InBounds(x, y) || !_map.InBounds(x + f - 1, y + f - 1)) return CommandResult.Reject("Off the map");
            int lo = int.MaxValue, hi = int.MinValue;
            for (int ty = y; ty < y + f; ty++)
                for (int tx = x; tx < x + f; tx++)
                {
                    if (_map.IsWater(tx, ty)) return CommandResult.Reject("Can't build on water");
                    if (_map.IsMountain(tx, ty)) return CommandResult.Reject("Can't build on mountains");
                    if (_roads != null && _roads.Has(tx, ty)) return CommandResult.Reject("A road is in the way");
                    if (Walls != null && Walls.Has(tx, ty)) return CommandResult.Reject("A wall is in the way");
                    if (Aqueducts != null && Aqueducts.Has(tx, ty)) return CommandResult.Reject("An aqueduct is in the way");
                    if (Control != null && Control.EnemyHeld(tx, ty)) return CommandResult.Reject(ControlMap.HeldReason);   // D45
                    int occupant = _occupant[ty * _map.Width + tx];
                    if (occupant != 0 && (replaceable == null || !replaceable(_byId[occupant]))) return CommandResult.Reject("Something is already built here");
                }
            for (int b = y; b <= y + f; b++)
                for (int a = x; a <= x + f; a++)
                {
                    int h = _map.VertexHeight(a, b);
                    if (h < lo) lo = h;
                    if (h > hi) hi = h;
                }
            if (hi - lo > MaxSlope) return CommandResult.Reject("The ground is too steep");
            return CommandResult.Ok;
        }

        /// <summary>Adds the building and clears the trees under it. Call only after <see cref="CanPlace"/> accepted it.</summary>
        internal Building Add(BuildingType type, int x, int y, int rotation)
        {
            int f = type.Footprint, lo = int.MaxValue;
            for (int b = y; b <= y + f; b++)
                for (int a = x; a <= x + f; a++)
                    lo = Math.Min(lo, _map.VertexHeight(a, b));
            // D28: a shore building turns to face the water and stands at its land half's height.
            if (Food.Shore.IsShoreBuilding(type) && Food.Shore.TryFacing(_map, x, y, f, Food.Shore.NeedsSea(type), out int facing))
            {
                rotation = facing;
                lo = Food.Shore.LandBase(_map, x, y, f, facing);
            }
            var building = new Building(_nextId++, type, new TileCoord(x, y), ((rotation % 4) + 4) % 4, lo, Day);
            for (int ty = y; ty < y + f; ty++)
                for (int tx = x; tx < x + f; tx++)
                {
                    _occupant[ty * _map.Width + tx] = building.Id;
                    if (_map.Trees(tx, ty) > 0) { _map.SetTrees(tx, ty, 0); _map.Touch(tx, ty); }   // timber is lost until 1.8 storage
                }
            _byId.Add(building.Id, building);
            _all.Add(building);
            Revision++;
            return building;
        }

        internal void Remove(Building building)
        {
            if (building == null || !_byId.Remove(building.Id)) return;
            _all.Remove(building);
            int f = building.Footprint;
            for (int ty = building.Origin.Y; ty < building.Origin.Y + f; ty++)
                for (int tx = building.Origin.X; tx < building.Origin.X + f; tx++)
                    _occupant[ty * _map.Width + tx] = 0;
            Revision++;
        }
    }
}
