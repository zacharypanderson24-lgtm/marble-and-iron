using System;
using System.Collections.Generic;
using MarbleIron.Core;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim.Buildings
{
    /// <summary>
    /// Homes on zoned land (D23). The player zones land for houses (low density) or apartment blocks (dense)
    /// at a level from 1 to 4, and homes of that kind and level grow there, on zoned tiles next to a road.
    /// Rezoning to another level rebuilds the homes there to the new level over time. A level may need a
    /// larger model (level-3 houses are 2×2), so a rebuild can take in neighbouring homes of the same kind.
    /// Where no model exists for a level yet (apartments have art for levels 1–3), the home gets the level
    /// and the highest model below it.
    /// Homes are built only when <see cref="Population"/> finds demand for that level's class (D26).
    /// </summary>
    public sealed class Housing
    {
        public const int MaxLevel = ZoneMap.MaxLevel;
        /// <summary>PROVISIONAL: days a home stands before it can be rebuilt to a new zoned level.</summary>
        public const int DaysBeforeRebuild = 30;
        /// <summary>How often (days) homes are checked against their zone's level.</summary>
        public const int RebuildPeriod = 5;
        /// <summary>A home must touch a road or be this many tiles from one (chessboard) to grow.</summary>
        public const int RoadReach = 1;

        private readonly World _world;
        private readonly Pcg32 _rng;
        private readonly List<TileCoord> _candidates = new List<TileCoord>();
        private readonly List<BuildingType> _types = new List<BuildingType>();
        private readonly Dictionary<int, int> _failedRebuilds = new Dictionary<int, int>();

        /// <summary>After this many rebuilds that found no room (a 1×1 house hemmed in where its new level is 2×2), the home takes the level and keeps its model.</summary>
        public const int RebuildAttempts = 3;

        public Housing(World world)
        {
            _world = world ?? throw new ArgumentNullException(nameof(world));
            _rng = world.Random(RandomStreams.Housing);
        }

        /// <summary>Registers the rebuild check with the simulation's scheduler. New homes come from <see cref="Population"/> demand.</summary>
        public static void Register(Simulation sim)
        {
            if (sim.World.Housing == null) return;
            sim.Scheduler.Every(RebuildPeriod, RebuildPeriod - 1, "housing rebuild", w => w.Housing.Rebuild());
        }

        private BuildingRegistry Buildings => _world.Buildings;
        private ZoneMap Zones => _world.Zones;
        private RoadMap Roads => _world.Roads;
        private TerrainMap Map => _world.Terrain;

        /// <summary>Whether a tile is close enough to a road for a home to grow on it.</summary>
        public bool NearRoad(int x, int y)
        {
            for (int dy = -RoadReach; dy <= RoadReach; dy++)
                for (int dx = -RoadReach; dx <= RoadReach; dx++)
                    if (Roads.Has(x + dx, y + dy)) return true;
            return false;
        }

        // ---- Growth ----

        /// <summary>
        /// Builds one home of housing level <paramref name="level"/> (houses or apartments) on empty land zoned
        /// for that level by a road, next to existing homes where it can. Returns false if there is no room.
        /// </summary>
        public bool GrowOne(int level)
        {
            if (Zones.ZonedCount == 0 || Roads.Count == 0) return false;
            _candidates.Clear();
            // Only chunks with housing zones are scanned (D29: a 512×512 map), in the same row order as a full scan.
            Zones.ForEachZoned(ZoneKind.LowDensityHousing, ZoneKind.DenseHousing, (x, y) =>
            {
                if (Zones.LevelAt(x, y) == level && Buildings.At(x, y) == null && !Roads.Has(x, y) && NearRoad(x, y) && !_world.Control.EnemyHeld(x, y))
                    _candidates.Add(new TileCoord(x, y));
            });
            if (_candidates.Count == 0) return false;

            // Try a few random spots, preferring the one with the most homes around it, so streets fill in.
            for (int attempt = 0; attempt < 4; attempt++)
            {
                TileCoord best = default;
                int bestScore = -1;
                for (int k = 0; k < 8; k++)
                {
                    var c = _candidates[_rng.NextInt(_candidates.Count)];
                    int score = HomesAround(c.X, c.Y, 1);
                    if (score > bestScore) { best = c; bestScore = score; }
                }
                if (TryBuildAt(best)) return true;
            }
            return false;
        }

        private bool TryBuildAt(TileCoord tile)
        {
            var zone = Zones.At(tile.X, tile.Y);
            int level = Zones.LevelAt(tile.X, tile.Y);
            int modelLevel = ModelsFor(zone.Density(), level);
            if (_types.Count == 0) return false;
            _types.Sort((a, b) => a.Footprint != b.Footprint ? a.Footprint.CompareTo(b.Footprint) : string.CompareOrdinal(a.Id, b.Id));
            for (int f = _types[0].Footprint; f <= 3; f++)
            {
                int start = _rng.NextInt(_types.Count);
                for (int i = 0; i < _types.Count; i++)
                {
                    var type = _types[(start + i) % _types.Count];
                    if (type.Footprint != f) continue;
                    // Any placement of the footprint that covers the chosen tile.
                    for (int oy = tile.Y - f + 1; oy <= tile.Y; oy++)
                        for (int ox = tile.X - f + 1; ox <= tile.X; ox++)
                            if (AllZoned(ox, oy, f, zone, level) && Buildings.CanPlace(type, ox, oy).Accepted)
                            {
                                var home = Buildings.Add(type, ox, oy, _rng.NextInt(4));
                                home.Level = level;
                                return true;
                            }
                }
            }
            return false;
        }

        // ---- Rebuilds ----

        /// <summary>Rebuilds homes whose zone now asks for another level, a few at a time.</summary>
        public void Rebuild()
        {
            int today = _world.Date.Day;
            var homes = new List<Building>();
            foreach (var b in Buildings.All)
            {
                if (!b.Type.IsHousing || today - b.LevelSinceDay < DaysBeforeRebuild) continue;
                var zone = Zones.At(b.Origin.X, b.Origin.Y);
                if (zone.Density() != b.Type.Density) continue;            // unzoned or other kind: stays as it is
                if (Zones.LevelAt(b.Origin.X, b.Origin.Y) != b.Level) homes.Add(b);
            }
            foreach (var b in homes)
            {
                if (Buildings.Get(b.Id) == null) continue;                  // taken in by a neighbour this round
                if (_rng.NextInt(3) != 0) continue;                          // not every street at once
                TryRebuild(b, today);
            }
        }

        private bool TryRebuild(Building home, int today)
        {
            var zone = Zones.At(home.Origin.X, home.Origin.Y);
            int level = Zones.LevelAt(home.Origin.X, home.Origin.Y);
            ModelsFor(home.Type.Density, level);
            if (_types.Count == 0) return false;
            if (_types.Exists(t => t == home.Type))
            {
                // Already the right model (a level with no art of its own): only the level changes.
                home.Level = level;
                home.LevelSinceDay = today;
                return true;
            }
            _types.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            int start = _rng.NextInt(_types.Count);
            // Same footprint first (a rebuild in place), then the other sizes.
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < _types.Count; i++)
                {
                    var type = _types[(start + i) % _types.Count];
                    if ((pass == 0) != (type.Footprint == home.Footprint)) continue;
                    if (TryReplace(home, type, zone, level, today)) { _failedRebuilds.Remove(home.Id); return true; }
                }
            _failedRebuilds.TryGetValue(home.Id, out int fails);
            if (++fails < RebuildAttempts) { _failedRebuilds[home.Id] = fails; return false; }
            _failedRebuilds.Remove(home.Id);
            home.Level = level;
            home.LevelSinceDay = today;
            return true;
        }

        private bool TryReplace(Building home, BuildingType type, ZoneKind zone, int level, int today)
        {
            int f = type.Footprint;
            var density = home.Type.Density;
            // Every placement of the new footprint that covers the home's first tile.
            for (int oy = home.Origin.Y - f + 1; oy <= home.Origin.Y; oy++)
                for (int ox = home.Origin.X - f + 1; ox <= home.Origin.X; ox++)
                {
                    if (!AllZoned(ox, oy, f, zone, level)) continue;
                    // Homes of the same kind not yet at this level are taken in. Tiles they leave outside the
                    // new footprint stay zoned, so new homes grow there.
                    bool Absorbable(Building b) => b.Type.Density == density && (b == home || b.Level != level);
                    if (!Buildings.CanPlace(type, ox, oy, Absorbable).Accepted) continue;
                    var gone = new List<Building>();
                    for (int y = oy; y < oy + f; y++)
                        for (int x = ox; x < ox + f; x++)
                        {
                            var b = Buildings.At(x, y);
                            if (b != null && !gone.Contains(b)) gone.Add(b);
                        }
                    if (!gone.Contains(home)) gone.Add(home);
                    int rotation = home.Rotation, residents = 0;
                    foreach (var b in gone) { residents += b.Residents; Buildings.Remove(b); }
                    var built = Buildings.Add(type, ox, oy, rotation);
                    built.Level = level;
                    built.LevelSinceDay = today;
                    built.Residents = Math.Min(residents, Population.HomeCapacity(built));   // the rest look for other homes
                    return true;
                }
            return false;
        }

        // ---- Helpers ----

        /// <summary>
        /// Fills the type list with the models for <paramref name="level"/>, or for the highest level below it
        /// that has models. Returns the models' level (0 if none at all).
        /// </summary>
        private int ModelsFor(HousingDensity density, int level)
        {
            for (int l = level; l >= 1; l--)
            {
                _types.Clear();
                foreach (var t in _world.BuildingTypes.All)
                    if (t.Density == density && t.Level == l) _types.Add(t);
                if (_types.Count > 0) return l;
            }
            return 0;
        }

        private bool AllZoned(int x, int y, int f, ZoneKind zone, int level)
        {
            for (int ty = y; ty < y + f; ty++)
                for (int tx = x; tx < x + f; tx++)
                    if (Zones.At(tx, ty) != zone || Zones.LevelAt(tx, ty) != level) return false;
            return true;
        }

        private int HomesAround(int x, int y, int r)
        {
            var seen = new List<Building>();
            for (int ty = y - r; ty <= y + r; ty++)
                for (int tx = x - r; tx <= x + r; tx++)
                {
                    var b = Buildings.At(tx, ty);
                    if (b != null && b.Type.IsHousing && !seen.Contains(b)) seen.Add(b);
                }
            return seen.Count;
        }
    }
}
