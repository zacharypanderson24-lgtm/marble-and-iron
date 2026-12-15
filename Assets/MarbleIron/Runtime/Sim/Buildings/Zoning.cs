using System;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim.Buildings
{
    /// <summary>
    /// What the player has zoned a tile for (brief §7: ordinary homes grow on zoned land, they aren't placed).
    /// Only housing so far; commercial, farming and the other zones of the brief come with their work packages.
    /// </summary>
    public enum ZoneKind : byte
    {
        None = 0,
        /// <summary>Houses (residential models), levels 1–4.</summary>
        LowDensityHousing = 1,
        /// <summary>Apartment blocks (apartment models), levels 1–4.</summary>
        DenseHousing = 2,
        /// <summary>Fields worked from a farmhouse (D25): only within the 16×16 tiles round a farmhouse that has a road.</summary>
        Farmland = 3,
        /// <summary>Ground worked from a quarry (D25): only within the 16×16 tiles round a quarry that has a road.</summary>
        QuarryArea = 4,
        /// <summary>Grazing worked from a livestock farm (D28): only within the 16×16 tiles round a livestock farm that has a road.</summary>
        Pasture = 5,
    }

    public static class ZoneKinds
    {
        public static HousingDensity Density(this ZoneKind zone) =>
            zone == ZoneKind.LowDensityHousing ? HousingDensity.Low : zone == ZoneKind.DenseHousing ? HousingDensity.Dense : HousingDensity.None;
    }

    /// <summary>
    /// The zone of every tile, and for housing zones the level the player zoned it for (1–4, D23): a
    /// "level 3 houses" zone grows level-3 houses. Farmland and pasture tiles also carry the player's choice
    /// (D28): the <see cref="Food.Crop"/> or <see cref="Food.Livestock"/> zoned there. Changed only by <see cref="ZoneCommand"/>.
    /// </summary>
    public sealed class ZoneMap
    {
        public const int MaxLevel = 4;

        private readonly TerrainMap _map;
        private readonly byte[] _zone, _level, _choice;
        /// <summary>Zoned tiles of each kind in each 16×16 chunk ([kind * chunks + chunk]), so daily scans skip empty land.</summary>
        private readonly int[] _chunkCounts;
        private const int KindCount = 6;

        /// <summary>Bumped whenever any tile's zone changes.</summary>
        public int Revision { get; private set; }
        public int ZonedCount { get; private set; }

        public ZoneMap(TerrainMap map)
        {
            _map = map ?? throw new ArgumentNullException(nameof(map));
            _zone = new byte[map.Width * map.Height];
            _level = new byte[map.Width * map.Height];
            _choice = new byte[map.Width * map.Height];
            _chunkCounts = new int[KindCount * map.ChunksX * map.ChunksY];
        }

        /// <summary>How many tiles of chunk (cx, cy) are zoned <paramref name="zone"/>.</summary>
        public int CountInChunk(ZoneKind zone, int cx, int cy) => _chunkCounts[(int)zone * _map.ChunksX * _map.ChunksY + cy * _map.ChunksX + cx];

        /// <summary>How many tiles of chunk (cx, cy) are zoned at all.</summary>
        public int ZonedInChunk(int cx, int cy)
        {
            int n = 0;
            for (int k = 1; k < KindCount; k++) n += CountInChunk((ZoneKind)k, cx, cy);
            return n;
        }

        /// <summary>
        /// Calls <paramref name="visit"/> for every tile zoned as one of the given kinds, in row order (y, then x),
        /// the same order as a scan of the whole map, skipping chunks that hold none. Cheap on a 512×512 map (D29).
        /// </summary>
        public void ForEachZoned(ZoneKind a, ZoneKind b, Action<int, int> visit)
        {
            int n = TerrainMap.ChunkSize, cxs = _map.ChunksX, chunks = cxs * _map.ChunksY, w = _map.Width;
            for (int y = 0; y < _map.Height; y++)
            {
                int row = (y / n) * cxs;
                for (int cx = 0; cx < cxs; cx++)
                {
                    int c = row + cx;
                    if (_chunkCounts[(int)a * chunks + c] == 0 && _chunkCounts[(int)b * chunks + c] == 0) continue;
                    for (int x = cx * n, end = x + n; x < end; x++)
                    {
                        byte z = _zone[y * w + x];
                        if (z != 0 && (z == (byte)a || z == (byte)b)) visit(x, y);
                    }
                }
            }
        }

        /// <summary>Calls <paramref name="visit"/> for every tile zoned <paramref name="zone"/>, in row order.</summary>
        public void ForEachZoned(ZoneKind zone, Action<int, int> visit) => ForEachZoned(zone, zone, visit);

        public ZoneKind At(int x, int y) => _map.InBounds(x, y) ? (ZoneKind)_zone[y * _map.Width + x] : ZoneKind.None;

        /// <summary>The zoned level, 1–4; 0 where nothing is zoned.</summary>
        public int LevelAt(int x, int y) => _map.InBounds(x, y) ? _level[y * _map.Width + x] : 0;

        /// <summary>The crop (farmland) or herd (pasture) zoned on the tile as its enum value; 0 for none.</summary>
        public byte ChoiceAt(int x, int y) => _map.InBounds(x, y) ? _choice[y * _map.Width + x] : (byte)0;

        public Food.Crop CropAt(int x, int y) => At(x, y) == ZoneKind.Farmland ? (Food.Crop)ChoiceAt(x, y) : Food.Crop.None;
        public Food.Livestock LivestockAt(int x, int y) => At(x, y) == ZoneKind.Pasture ? (Food.Livestock)ChoiceAt(x, y) : Food.Livestock.None;

        /// <summary>Whether a tile can carry a zone at all: dry land below the mountains.</summary>
        public bool Zonable(int x, int y) => _map.InBounds(x, y) && !_map.IsWater(x, y) && !_map.IsMountain(x, y);

        internal bool Set(int x, int y, ZoneKind zone, int level, byte choice = 0)
        {
            int i = y * _map.Width + x;
            if (zone == ZoneKind.None) { level = 0; choice = 0; }
            if (_zone[i] == (byte)zone && _level[i] == level && _choice[i] == choice) return false;
            if (_zone[i] == 0) ZonedCount++;
            if (zone == ZoneKind.None) ZonedCount--;
            int chunks = _map.ChunksX * _map.ChunksY, c = (y / TerrainMap.ChunkSize) * _map.ChunksX + x / TerrainMap.ChunkSize;
            _chunkCounts[_zone[i] * chunks + c]--;
            _chunkCounts[(int)zone * chunks + c]++;
            _zone[i] = (byte)zone;
            _level[i] = (byte)level;
            _choice[i] = choice;
            return true;
        }

        internal void Bump() => Revision++;
    }

    /// <summary>
    /// Zones (or, with <see cref="ZoneKind.None"/>, unzones) the rectangle between two corner tiles for one
    /// kind of housing at one level. Water and mountain tiles are skipped, and so are tiles under buildings
    /// that aren't housing (a forum isn't zoned). Homes already there are rebuilt to the new level in time;
    /// unzoning leaves them standing as they are.
    /// </summary>
    public sealed class ZoneCommand : ICommand
    {
        public TileCoord From { get; }
        public TileCoord To { get; }
        public ZoneKind Zone { get; }
        /// <summary>1–4 for a housing zone; ignored when unzoning.</summary>
        public int Level { get; }
        /// <summary>The crop for farmland (wheat by default) or the herd for pasture (chickens by default), as its enum value; 0 otherwise.</summary>
        public byte Choice { get; }

        public ZoneCommand(TileCoord from, TileCoord to, ZoneKind zone, int level = 1)
            : this(from, to, zone, level, zone == ZoneKind.Farmland ? (byte)Food.Crop.Wheat : zone == ZoneKind.Pasture ? (byte)Food.Livestock.Chickens : (byte)0) { }

        private ZoneCommand(TileCoord from, TileCoord to, ZoneKind zone, int level, byte choice)
        {
            From = from; To = to; Zone = zone;
            Level = zone == ZoneKind.None ? 0 : Math.Max(1, Math.Min(ZoneMap.MaxLevel, level));
            Choice = zone == ZoneKind.Farmland || zone == ZoneKind.Pasture ? choice : (byte)0;
        }

        /// <summary>Zones farmland that grows <paramref name="crop"/> (D28).</summary>
        public static ZoneCommand Crops(TileCoord from, TileCoord to, Food.Crop crop) =>
            new ZoneCommand(from, to, ZoneKind.Farmland, 1, (byte)(crop == Food.Crop.None ? Food.Crop.Wheat : crop));

        /// <summary>Zones pasture for <paramref name="animal"/> (D28).</summary>
        public static ZoneCommand Pasture(TileCoord from, TileCoord to, Food.Livestock animal) =>
            new ZoneCommand(from, to, ZoneKind.Pasture, 1, (byte)(animal == Food.Livestock.None ? Food.Livestock.Chickens : animal));

        public Food.Crop Crop => Zone == ZoneKind.Farmland ? (Food.Crop)Choice : Food.Crop.None;
        public Food.Livestock Animal => Zone == ZoneKind.Pasture ? (Food.Livestock)Choice : Food.Livestock.None;

        private static bool Worked(ZoneKind zone) => zone == ZoneKind.Farmland || zone == ZoneKind.QuarryArea || zone == ZoneKind.Pasture;

        private bool Changes(World world, int x, int y)
        {
            if (!world.Zones.Zonable(x, y) || world.Roads.Has(x, y)) return false;
            if (world.Control != null && world.Control.EnemyHeld(x, y)) return false;   // D45
            if (world.Zones.At(x, y) == Zone && world.Zones.LevelAt(x, y) == Level && world.Zones.ChoiceAt(x, y) == Choice) return false;
            var b = world.Buildings.At(x, y);
            if (b != null && !b.Type.IsHousing && !Farmland.IsGrown(b.Type)) return false;
            if (Worked(Zone) && !world.Farmland.Served(Zone, x, y)) return false;
            return true;
        }

        /// <summary>Why the chosen crop or herd can't be zoned yet, or null.</summary>
        private string Locked(World world)
        {
            var stage = world.Food != null ? world.Food.Stage : Food.SettlementStage.EarlyVillage;
            if (Zone == ZoneKind.Farmland && Food.Agriculture.Unlocks(Crop) > stage)
                return Food.Agriculture.LockedReason(Food.Agriculture.Name(Crop), Food.Agriculture.Unlocks(Crop));
            if (Zone == ZoneKind.Pasture && Food.Agriculture.Unlocks(Animal) > stage)
                return Food.Agriculture.LockedReason(Food.Agriculture.Name(Animal), Food.Agriculture.Unlocks(Animal));
            return null;
        }

        private void Rect(World world, out int x0, out int y0, out int x1, out int y1)
        {
            var map = world.Terrain;
            x0 = Math.Max(0, Math.Min(From.X, To.X)); x1 = Math.Min(map.Width - 1, Math.Max(From.X, To.X));
            y0 = Math.Max(0, Math.Min(From.Y, To.Y)); y1 = Math.Min(map.Height - 1, Math.Max(From.Y, To.Y));
        }

        public CommandResult Validate(World world)
        {
            if (world.Zones == null) return CommandResult.Reject("This world has no map");
            string locked = Locked(world);
            if (locked != null) return CommandResult.Reject(locked);
            Rect(world, out int x0, out int y0, out int x1, out int y1);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    if (Changes(world, x, y)) return CommandResult.Ok;
            if (world.Control != null && world.Control.EnemyCount > 0)
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                        if (world.Control.EnemyHeld(x, y)) return CommandResult.Reject(ControlMap.HeldReason);
            return CommandResult.Reject(
                Zone == ZoneKind.None ? "Nothing zoned here"
                : Zone == ZoneKind.Farmland ? "Farmland goes within the 16×16 tiles round a farmhouse that has a road"
                : Zone == ZoneKind.QuarryArea ? "Quarry ground goes within the 16×16 tiles round a quarry that has a road"
                : Zone == ZoneKind.Pasture ? "Pasture goes within the 16×16 tiles round a livestock farm that has a road"
                : "Nothing here can take that zone");
        }

        public void Apply(World world)
        {
            Rect(world, out int x0, out int y0, out int x1, out int y1);
            bool any = false;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    if (Changes(world, x, y))
                    {
                        // A field on a tile that stops being farmland, or pasture that stops being pasture, is cleared.
                        var b = world.Buildings.At(x, y);
                        if (b != null && ((Farmland.IsField(b.Type) && Zone != ZoneKind.Farmland) || (Farmland.IsPasture(b.Type) && Zone != ZoneKind.Pasture)))
                            world.Farmland.RemoveField(b);
                        any |= world.Zones.Set(x, y, Zone, Level, Choice);
                        // A new crop on an existing field shows at once (vineyard, grove or field).
                        if (Zone == ZoneKind.Farmland) world.Farmland.RetypeAt(x, y);
                    }
            if (any) world.Zones.Bump();
        }

        public override string ToString() =>
            Zone == ZoneKind.None ? $"Unzone {From}–{To}"
            : Zone == ZoneKind.Farmland ? $"Zone {From}–{To} as farmland for {Crop}"
            : Zone == ZoneKind.Pasture ? $"Zone {From}–{To} as pasture for {Animal}"
            : $"Zone {From}–{To} as {Zone} level {Level}";
    }
}
