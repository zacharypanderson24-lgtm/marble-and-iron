using System;
using MarbleIron.Core;

namespace MarbleIron.Sim.Terrain
{
    public enum WaterKind : byte
    {
        None = 0,
        /// <summary>Open sea. Impassable on foot; later the basis for harbours and naval play.</summary>
        Sea = 1,
        /// <summary>Running river. Impassable on foot until bridged (roads, work package 1.3).</summary>
        River = 2,
        /// <summary>Shallow river crossing. Passable on foot at a high cost; a natural choke point.</summary>
        Ford = 3,
    }

    /// <summary>
    /// The local terrain of one settlement map. Heights are integers on the tile corners (vertices), as in
    /// Thornwick: a W×H tile map has (W+1)×(H+1) vertices. Per-tile layers hold water, fertility, forest
    /// and stone. All values are integers, so the map is bit-identical on every platform.
    /// Generated from the world seed (see <see cref="TerrainGenerator"/>); later edits (levelling, felling,
    /// quarrying) bump the change stamp of the 16×16 chunk they touch, so views rebuild only that chunk.
    /// </summary>
    public sealed class TerrainMap
    {
        public const int MinHeight = -8;
        public const int MaxHeight = 8;
        /// <summary>A tile whose average corner height is at least this is mountain: impassable, unbuildable.</summary>
        public const int MountainLevel = 4;
        public const int MaxTrees = 4;
        public const int MaxFertility = 100;
        public const int MaxStone = 100;
        public const int ChunkSize = 16;

        public int Width { get; }
        public int Height { get; }
        public int ChunksX { get; }
        public int ChunksY { get; }

        private readonly sbyte[] _vertexHeights;
        private readonly byte[] _water, _fertility, _trees, _stone;
        private readonly int[] _chunkStamps;

        /// <summary>The suggested place to found the settlement: fertile, near fresh water, flat, well connected.</summary>
        public TileCoord StartSite { get; internal set; }

        /// <summary>Which water features the generator chose for this map.</summary>
        public TerrainLayout Layout { get; internal set; }

        /// <summary>The settlement's biome and climate from the world map (D32); null when made without one.</summary>
        public Geography.LocalClimate Climate { get; internal set; }

        public TerrainMap(int width, int height)
        {
            if (width < ChunkSize || height < ChunkSize || width % ChunkSize != 0 || height % ChunkSize != 0)
                throw new ArgumentException($"Map size must be a positive multiple of {ChunkSize}");
            Width = width; Height = height;
            ChunksX = width / ChunkSize; ChunksY = height / ChunkSize;
            _vertexHeights = new sbyte[(width + 1) * (height + 1)];
            int n = width * height;
            _water = new byte[n]; _fertility = new byte[n]; _trees = new byte[n]; _stone = new byte[n];
            _chunkStamps = new int[ChunksX * ChunksY];
        }

        public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;
        private int T(int x, int y) => y * Width + x;

        // ---- Heights -------------------------------------------------------------------------

        /// <summary>Height of vertex (a, b), clamped to the map edge.</summary>
        public int VertexHeight(int a, int b)
        {
            a = a < 0 ? 0 : a > Width ? Width : a;
            b = b < 0 ? 0 : b > Height ? Height : b;
            return _vertexHeights[b * (Width + 1) + a];
        }

        internal void SetVertexHeight(int a, int b, int h)
        {
            if (h < MinHeight || h > MaxHeight) throw new ArgumentOutOfRangeException(nameof(h));
            _vertexHeights[b * (Width + 1) + a] = (sbyte)h;
        }

        /// <summary>Sum of the tile's four corner heights: the tile's level in quarter steps (exact, no rounding).</summary>
        public int Level4(int x, int y) =>
            VertexHeight(x, y) + VertexHeight(x + 1, y) + VertexHeight(x, y + 1) + VertexHeight(x + 1, y + 1);

