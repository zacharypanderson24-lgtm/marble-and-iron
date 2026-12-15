using System;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim.Food
{
    /// <summary>
    /// The food buildings that aren't farms (D28): the fishing hut on a shore, the hunting lodge and the
    /// gatherer's hut. Each works only with a road touching it, like farms, and gives a monthly amount set by
    /// the land round it. PROVISIONAL: radii and rates are first guesses.
    /// </summary>
    public static class FoodBuildings
    {
        public const int FishingReach = 5, HuntingReach = 8, GatheringReach = 5;
        public const int MaxFishPerMonth = 30, MaxGamePerMonth = 25, MaxBerriesPerMonth = 20;

        public static bool IsFishingHut(BuildingType t) => t != null && t.Id.IndexOf("FishingHut", StringComparison.Ordinal) >= 0;
        public static bool IsHuntingLodge(BuildingType t) => t != null && t.Id.IndexOf("HuntingLodge", StringComparison.Ordinal) >= 0;
        public static bool IsGathererHut(BuildingType t) => t != null && t.Id.IndexOf("GathererHut", StringComparison.Ordinal) >= 0;

        /// <summary>What the building gathers each month, or None for buildings that aren't food sources.</summary>
        public static ResourceKind Gathers(BuildingType t) =>
            IsFishingHut(t) ? ResourceKind.Fish : IsHuntingLodge(t) ? ResourceKind.Game : IsGathererHut(t) ? ResourceKind.Berries : ResourceKind.None;

        /// <summary>Units a fishing hut, hunting lodge or gatherer's hut brings in a month where it stands (0 without a road).</summary>
        public static int MonthlyCatch(World world, Building b)
        {
            var kind = Gathers(b.Type);
            if (kind == ResourceKind.None || !world.Usable(b)) return 0;   // D50: nothing comes in from lost ground
            var map = world.Terrain;
            int cx = b.Origin.X + b.Footprint / 2, cy = b.Origin.Y + b.Footprint / 2;
            int reach = kind == ResourceKind.Fish ? FishingReach : kind == ResourceKind.Game ? HuntingReach : GatheringReach;
            int water = 0, trees = 0, fertility = 0, land = 0;
            for (int y = cy - reach; y <= cy + reach; y++)
                for (int x = cx - reach; x <= cx + reach; x++)
                {
                    if (!map.InBounds(x, y)) continue;
                    if (map.IsWater(x, y)) { water++; continue; }
                    trees += map.Trees(x, y);
                    fertility += map.Fertility(x, y);
                    land++;
                }
            int full = kind switch
            {
                ResourceKind.Fish => Math.Min(MaxFishPerMonth, water / 2),
                ResourceKind.Game => Math.Min(MaxGamePerMonth, trees / 10),
                _ => Math.Min(MaxBerriesPerMonth, trees / 8 + (land == 0 ? 0 : fertility / land / 10)),
            };
            return world.Jobs != null ? world.Jobs.Scale(b, full) : full;   // as many hands, as much catch (D53)
        }
    }

    /// <summary>
    /// Shore buildings (D28): a fishing hut stands with its back half on land and its front half (the jetty)
    /// over water. The model's open side faces +Z at rotation 0; the simulation turns it to face the water
    /// whatever rotation the player chose, so it can only be placed where one side is all water.
    /// </summary>
    public static class Shore
    {
        public static bool IsShoreBuilding(BuildingType t) => FoodBuildings.IsFishingHut(t) || NeedsSea(t);

        /// <summary>Harbours and shipyards (D41) stand on the sea, not on a river.</summary>
        public static bool NeedsSea(BuildingType t) => t != null && (t.Id == Trade.TradeSystem.HarbourId || t.Id == Trade.TradeSystem.ShipyardId);

        /// <summary>Whether tile (tx, ty) of the footprint at (x, y) is in the water half for <paramref name="rotation"/>.</summary>
        public static bool InWaterHalf(int x, int y, int f, int rotation, int tx, int ty)
        {
            int h = f / 2;
            switch (rotation)
            {
                case 0: return ty >= y + f - h;   // +Z
                case 1: return tx >= x + f - h;   // +X
                case 2: return ty < y + h;        // −Z
                default: return tx < x + h;       // −X
            }
        }

        /// <summary>The first rotation (0–3) whose water half is all water and land half all dry land; false if none.</summary>
        public static bool TryFacing(TerrainMap map, int x, int y, int f, out int rotation) => TryFacing(map, x, y, f, false, out rotation);

        /// <summary>As above; with <paramref name="sea"/> the water half must be open sea.</summary>
        public static bool TryFacing(TerrainMap map, int x, int y, int f, bool sea, out int rotation)
        {
            for (rotation = 0; rotation < 4; rotation++)
            {
                bool ok = true;
                for (int ty = y; ty < y + f && ok; ty++)
                    for (int tx = x; tx < x + f && ok; tx++)
                    {
                        bool wet = sea ? map.Water(tx, ty) == WaterKind.Sea : map.IsWater(tx, ty);
                        if (sea && !wet && map.IsWater(tx, ty)) { ok = false; break; }
                        ok = InWaterHalf(x, y, f, rotation, tx, ty) ? wet : !wet && !map.IsMountain(tx, ty);
                    }
                if (ok) return true;
            }
            rotation = 0;
            return false;
        }

        /// <summary>Placement check for shore buildings, used by <see cref="BuildingRegistry.CanPlace(BuildingType,int,int)"/>.</summary>
        public static CommandResult CanPlace(TerrainMap map, BuildingRegistry buildings, RoadMap roads, BuildingType type, int x, int y)
        {
            int f = type.Footprint;
            if (!map.InBounds(x, y) || !map.InBounds(x + f - 1, y + f - 1)) return CommandResult.Reject("Off the map");
            for (int ty = y; ty < y + f; ty++)
                for (int tx = x; tx < x + f; tx++)
                {
                    if (roads != null && roads.Has(tx, ty)) return CommandResult.Reject("A road is in the way");
                    if (buildings.At(tx, ty) != null) return CommandResult.Reject("Something is already built here");
                }
            bool sea = NeedsSea(type);
            if (!TryFacing(map, x, y, f, sea, out int rotation))
                return CommandResult.Reject(sea ? "Harbours and shipyards go on the sea shore: half on land, half over the sea" : "A fishing hut goes on the shore: half on land, half over water");
            if (LandSpread(map, x, y, f, rotation) > BuildingRegistry.MaxSlope) return CommandResult.Reject("The ground is too steep");
            return CommandResult.Ok;
        }

        /// <summary>The lowest inland corner of the land half: the height the building stands at.</summary>
        public static int LandBase(TerrainMap map, int x, int y, int f, int rotation)
        {
            Corners(map, x, y, f, rotation, out int lo, out _);
            return lo;
        }

        private static int LandSpread(TerrainMap map, int x, int y, int f, int rotation)
        {
            Corners(map, x, y, f, rotation, out int lo, out int hi);
            return hi - lo;
        }

        private static void Corners(TerrainMap map, int x, int y, int f, int rotation, out int lo, out int hi)
        {
            lo = int.MaxValue; hi = int.MinValue;
            for (int ty = y; ty < y + f; ty++)
                for (int tx = x; tx < x + f; tx++)
                {
                    if (InWaterHalf(x, y, f, rotation, tx, ty)) continue;
                    for (int b = ty; b <= ty + 1; b++)
                        for (int a = tx; a <= tx + 1; a++)
                        {
                            // Corners on the bank (touching water) slope down to the water by design; they don't count.
                            if (TouchesWater(map, a, b)) continue;
                            int h = map.VertexHeight(a, b);
                            if (h < lo) lo = h;
                            if (h > hi) hi = h;
                        }
                }
            if (lo == int.MaxValue) lo = hi = map.VertexHeight(x, y);
        }

        private static bool TouchesWater(TerrainMap map, int a, int b)
        {
            for (int ty = b - 1; ty <= b; ty++)
                for (int tx = a - 1; tx <= a; tx++)
                    if (map.InBounds(tx, ty) && map.IsWater(tx, ty)) return true;
            return false;
        }
    }
}
