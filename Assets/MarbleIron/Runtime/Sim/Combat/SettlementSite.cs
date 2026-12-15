using System;
using System.Collections.Generic;
using MarbleIron.Core;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Geography;
using MarbleIron.Sim.Military;
using MarbleIron.Sim.Tech;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim.Combat
{
    /// <summary>
    /// The street plan of another settlement, made up when an expedition reaches it (D39). Other settlements are
    /// summaries on the world map (size, kind, place), so the town is generated: local terrain from its own seed
    /// with the biome of its world-map cell, a forum in the middle, a grid of streets and houses sized to its
    /// people, granaries and warehouses by the forum, a palisade round a town and a stone wall with towers round a
    /// city, with gates where the main streets go out. Same world seed and settlement, same town. It lives only
    /// for the battle. Every number is PROVISIONAL.
    /// </summary>
    public static class SettlementSite
    {
        public const string ForumId = "civ_3x3_Forum", GranaryId = "ind_2x2_Granary", WarehouseId = "ind_2x2_Warehouse";
        private static readonly string[] HouseIds =
        {
            "res_1x1_L1_C_LeanTo", "res_1x1_L1_D_Narrow", "res_1x1_L2_C_Covered", "res_1x1_L2_D_TwoStory",
            "res_2x2_L2_A_Artisan", "res_2x2_L3_A_Compact", "res_2x2_L3_B_LCourt", "res_2x2_L4_B_LCourt",
        };
        /// <summary>People to a house on the generated plan, and the most houses drawn (phones).</summary>
        public const int PeoplePerHouse = 10, MaxHouses = 220;
        /// <summary>Side of a generated town's map: room for the town and its approaches, small enough for phones.</summary>
        public const int SiteSize = 128;

        public static ulong SeedOf(World home, MapSettlement target) => StableHash.Combine(home.Seed, 0x5E7_0000UL + (ulong)target.Id);

        public static World Build(World home, MapSettlement target)
        {
            ulong seed = SeedOf(home, target);
            var climate = home.Map != null ? LocalClimate.At(home.Map, target.Cell.X, target.Cell.Y) : null;
            var terrain = TerrainGenerator.Generate(seed, new TerrainSettings { Size = SiteSize }, climate);
            var site = new World(seed, terrain);
            var types = site.BuildingTypes;
            types.Register(new BuildingType(ForumId, 3, "civic"));
            types.Register(new BuildingType(GranaryId, 2, "industry"));
            types.Register(new BuildingType(WarehouseId, 2, "industry"));
            foreach (var id in HouseIds) types.Register(new BuildingType(id, id[4] - '0', "residential"));

            // What the defenders know: towns have earthworks, cities stone walls and boiling oil.
            if (target.Kind != SettlementKind.Village) site.Research.Grant(TechId.Earthworks);
            if (target.Kind == SettlementKind.City)
            {
                site.Research.Grant(TechId.StoneFortification);
                site.Research.Grant(TechId.WatchTowers);
                site.Research.Grant(TechId.BoilingOil);
            }

            var rng = new Pcg32(seed, RandomStreams.Combat);
            var c = FindCentre(site, terrain.StartSite);
            int houses = Math.Min(MaxHouses, Math.Max(6, target.Size / PeoplePerHouse));
            int radius = Math.Max(6, Math.Min(26, 4 + Isqrt(houses * 3)));
            var b = site.Buildings;

            // Forum in the middle; streets out from it every 6 tiles.
            Place(site, ForumId, c.X - 1, c.Y - 1);
            terrain.StartSite = c;   // the camera frames the forum
            for (int d = -radius; d <= radius; d++)
                for (int k = -radius; k <= radius; k += 6)
                {
                    Road(site, c.X + d, c.Y + 2 + k);
                    Road(site, c.X + 2 + k, c.Y + d);
                }
            // Main streets reach the edge of the town and beyond the wall.
            for (int d = -radius - 6; d <= radius + 6; d++) { Road(site, c.X + d, c.Y + 2); Road(site, c.X + 2, c.Y + d); }

            // Stores by the forum.
            PlaceNear(site, GranaryId, c, 3, rng);
            PlaceNear(site, WarehouseId, c, 4, rng);
            if (target.Size >= 1000) PlaceNear(site, GranaryId, c, 5, rng);

            // Houses along the streets, inside out.
            int placed = 0;
            for (int r = 2; r <= radius && placed < houses; r++)
                for (int y = c.Y - r; y <= c.Y + r && placed < houses; y++)
                    for (int x = c.X - r; x <= c.X + r && placed < houses; x++)
                    {
                        if (Math.Max(Math.Abs(x - c.X), Math.Abs(y - c.Y)) != r) continue;
                        if (!NextToRoad(site, x, y)) continue;
                        bool big = r < radius / 2 && rng.NextInt(3) > 0;
                        string id = HouseIds[big ? 4 + rng.NextInt(4) : rng.NextInt(4)];
                        if (Place(site, id, x, y) || (big && Place(site, HouseIds[rng.NextInt(4)], x, y))) placed++;
                    }

            // Walls round towns and cities, a few tiles outside the houses.
            if (target.Kind != SettlementKind.Village)
            {
                bool stone = target.Kind == SettlementKind.City;
                int w = radius + 2;
                var wall = stone ? WallKind.StoneWall : WallKind.Palisade;
                for (int d = -w; d <= w; d++)
                {
                    Wall(site, c.X + d, c.Y - w, wall); Wall(site, c.X + d, c.Y + w, wall);
                    Wall(site, c.X - w, c.Y + d, wall); Wall(site, c.X + w, c.Y + d, wall);
                }
                var gate = stone ? WallKind.StoneGate : WallKind.TimberGate;
                Wall(site, c.X + 2, c.Y - w, gate, force: true); Wall(site, c.X + 2, c.Y + w, gate, force: true);
                Wall(site, c.X - w, c.Y + 2, gate, force: true); Wall(site, c.X + w, c.Y + 2, gate, force: true);
                var tower = stone ? WallKind.StoneTower : WallKind.TimberTower;
                Wall(site, c.X - w, c.Y - w, tower, force: true); Wall(site, c.X + w, c.Y - w, tower, force: true);
                Wall(site, c.X - w, c.Y + w, tower, force: true); Wall(site, c.X + w, c.Y + w, tower, force: true);
            }
            site.Roads.Bump();
            site.Walls.Bump();
            return site;
        }

        /// <summary>
        /// What there is to carry off, from the town's size (D39, PROVISIONAL): about a year's food, building wood and
        /// stone, some metal and a little gold. A town plundered within the year has had little time to refill.
        /// </summary>
        public static List<(ResourceKind Kind, int Units)> Stores(MapSettlement target, int today, int plunderedDay)
        {
            int s = target.Size;
            int fill = plunderedDay < 0 ? 100 : Math.Min(100, Math.Max(0, (today - plunderedDay) * 100 / 360));
            int F(int n) => n * fill / 100;
            return new List<(ResourceKind, int)>
            {
                (ResourceKind.GoldMetal, F(s / 40)),
                (ResourceKind.IronMetal, F(s / 25)),
                (ResourceKind.CopperMetal, F(s / 30)),
                (ResourceKind.Wheat, F(s * 6 / 10)),
                (ResourceKind.Barley, F(s * 3 / 10)),
                (ResourceKind.Olives, F(s / 10)),
                (ResourceKind.Planks, F(s / 6)),
                (ResourceKind.Lumber, F(s / 5)),
                (ResourceKind.Stone, F(s / 8)),
                (ResourceKind.Marble, F(target.Kind == SettlementKind.City ? s / 30 : 0)),
            };
        }

        /// <summary>Men holding the tutorial's practice town (D46). PROVISIONAL.</summary>
        public const int PracticeDefenders = 6;

        /// <summary>The garrison a settlement of this size and kind turns out (one in six), and its armed citizens (one in ten).</summary>

        public static List<GroupSpec> Defenders(MapSettlement target)
        {
            var pattern = new List<UnitKind> { UnitKind.Militia, UnitKind.Slingers };
            if (target.Kind != SettlementKind.Village) { pattern.Add(UnitKind.Spearmen); pattern.Add(UnitKind.Archers); }
            if (target.Kind == SettlementKind.City) pattern.Add(UnitKind.HeavyInfantry);
            var list = new List<GroupSpec>();
            // The tutorial's practice town (D46): a few watchmen and no townsmen, so a first militia can take it.
            if (target.Practice)
            {
                list.Add(new GroupSpec($"{target.Name} watch", UnitKind.Militia, PracticeDefenders, Battle.CitizenMorale, 0));
                return list;
            }
            int men = Math.Min(900, Math.Max(20, target.Size / 6)), i = 0;
            men += men * target.Fortification * 10 / 100;   // walls raised on a governor's orders hold more men (D52)
            while (men >= 10)
            {
                var kind = pattern[i % pattern.Count];
                int size = Math.Min(men, UnitTypes.Get(kind).Size);
                list.Add(new GroupSpec($"{target.Name} {UnitTypes.Get(kind).Name.ToLowerInvariant()} {i / pattern.Count + 1}", kind, size, Battle.GarrisonMorale, 15));
                men -= size;
                i++;
            }
            int citizens = Math.Min(480, target.Size / 10), n = 1;
            while (citizens >= 10)
            {
                int s = Math.Min(Battle.CitizenGroup, citizens);
                list.Add(new GroupSpec($"Townsmen {n++}", UnitKind.Militia, s, Battle.CitizenMorale, 0));
                citizens -= s;
            }
            return list;
        }

        // ---- Helpers ----

        private static bool Place(World site, string id, int x, int y)
        {
            if (!site.BuildingTypes.TryGet(id, out var type)) return false;
            if (!site.Buildings.CanPlace(type, x, y).Accepted) return false;
            site.Buildings.Add(type, x, y, 0);
            return true;
        }

        /// <summary>The nearest spot to <paramref name="start"/> where the forum fits, preferring room round it.</summary>
        private static TileCoord FindCentre(World site, TileCoord start)
        {
            site.BuildingTypes.TryGet(ForumId, out var forum);
            for (int r = 0; r < SiteSize / 2; r++)
                for (int y = start.Y - r; y <= start.Y + r; y++)
                    for (int x = start.X - r; x <= start.X + r; x++)
                    {
                        if (Math.Max(Math.Abs(x - start.X), Math.Abs(y - start.Y)) != r) continue;
                        if (site.Buildings.CanPlace(forum, x - 1, y - 1).Accepted) return new TileCoord(x, y);
                    }
            return start;
        }

        private static void PlaceNear(World site, string id, TileCoord c, int start, Pcg32 rng)
        {
            for (int r = start; r < start + 8; r++)
                for (int tries = 0; tries < 8; tries++)
                {
                    int x = c.X + rng.NextInt(2 * r + 1) - r, y = c.Y + rng.NextInt(2 * r + 1) - r;
                    if (Place(site, id, x, y)) return;
                }
        }

        private static void Road(World site, int x, int y)
        {
            var map = site.Terrain;
            if (!map.InBounds(x, y) || !TerrainMovement.IsPassable(map, x, y)) return;
            if (site.Buildings.At(x, y) != null) return;
            site.Roads.Set(x, y, true);
        }

        private static void Wall(World site, int x, int y, WallKind kind, bool force = false)
        {
            var map = site.Terrain;
            if (!map.InBounds(x, y) || !TerrainMovement.IsPassable(map, x, y)) return;
            if (site.Buildings.At(x, y) != null) return;
            bool road = site.Roads.Has(x, y);
            if (WallMap.IsGate(kind) && !road) kind = kind == WallKind.StoneGate ? WallKind.StoneWall : WallKind.Palisade;
            if (!WallMap.IsGate(kind) && road && !force) kind = kind == WallKind.StoneWall ? WallKind.StoneGate : WallKind.TimberGate;   // a street through the wall gets a gate
            if (!WallMap.IsGate(kind)) site.Roads.Set(x, y, false);
            site.Walls.Set(x, y, kind);
        }

        private static bool NextToRoad(World site, int x, int y)
        {
            var r = site.Roads;
            return r.Has(x + 1, y) || r.Has(x - 1, y) || r.Has(x, y + 1) || r.Has(x, y - 1);
        }

        private static int Isqrt(int n)
        {
            int r = 0;
            while ((r + 1) * (r + 1) <= n) r++;
            return r;
        }
    }
}