        /// <summary>Highest corner minus lowest corner: 0 is flat.</summary>
        public int Spread(int x, int y)
        {
            int a = VertexHeight(x, y), b = VertexHeight(x + 1, y), c = VertexHeight(x, y + 1), d = VertexHeight(x + 1, y + 1);
            return Math.Max(Math.Max(a, b), Math.Max(c, d)) - Math.Min(Math.Min(a, b), Math.Min(c, d));
        }

        public bool IsMountain(int x, int y) => Level4(x, y) >= MountainLevel * 4;

        // ---- Tile layers ---------------------------------------------------------------------

        public WaterKind Water(int x, int y) => (WaterKind)_water[T(x, y)];
        public bool IsWater(int x, int y) => _water[T(x, y)] != 0;
        /// <summary>Fresh water: river or ford (the sea is salt).</summary>
        public bool IsFreshWater(int x, int y) { var w = Water(x, y); return w == WaterKind.River || w == WaterKind.Ford; }
        /// <summary>Soil fertility 0–100. Water and mountain tiles are 0.</summary>
        public int Fertility(int x, int y) => _fertility[T(x, y)];
        /// <summary>Trees on the tile, 0–4 (each tree is a unit of timber).</summary>
        public int Trees(int x, int y) => _trees[T(x, y)];
        /// <summary>Quarryable stone, 0–100.</summary>
        public int Stone(int x, int y) => _stone[T(x, y)];

        internal void SetWater(int x, int y, WaterKind w) => _water[T(x, y)] = (byte)w;
        internal void SetFertility(int x, int y, int v) => _fertility[T(x, y)] = (byte)Clamp(v, 0, MaxFertility);
        internal void SetTrees(int x, int y, int v) => _trees[T(x, y)] = (byte)Clamp(v, 0, MaxTrees);
        internal void SetStone(int x, int y, int v) => _stone[T(x, y)] = (byte)Clamp(v, 0, MaxStone);

        // ---- Change stamps -------------------------------------------------------------------

        public int ChunkStamp(int cx, int cy) => _chunkStamps[cy * ChunksX + cx];

        /// <summary>
        /// Marks the chunk holding tile (x, y) as changed, plus any neighbouring chunk that shares its corners.
        /// A stamp only has to change, so a chunk counted twice is harmless.
        /// </summary>
        internal void Touch(int x, int y)
        {
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int tx = x + dx, ty = y + dy;
                    if (InBounds(tx, ty)) _chunkStamps[(ty / ChunkSize) * ChunksX + tx / ChunkSize]++;
                }
        }

        // ---- Identity ------------------------------------------------------------------------

        /// <summary>Stable 64-bit hash of every layer. Equal maps have equal hashes on every platform.</summary>
        public ulong ComputeHash()
        {
            ulong h = StableHash.Combine((ulong)Width, (ulong)Height);
            foreach (var v in _vertexHeights) h = StableHash.Combine(h, (ulong)(byte)v);
            for (int i = 0; i < _water.Length; i++)
                h = StableHash.Combine(h, (ulong)_water[i] | (ulong)_fertility[i] << 8 | (ulong)_trees[i] << 16 | (ulong)_stone[i] << 24);
            return StableHash.Combine(h, (ulong)(StartSite.X * 65536 + StartSite.Y));
        }

        internal static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;
    }

    public readonly struct TileCoord : IEquatable<TileCoord>
    {
        public readonly int X, Y;
        public TileCoord(int x, int y) { X = x; Y = y; }
        public bool Equals(TileCoord o) => X == o.X && Y == o.Y;
        public override bool Equals(object obj) => obj is TileCoord o && Equals(o);
        public override int GetHashCode() => X * 73856093 ^ Y * 19349663;
        public override string ToString() => $"({X}, {Y})";
    }

    [Flags]
    public enum TerrainLayout : byte { None = 0, River = 1, Coast = 2 }
}
