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
    }

    public static class ZoneKinds
    {
        public static HousingDensity Density(this ZoneKind zone) =>
            zone == ZoneKind.LowDensityHousing ? HousingDensity.Low : zone == ZoneKind.DenseHousing ? HousingDensity.Dense : HousingDensity.None;
    }

    /// <summary>
    /// The zone of every tile, and for housing zones the level the player zoned it for (1–4, D23): a
    /// "level 3 houses" zone grows level-3 houses. Changed only by <see cref="ZoneCommand"/>.
    /// </summary>
    public sealed class ZoneMap
    {
        public const int MaxLevel = 4;

        private readonly TerrainMap _map;
        private readonly byte[] _zone, _level;

        /// <summary>Bumped whenever any tile's zone changes.</summary>
        public int Revision { get; private set; }
        public int ZonedCount { get; private set; }

        public ZoneMap(TerrainMap map)
        {
            _map = map ?? throw new ArgumentNullException(nameof(map));
            _zone = new byte[map.Width * map.Height];
            _level = new byte[map.Width * map.Height];
        }

        public ZoneKind At(int x, int y) => _map.InBounds(x, y) ? (ZoneKind)_zone[y * _map.Width + x] : ZoneKind.None;

        /// <summary>The zoned level, 1–4; 0 where nothing is zoned.</summary>
        public int LevelAt(int x, int y) => _map.InBounds(x, y) ? _level[y * _map.Width + x] : 0;

        /// <summary>Whether a tile can carry a zone at all: dry land below the mountains.</summary>
        public bool Zonable(int x, int y) => _map.InBounds(x, y) && !_map.IsWater(x, y) && !_map.IsMountain(x, y);

        internal bool Set(int x, int y, ZoneKind zone, int level)
        {
            int i = y * _map.Width + x;
            if (zone == ZoneKind.None) level = 0;
            if (_zone[i] == (byte)zone && _level[i] == level) return false;
            if (_zone[i] == 0) ZonedCount++;
            if (zone == ZoneKind.None) ZonedCount--;
            _zone[i] = (byte)zone;
            _level[i] = (byte)level;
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

        public ZoneCommand(TileCoord from, TileCoord to, ZoneKind zone, int level = 1)
        {
            From = from; To = to; Zone = zone;
            Level = zone == ZoneKind.None ? 0 : Math.Max(1, Math.Min(ZoneMap.MaxLevel, level));
        }

        private bool Changes(World world, int x, int y)
        {
            if (!world.Zones.Zonable(x, y) || world.Roads.Has(x, y)) return false;
            if (world.Zones.At(x, y) == Zone && world.Zones.LevelAt(x, y) == Level) return false;
            var b = world.Buildings.At(x, y);
            if (b != null && !b.Type.IsHousing && !Farmland.IsField(b.Type)) return false;
            if ((Zone == ZoneKind.Farmland || Zone == ZoneKind.QuarryArea) && !world.Farmland.Served(Zone, x, y)) return false;
            return true;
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
            Rect(world, out int x0, out int y0, out int x1, out int y1);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    if (Changes(world, x, y)) return CommandResult.Ok;
            return CommandResult.Reject(
                Zone == ZoneKind.None ? "Nothing zoned here"
                : Zone == ZoneKind.Farmland ? "Farmland goes within the 16×16 tiles round a farmhouse that has a road"
                : Zone == ZoneKind.QuarryArea ? "Quarry ground goes within the 16×16 tiles round a quarry that has a road"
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
                        // A field on a tile that stops being farmland is cleared.
                        var b = world.Buildings.At(x, y);
                        if (b != null && Farmland.IsField(b.Type) && Zone != ZoneKind.Farmland) world.Farmland.RemoveField(b);
                        any |= world.Zones.Set(x, y, Zone, Level);
                    }
            if (any) world.Zones.Bump();
        }

        public override string ToString() => Zone == ZoneKind.None ? $"Unzone {From}–{To}" : $"Zone {From}–{To} as {Zone} level {Level}";
    }
}
