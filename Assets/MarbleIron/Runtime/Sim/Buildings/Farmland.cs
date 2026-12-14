using System;
using System.Collections.Generic;
using MarbleIron.Core;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim.Buildings
{
    /// <summary>
    /// Farmland and quarry ground (D25). A farmhouse or a quarry with a road beside it works the 16×16 tiles
    /// round it; the player zones farmland or quarry ground inside that square. Fields grow on farmland a few
    /// a day and follow the year: ploughed, then growing, then ripe. Each field's model joins up with the
    /// fields beside it (the art has one piece per neighbour combination). Quarry ground is marked for now;
    /// stone output comes with the economy (1.7–1.8).
    /// D26 adds crops and pasture: each farmland tile grows the crop zoned on it (grapes and olives have their own
    /// vineyard and olive grove pieces, the other crops use the field pieces), and pasture zoned within 16×16 of a
    /// livestock farm with a road grows fenced pasture pieces that join up like fields. Harvests and herds are
    /// counted by <see cref="Food.FoodSupply"/>.
    /// </summary>
    public sealed class Farmland
    {
        /// <summary>Side of the square a farmhouse or quarry works, in tiles.</summary>
        public const int WorkArea = 16;
        /// <summary>PROVISIONAL: new fields a day across the whole map.</summary>
        public const int NewFieldsPerDay = 3;
        /// <summary>PROVISIONAL: new pasture pieces a day across the whole map.</summary>
        public const int NewPasturesPerDay = 3;

        public enum Stage { Ploughed = 0, Growing = 1, Ripe = 2 }
        private static readonly string[] StageNames = { "ploughed", "growing", "ripe" };

        private readonly World _world;
        private readonly Pcg32 _rng;
        private readonly List<TileCoord> _candidates = new List<TileCoord>();
        private Stage _shownStage;

        public Farmland(World world)
        {
            _world = world ?? throw new ArgumentNullException(nameof(world));
            _rng = world.Random(RandomStreams.Farming);
        }

        public static void Register(Simulation sim)
        {
            if (sim.World.Farmland == null) return;
            sim.Scheduler.Daily("fields", w => w.Farmland.Daily());
        }

        /// <summary>A crop piece that grows by itself on farmland: a field, vineyard or olive grove tile.</summary>
        public static bool IsField(BuildingType t) => t != null && (t.Id.StartsWith("agr_field_", StringComparison.Ordinal)
            || t.Id.StartsWith("agr_vineyard_", StringComparison.Ordinal) || t.Id.StartsWith("agr_olivegrove_", StringComparison.Ordinal));
        /// <summary>A fenced pasture piece that grows by itself on pasture.</summary>
        public static bool IsPasture(BuildingType t) => t != null && t.Id.StartsWith("agr_pasture_", StringComparison.Ordinal);
        /// <summary>Pieces that grow on zoned land by themselves (never placed, removed when the zone goes).</summary>
        public static bool IsGrown(BuildingType t) => IsField(t) || IsPasture(t);
        public static bool IsFarmhouse(BuildingType t) => t != null && t.Category == "agriculture" && t.Id.IndexOf("Farmhouse", StringComparison.Ordinal) >= 0;
        /// <summary>The livestock farm (D28): works the pasture in the 16×16 round it, like a farmhouse works farmland.</summary>
        public static bool IsLivestockFarm(BuildingType t) => t != null && t.Id.IndexOf("LivestockFarm", StringComparison.Ordinal) >= 0;
        public static bool IsQuarry(BuildingType t) => t != null && t.Id.IndexOf("Quarry", StringComparison.Ordinal) >= 0;

        /// <summary>The crop stage for a day: ploughed for the first third of the year, growing, then ripe. PROVISIONAL until 1.6 seasons.</summary>
        public static Stage StageOn(GameDate date) => (Stage)(date.Day % GameDate.DaysPerYear * 3 / GameDate.DaysPerYear);

        /// <summary>
        /// Which neighbours are fields, as the art numbers its pieces: 1 = −y, 2 = −x, 4 = +y, 8 = +x
        /// (Unity −Z, −X, +Z, +X). A set bit means the crop runs to that edge to meet the next field.
        /// </summary>
        public int FieldMask(int x, int y) =>
            (IsFieldAt(x, y - 1) ? 1 : 0) | (IsFieldAt(x - 1, y) ? 2 : 0) | (IsFieldAt(x, y + 1) ? 4 : 0) | (IsFieldAt(x + 1, y) ? 8 : 0);

        private bool IsFieldAt(int x, int y) => IsField(_world.Buildings.At(x, y)?.Type);

        public static string FieldId(Stage stage, int mask) => $"agr_field_{StageNames[(int)stage]}_{mask:00}";

        private static readonly string[] GroveStages = { "young", "growing", "ripe" };

        /// <summary>The piece for a crop: vineyard and olive grove tiles for grapes and olives (they don't join), fields for the rest.</summary>
        public static string FieldId(Food.Crop crop, Stage stage, int mask) =>
            crop == Food.Crop.Grapes ? "agr_vineyard_" + GroveStages[(int)stage]
            : crop == Food.Crop.Olives ? "agr_olivegrove_" + GroveStages[(int)stage]
            : FieldId(stage, mask);

        /// <summary>The crop zoned on a farmland tile; wheat where none was chosen.</summary>
        public Food.Crop CropAt(int x, int y)
        {
            var c = (Food.Crop)_world.Zones.ChoiceAt(x, y);
            return c == Food.Crop.None ? Food.Crop.Wheat : c;
        }

        /// <summary>The piece id a field on (x, y) should have today, falling back to the plain field when the crop has no model.</summary>
        private string FieldIdAt(int x, int y)
        {
            var stage = StageOn(_world.Date);
            int mask = FieldMask(x, y);
            string id = FieldId(CropAt(x, y), stage, mask);
            return _world.BuildingTypes.TryGet(id, out _) ? id : FieldId(stage, mask);
        }

        /// <summary>Which neighbours are pasture, with the same bits as <see cref="FieldMask"/>. A set bit means no fence on that edge.</summary>
        public int PastureMask(int x, int y) =>
            (IsPastureAt(x, y - 1) ? 1 : 0) | (IsPastureAt(x - 1, y) ? 2 : 0) | (IsPastureAt(x, y + 1) ? 4 : 0) | (IsPastureAt(x + 1, y) ? 8 : 0);

        private bool IsPastureAt(int x, int y) => IsPasture(_world.Buildings.At(x, y)?.Type);

        public static string PastureId(int mask) => $"agr_pasture_{mask:00}";

        // ---- Who works a tile ----

        /// <summary>Whether a farmhouse (farmland), quarry (quarry ground) or livestock farm (pasture) with a road works this tile.</summary>
        public bool Served(ZoneKind zone, int x, int y)
        {
            RefreshWorkplaces();
            foreach (var b in zone == ZoneKind.Farmland ? _farms : zone == ZoneKind.QuarryArea ? _quarries : zone == ZoneKind.Pasture ? _herds : _none)
                if (InWorkArea(b, x, y)) return true;
            return false;
        }

        // Farmhouses and quarries that have a road, refreshed when buildings or roads change.
        private readonly List<Building> _farms = new List<Building>(), _quarries = new List<Building>(), _herds = new List<Building>(), _none = new List<Building>();
        private int _buildingRev = -1, _roadRev = -1;

        private void RefreshWorkplaces()
        {
            if (_buildingRev == _world.Buildings.Revision && _roadRev == _world.Roads.Revision) return;
            _buildingRev = _world.Buildings.Revision;
            _roadRev = _world.Roads.Revision;
            _farms.Clear(); _quarries.Clear(); _herds.Clear();
            foreach (var b in _world.Buildings.All)
            {
                if (IsFarmhouse(b.Type) && HasRoad(b)) _farms.Add(b);
                else if (IsQuarry(b.Type) && HasRoad(b)) _quarries.Add(b);
                else if (IsLivestockFarm(b.Type) && HasRoad(b)) _herds.Add(b);
            }
        }

        /// <summary>The 16×16 square round a building: from 8 tiles before its centre to 7 after, on each axis.</summary>
        public static bool InWorkArea(Building b, int x, int y)
        {
            int x0 = b.Origin.X + b.Footprint / 2 - WorkArea / 2, y0 = b.Origin.Y + b.Footprint / 2 - WorkArea / 2;
            return x >= x0 && y >= y0 && x < x0 + WorkArea && y < y0 + WorkArea;
        }

        /// <summary>A road on a tile touching the building's footprint (sides or corners).</summary>
        public bool HasRoad(Building b)
        {
            int f = b.Footprint;
            for (int y = b.Origin.Y - 1; y <= b.Origin.Y + f; y++)
                for (int x = b.Origin.X - 1; x <= b.Origin.X + f; x++)
                    if (_world.Roads.Has(x, y)) return true;
            return false;
        }

        // ---- Daily work ----

        public void Daily()
        {
            var stage = StageOn(_world.Date);
            if (stage != _shownStage)
            {
                _shownStage = stage;
                var fields = new List<Building>();
                foreach (var b in _world.Buildings.All) if (IsField(b.Type)) fields.Add(b);
                foreach (var f in fields) Retype(f);
            }
            Grow(ZoneKind.Farmland, NewFieldsPerDay);
            Grow(ZoneKind.Pasture, NewPasturesPerDay);
        }

        private void Grow(ZoneKind zone, int perDay)
        {
            var zones = _world.Zones;
            var map = _world.Terrain;
            bool fields = zone == ZoneKind.Farmland;
            for (int n = 0; n < perDay; n++)
            {
                _candidates.Clear();
                for (int y = 0; y < map.Height; y++)
                    for (int x = 0; x < map.Width; x++)
                        if (zones.At(x, y) == zone && _world.Buildings.At(x, y) == null && !_world.Roads.Has(x, y))
                            _candidates.Add(new TileCoord(x, y));
                if (_candidates.Count == 0) return;
                // Prefer tiles beside existing pieces, so fields and pasture spread out from the farm in one piece.
                TileCoord best = default;
                int bestScore = -1;
                for (int k = 0; k < 8; k++)
                {
                    var c = _candidates[_rng.NextInt(_candidates.Count)];
                    int score = CountBits(fields ? FieldMask(c.X, c.Y) : PastureMask(c.X, c.Y));
                    if (score > bestScore && Served(zone, c.X, c.Y)) { best = c; bestScore = score; }
                }
                if (bestScore < 0) return;
                string id = fields ? FieldIdAt(best.X, best.Y) : PastureId(PastureMask(best.X, best.Y));
                if (!_world.BuildingTypes.TryGet(id, out var type)) return;
                if (!_world.Buildings.CanPlace(type, best.X, best.Y).Accepted) return;
                _world.Buildings.Add(type, best.X, best.Y, 0);
                RetypeNeighbours(best.X, best.Y);
            }
        }

        /// <summary>Removes a field or pasture piece and rejoins its neighbours.</summary>
        internal void RemoveField(Building field)
        {
            _world.Buildings.Remove(field);
            RetypeNeighbours(field.Origin.X, field.Origin.Y);
        }

        /// <summary>After the crop zoned on a tile changes: swap its field for the new crop's piece now.</summary>
        internal void RetypeAt(int x, int y)
        {
            var b = _world.Buildings.At(x, y);
            if (b != null && IsField(b.Type)) { Retype(b); RetypeNeighbours(x, y); }
        }

        private void RetypeNeighbours(int x, int y)
        {
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                var b = _world.Buildings.At(x + dx, y + dy);
                if (b != null && IsGrown(b.Type)) Retype(b);
            }
        }

        /// <summary>Swaps a field's model for the one matching its crop, today's stage and its neighbours (a pasture's, its neighbours).</summary>
        private void Retype(Building field)
        {
            string id = IsPasture(field.Type) ? PastureId(PastureMask(field.Origin.X, field.Origin.Y)) : FieldIdAt(field.Origin.X, field.Origin.Y);
            if (field.Type.Id == id || !_world.BuildingTypes.TryGet(id, out var type)) return;
            _world.Buildings.Remove(field);
            _world.Buildings.Add(type, field.Origin.X, field.Origin.Y, 0);
        }

        private static int CountBits(int v) { int n = 0; while (v != 0) { n += v & 1; v >>= 1; } return n; }
    }
}
