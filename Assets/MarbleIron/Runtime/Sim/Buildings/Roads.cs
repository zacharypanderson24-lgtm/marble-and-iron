using System;
using System.Collections.Generic;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim.Buildings
{
    /// <summary>
    /// Work package 1.3 (first slice): which tiles carry a road. Roads go on dry land and across fords, not on
    /// mountains, open river or sea (bridges come later), and not under buildings. Homes need a road beside
    /// them to grow (D24). Changed only by <see cref="BuildRoadCommand"/> and <see cref="DemolishCommand"/>.
    /// </summary>
    public sealed class RoadMap
    {
        /// <summary>Neighbour bits for <see cref="Mask"/>: +x, +y, −x, −y (Unity: +X, +Z, −X, −Z).</summary>
        public const int East = 1, North = 2, West = 4, South = 8;

        private readonly TerrainMap _map;
        private readonly bool[] _road;

        public int Revision { get; private set; }
        public int Count { get; private set; }

        public RoadMap(TerrainMap map)
        {
            _map = map ?? throw new ArgumentNullException(nameof(map));
            _road = new bool[map.Width * map.Height];
        }

        public bool Has(int x, int y) => _map.InBounds(x, y) && _road[y * _map.Width + x];

        /// <summary>Which of the four neighbours also carry a road (bits <see cref="East"/>…<see cref="South"/>).</summary>
        public int Mask(int x, int y) =>
            (Has(x + 1, y) ? East : 0) | (Has(x, y + 1) ? North : 0) | (Has(x - 1, y) ? West : 0) | (Has(x, y - 1) ? South : 0);

        /// <summary>A road on a tile touching the building's footprint (a side or a corner): the building is connected (D48).</summary>
        public bool Touches(Building b) => TouchesFootprint(b.Origin.X, b.Origin.Y, b.Footprint);

        /// <summary>A road on a tile touching the <paramref name="f"/>×<paramref name="f"/> footprint from (x, y).</summary>
        public bool TouchesFootprint(int x, int y, int f)
        {
            for (int ty = y - 1; ty <= y + f; ty++)
                for (int tx = x - 1; tx <= x + f; tx++)
                    if ((tx < x || ty < y || tx >= x + f || ty >= y + f) && Has(tx, ty)) return true;
            return false;
        }

        /// <summary>Why a road can't go on this tile, or null if it can (ignoring any road already there).</summary>
        public string Blocker(World world, int x, int y)
        {
            if (!_map.InBounds(x, y)) return "Off the map";
            var water = _map.Water(x, y);
            if (water == WaterKind.Sea) return "Roads can't cross the sea";
            if (water == WaterKind.River) return "Roads cross rivers only at fords until bridges arrive";
            if (_map.IsMountain(x, y)) return "Roads can't climb mountains";
            if (world.Buildings.At(x, y) != null) return "A building is in the way";
            if (world.Walls != null && world.Walls.Has(x, y) && !WallMap.IsGate(world.Walls.At(x, y))) return "A wall is in the way: build a gate there";
            return null;
        }

        internal bool Set(int x, int y, bool road)
        {
            int i = y * _map.Width + x;
            if (_road[i] == road) return false;
            _road[i] = road;
            Count += road ? 1 : -1;
            return true;
        }

        internal void Bump() => Revision++;

        /// <summary>
        /// The tiles of an L-shaped road from <paramref name="from"/> to <paramref name="to"/>: along the longer
        /// axis first, then the shorter, so a drag lays a straight road or one corner.
        /// </summary>
        public static List<TileCoord> Path(TileCoord from, TileCoord to)
        {
            var path = new List<TileCoord>();
            int dx = Math.Sign(to.X - from.X), dy = Math.Sign(to.Y - from.Y);
            bool xFirst = Math.Abs(to.X - from.X) >= Math.Abs(to.Y - from.Y);
            int x = from.X, y = from.Y;
            path.Add(new TileCoord(x, y));
            if (xFirst)
            {
                while (x != to.X) { x += dx; path.Add(new TileCoord(x, y)); }
                while (y != to.Y) { y += dy; path.Add(new TileCoord(x, y)); }
            }
            else
            {
                while (y != to.Y) { y += dy; path.Add(new TileCoord(x, y)); }
                while (x != to.X) { x += dx; path.Add(new TileCoord(x, y)); }
            }
            return path;
        }
    }

    /// <summary>Lays road on every tile of <see cref="Tiles"/> that can take one (others are skipped). Clears trees and the zone under it.</summary>
    public sealed class BuildRoadCommand : ICommand
    {
        public IReadOnlyList<TileCoord> Tiles { get; }

        public BuildRoadCommand(IReadOnlyList<TileCoord> tiles) { Tiles = tiles ?? Array.Empty<TileCoord>(); }

        public CommandResult Validate(World world)
        {
            if (world.Roads == null) return CommandResult.Reject("This world has no map");
            string reason = null;
            foreach (var t in Tiles)
            {
                if (world.Roads.Has(t.X, t.Y)) continue;
                var blocker = world.Control != null && world.Control.EnemyHeld(t.X, t.Y) ? ControlMap.HeldReason : world.Roads.Blocker(world, t.X, t.Y);
                if (blocker == null) return CommandResult.Ok;
                reason ??= blocker;
            }
            return CommandResult.Reject(reason ?? "There's already a road here");
        }

        public void Apply(World world)
        {
            var map = world.Terrain;
            bool any = false, zones = false;
            foreach (var t in Tiles)
            {
                if (world.Roads.Has(t.X, t.Y) || world.Roads.Blocker(world, t.X, t.Y) != null) continue;
                if (world.Control != null && world.Control.EnemyHeld(t.X, t.Y)) continue;
                any |= world.Roads.Set(t.X, t.Y, true);
                if (map.Trees(t.X, t.Y) > 0) { map.SetTrees(t.X, t.Y, 0); map.Touch(t.X, t.Y); }
                zones |= world.Zones.Set(t.X, t.Y, ZoneKind.None, 0);
            }
            if (any) world.Roads.Bump();
            if (zones) world.Zones.Bump();
        }

        public override string ToString() => $"Road of {Tiles.Count} tiles";
    }
}
