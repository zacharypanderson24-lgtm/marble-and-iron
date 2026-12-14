using System;
using System.Collections.Generic;
using MarbleIron.Core;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim.Geography
{
    /// <summary>What covers one cell of the greater world map.</summary>
    public enum MapTerrain : byte
    {
        Ocean, Sea, Lake,
        Plains, Grassland, Scrub, Forest, Hills, Mountains, Desert, Wetland,
    }

    /// <summary>
    /// The greater world around the player's settlement (D32): a Mediterranean-style inland sea with peninsulas,
    /// islands and three surrounding landmasses, divided into named regions, each with a city. generated once from
    /// the world seed by <see cref="WorldMapGenerator"/> and read-only afterwards. One cell is 8 × 8 km
    /// (<see cref="CellKm"/>). Presentation draws it in the Map window.
    /// </summary>
    public sealed class WorldMap
    {
        /// <summary>Kilometres across one cell (owner, 2026-12-14: the map is about half the real Mediterranean's size).</summary>
        public const int CellKm = 8;

        public int Width { get; }
        public int Height { get; }

        internal readonly MapTerrain[] TerrainCells;
        internal readonly short[] ElevationCells;
        internal readonly byte[] TemperatureCells, MoistureCells, FertilityCells, RiverCells;
        internal readonly ushort[] RegionCells;
        internal readonly List<MapRegion> RegionList = new List<MapRegion>();

        /// <summary>The cell where the player's settlement stands.</summary>
        public TileCoord PlayerSite { get; internal set; }

        /// <summary>The region the player's settlement is in.</summary>
        public MapRegion PlayerRegion => RegionAt(PlayerSite.X, PlayerSite.Y);

        /// <summary>Every region, in id order (<c>Regions[i].Id == i + 1</c>).</summary>
        public IReadOnlyList<MapRegion> Regions => RegionList;

        internal WorldMap(int width, int height)
        {
            Width = width;
            Height = height;
            int n = width * height;
            TerrainCells = new MapTerrain[n];
            ElevationCells = new short[n];
            TemperatureCells = new byte[n];
            MoistureCells = new byte[n];
            FertilityCells = new byte[n];
            RiverCells = new byte[n];
            RegionCells = new ushort[n];
        }

        public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

        public MapTerrain Terrain(int x, int y) => TerrainCells[y * Width + x];

        public bool IsWater(int x, int y) => IsWaterKind(Terrain(x, y));
        public static bool IsWaterKind(MapTerrain t) => t <= MapTerrain.Lake;

        /// <summary>Height above the sea in metres; negative is depth under water.</summary>
        public int Elevation(int x, int y) => ElevationCells[y * Width + x];

        /// <summary>0 (cold north) to 100 (hot south).</summary>
        public int Temperature(int x, int y) => TemperatureCells[y * Width + x];

        /// <summary>0 (desert) to 100 (wet).</summary>
        public int Moisture(int x, int y) => MoistureCells[y * Width + x];

        /// <summary>Soil fertility, 0–100.</summary>
        public int Fertility(int x, int y) => FertilityCells[y * Width + x];

        /// <summary>
        /// Where a river in this cell flows: 0 none, 1 north (−y), 2 east (+x), 3 south (+y), 4 west (−x).
        /// A river's last cell flows into the sea or a lake.
        /// </summary>
        public int RiverFlow(int x, int y) => RiverCells[y * Width + x];
        public bool IsRiver(int x, int y) => RiverCells[y * Width + x] != 0;

        /// <summary>The region id of a land cell (1-based), 0 for water.</summary>
        public int RegionId(int x, int y) => RegionCells[y * Width + x];

        public MapRegion RegionAt(int x, int y)
        {
            int id = InBounds(x, y) ? RegionCells[y * Width + x] : 0;
            return id == 0 ? null : RegionList[id - 1];
        }

        /// <summary>True if the cell is land touching the sea or ocean (not a lake).</summary>
        public bool IsCoast(int x, int y)
        {
            if (IsWater(x, y)) return false;
            for (int d = 0; d < 4; d++)
            {
                int nx = x + Dx[d], ny = y + Dy[d];
                if (InBounds(nx, ny) && Terrain(nx, ny) <= MapTerrain.Sea) return true;
            }
            return false;
        }

        /// <summary>Neighbour offsets in the order of <see cref="RiverFlow"/> − 1: north, east, south, west.</summary>
        public static readonly int[] Dx = { 0, 1, 0, -1 }, Dy = { -1, 0, 1, 0 };

        public static string TerrainName(MapTerrain t) => t switch
        {
            MapTerrain.Ocean => "Ocean",
            MapTerrain.Sea => "Sea",
            MapTerrain.Lake => "Lake",
            MapTerrain.Plains => "Fertile plains",
            MapTerrain.Grassland => "Grassland",
            MapTerrain.Scrub => "Dry scrub",
            MapTerrain.Forest => "Forest",
            MapTerrain.Hills => "Hills",
            MapTerrain.Mountains => "Mountains",
            MapTerrain.Desert => "Desert",
            MapTerrain.Wetland => "Wetland",
            _ => t.ToString(),
        };

        /// <summary>Stable hash of everything generated, for the pinned-output test.</summary>
        public ulong ComputeHash()
        {
            ulong h = StableHash.Combine((ulong)Width, (ulong)Height);
            for (int i = 0; i < TerrainCells.Length; i++)
            {
                h = StableHash.Combine(h, (ulong)TerrainCells[i] | (ulong)(ushort)ElevationCells[i] << 8 | (ulong)TemperatureCells[i] << 24
                    | (ulong)MoistureCells[i] << 32 | (ulong)FertilityCells[i] << 40 | (ulong)RiverCells[i] << 48);
                h = StableHash.Combine(h, RegionCells[i]);
            }
            foreach (var r in RegionList)
                h = StableHash.Combine(StableHash.Combine(h, StableHash.OfString(r.Name + "/" + r.CityName)), (ulong)(r.Seat.X * 65536 + r.Seat.Y));
            return StableHash.Combine(h, (ulong)(PlayerSite.X * 65536 + PlayerSite.Y));
        }
    }

    /// <summary>A named region of the world map with a city at its seat. Figures are averages over its land cells.</summary>
    public sealed class MapRegion
    {
        public int Id { get; internal set; }
        /// <summary>The land's name, such as "Tarsania".</summary>
        public string Name { get; internal set; }
        /// <summary>The city at the seat, such as "Tarsum". For the player's region, the player's settlement.</summary>
        public string CityName { get; internal set; }
        public TileCoord Seat { get; internal set; }
        public bool IsPlayer { get; internal set; }
        public int Cells { get; internal set; }
        /// <summary>The commonest land cover.</summary>
        public MapTerrain MainTerrain { get; internal set; }
        public bool Coastal { get; internal set; }
        public bool HasRiver { get; internal set; }
        public int Fertility { get; internal set; }
        public int Temperature { get; internal set; }
        public int Moisture { get; internal set; }
        /// <summary>Share of the region that is hills or mountains, 0–100.</summary>
        public int Highlands { get; internal set; }

        /// <summary>A short description for the map, e.g. "Coastal fertile plains with a river, warm and dry".</summary>
        public string Describe()
        {
            string s = (Coastal ? "Coastal " : "Inland ") + WorldMap.TerrainName(MainTerrain).ToLowerInvariant();
            if (HasRiver) s += " with a river";
            string temp = Temperature < 40 ? "cool" : Temperature < 62 ? "mild" : "hot";
            string wet = Moisture < 25 ? "arid" : Moisture < 45 ? "dry" : Moisture < 65 ? "temperate" : "wet";
            return s + ", " + temp + " and " + wet;
        }
    }
}
