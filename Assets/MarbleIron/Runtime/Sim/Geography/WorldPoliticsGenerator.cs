using System;
using System.Collections.Generic;
using MarbleIron.Core;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim.Geography
{
    /// <summary>
    /// Fills a world map with settlements and realms at the start (D35): a city at every region's seat, towns and
    /// villages around them, a dozen or so great cities ruling realms of tributary cities, and cities ruling the
    /// towns and villages of their region. Some places stay free. The player's settlement starts as a free village
    /// in a free region. Its own stream (<see cref="RandomStreams.WorldPolitics"/>), version and pinned hash.
    /// </summary>
    public static class WorldPoliticsGenerator
    {
        public const int Version = 1;

        public static WorldPolitics Generate(ulong seed, WorldMap map)
        {
            var p = new WorldPolitics(map, seed);
            var rng = new Pcg32(seed, RandomStreams.WorldPolitics);
            int w = map.Width, h = map.Height;
            var regionCity = new int[map.Regions.Count + 1];

            // 1. A city at each region's seat; the player's village at theirs.
            foreach (var r in map.Regions)
            {
                var s = new MapSettlement
                {
                    Id = p.List.Count, Name = r.CityName, Cell = r.Seat, RegionId = r.Id,
                    Kind = r.IsPlayer ? SettlementKind.Village : SettlementKind.City,
                    Size = r.IsPlayer ? 0 : 1500 + map.Fertility(r.Seat.X, r.Seat.Y) * 40 + (r.Coastal ? 1200 : 0) + (r.HasRiver ? 800 : 0) + rng.NextInt(2500),
                    IsPlayerHome = r.IsPlayer,
                };
                if (r.IsPlayer) p.PlayerHomeId = s.Id;
                p.UsedNames.Add(s.Name);
                p.UsedNames.Add(r.Name);
                p.List.Add(s);
                regionCity[r.Id] = s.Id;
            }

            // 2. Towns and villages on good land in every region, spaced apart.
            var byRegion = new List<int>[map.Regions.Count + 1];
            for (int i = 0; i < byRegion.Length; i++) byRegion[i] = new List<int>();
            for (int y = 1; y < h - 1; y++)
                for (int x = 1; x < w - 1; x++)
                {
                    int reg = map.RegionId(x, y);
                    if (reg == 0) continue;
                    var t = map.Terrain(x, y);
                    if (t == MapTerrain.Mountains || (t == MapTerrain.Desert && !map.IsRiver(x, y))) continue;
                    if (map.Fertility(x, y) < 25 && !map.IsCoast(x, y)) continue;
                    byRegion[reg].Add(y * w + x);
                }
            foreach (var r in map.Regions)
            {
                var cells = byRegion[r.Id];
                // Best places first: fertile, by rivers and the sea, with some chance.
                var keyed = new List<(int key, int cell)>();
                foreach (int k in cells)
                {
                    int x = k % w, y = k / w;
                    int key = map.Fertility(x, y) + (map.IsRiver(x, y) ? 25 : 0) + (map.IsCoast(x, y) ? 20 : 0) + rng.NextInt(40);
                    keyed.Add((-key, k));
                }
                keyed.Sort((a, b) => a.key != b.key ? a.key.CompareTo(b.key) : a.cell.CompareTo(b.cell));
                int want = Math.Min(5, Math.Max(1, r.Cells / 70));
                int placed = 0;
                foreach (var (key, k) in keyed)
                {
                    if (placed >= want) break;
                    int x = k % w, y = k / w;
                    if (p.Nearest(x, y, 5) != null) continue;
                    bool town = -key >= 95 && rng.NextInt(100) < 45;
                    var s = new MapSettlement
                    {
                        Id = p.List.Count, Name = PlaceNames.NewCity(rng, p.UsedNames), Cell = new TileCoord(x, y), RegionId = r.Id,
                        Kind = town ? SettlementKind.Town : SettlementKind.Village,
                        Size = town ? 700 + rng.NextInt(1800) : 120 + rng.NextInt(500),
                    };
                    p.List.Add(s);
                    placed++;
                }
            }

            // 3. Great powers: the biggest cities, spread out, away from the player.
            var home = p.List[p.PlayerHomeId];
            var cities = new List<MapSettlement>();
            foreach (var s in p.List) if (s.Kind == SettlementKind.City) cities.Add(s);
            cities.Sort((a, b) => a.Size != b.Size ? b.Size.CompareTo(a.Size) : a.Id.CompareTo(b.Id));
            var powers = new List<MapSettlement>();
            int wantPowers = 10 + rng.NextInt(5);
            foreach (var c in cities)
            {
                if (powers.Count >= wantPowers) break;
                if (WorldPolitics.Distance2(home, c.Cell.X, c.Cell.Y) < 22 * 22) continue;
                bool far = true;
                foreach (var q in powers) if (WorldPolitics.Distance2(q, c.Cell.X, c.Cell.Y) < 30 * 30) { far = false; break; }
                if (far) { powers.Add(c); c.Size += 4000 + rng.NextInt(6000); }
            }

            // 4. Other cities mostly owe tribute to the nearest power within reach; some stay free.
            foreach (var c in cities)
            {
                if (powers.Contains(c)) continue;
                MapSettlement best = null; int bestD = 45 * 45;
                foreach (var q in powers)
                {
                    int d = WorldPolitics.Distance2(q, c.Cell.X, c.Cell.Y);
                    if (d < bestD) { bestD = d; best = q; }
                }
                if (best != null && rng.NextInt(100) < 70) c.OverlordId = best.Id;
            }

            // 5. Towns and villages mostly owe tribute to their region's city; the player's region is free land.
            foreach (var s in p.List)
            {
                if (s.Kind == SettlementKind.City || s.IsPlayerHome) continue;
                var city = p.List[regionCity[s.RegionId]];
                if (city.IsPlayerHome) continue;
                if (rng.NextInt(100) < 85) s.OverlordId = city.Id;
            }
            // 6. What drives each place's rulers (D51): from the seed and the id, no draws from the stream above.
            foreach (var s in p.List) p.AssignPersonality(s);
            p.Touch();
            return p;
        }
    }
}
