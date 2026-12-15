using System;
using System.Collections.Generic;
using MarbleIron.Core;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Military;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim.Combat
{
    /// <summary>Battles of a siege (D45): the besiegers' assaults and your sallies, and who holds what afterwards.</summary>
    public sealed partial class Battle
    {
        /// <summary>Picks the besiegers' camp (their way in) and their army, a half again bigger than a raid, with a siege train for the walls.</summary>
        internal static Battle CreateSiegeProbe(World world, out List<GroupSpec> force, int men = 0)
        {
            var heart = FindHeart(world);
            var b = new Battle(world, BattleKind.Siege, Side.Defenders, heart);
            int people = world.Army?.People ?? 0;
            var rng = new Pcg32(StableHash.Combine(world.Seed, (ulong)world.Date.Day ^ 0x51E6E), RandomStreams.Combat);
            b.ChooseEntry(Edge.North, rng);
            var raid = RaidForce(world, people * 3 / 2, b, men);
            force = new List<GroupSpec>();
            int n = 1;
            foreach (var g in raid)
                force.Add(new GroupSpec($"Besiegers {n++}", g.Kind, g.Strength, g.Morale, g.Experience, 0, g.HasEngine ? g.Engine : (SiegeEngine?)null));
            return b;
        }

        /// <summary>The besiegers storm the town from their camp: fought like a raid (D37), with their surviving men.</summary>
        internal static Battle CreateSiegeAssault(World world, Siege siege)
        {
            var heart = FindHeart(world);
            var b = new Battle(world, BattleKind.Siege, Side.Defenders, heart) { TargetName = siege.EnemyName };
            if (b.InField(siege.Camp.X, siege.Camp.Y) && b.IsOpenTile(siege.Camp)) b.AttackerEntry = siege.Camp;
            else b.ChooseEntry(Edge.North, null);
            b.Deploy(Side.Attackers, siege.Force, b.AttackerEntry);
            b.DeployDefenders(HomeDefenders(world));
            return b;
        }

        /// <summary>Your formations march out from the heart of the town against the besiegers, who guard their camp. Taking the camp breaks the siege.</summary>
        internal static Battle CreateSally(World world, Siege siege)
        {
            var town = FindHeart(world);
            var b = new Battle(world, BattleKind.Sally, Side.Attackers, NearestOpen(world, siege.Camp)) { TargetName = siege.EnemyName };
            b.AttackerEntry = town;
            b.Deploy(Side.Attackers, AssaultForce(world), town);
            foreach (var spec in siege.Force)
            {
                var g = b.Add(Side.Defenders, spec, b.Heart);
                if (g == null) continue;
                g.Post = g.Tile;
                b.SetOrder(g, OrderKind.Defend, g.Tile);
            }
            return b;
        }

        private bool IsOpenTile(TileCoord t)
        {
            int i = Local(t);
            return !_building[i] && !WallMap.IsBarrier(_wall[i]) && TerrainMovement.IsPassable(_map, t.X, t.Y);
        }

        private static TileCoord NearestOpen(World world, TileCoord c)
        {
            var map = world.Terrain;
            for (int r = 0; r < 20; r++)
                for (int y = c.Y - r; y <= c.Y + r; y++)
                    for (int x = c.X - r; x <= c.X + r; x++)
                    {
                        if (Math.Max(Math.Abs(x - c.X), Math.Abs(y - c.Y)) != r) continue;
                        if (!TerrainMovement.IsPassable(map, x, y)) continue;
                        if (world.Buildings?.At(x, y) != null || (world.Walls != null && world.Walls.Has(x, y))) continue;
                        return new TileCoord(x, y);
                    }
            return c;
        }

        /// <summary>
        /// After a siege battle, each tile of the field goes to the side whose surviving men can reach it sooner
        /// (walking, round walls that still stand); tiles neither side can reach keep their holder. Ground outside
        /// the field (round the camp) stays as it was.
        /// </summary>
        internal void RedrawControl(ControlMap control, Side enemySide)
        {
            var enemy = new List<int>();
            var mine = new List<int>();
            foreach (var g in _groups)
            {
                if (!g.Active) continue;
                (g.Side == enemySide ? enemy : mine).Add(Local(g.Tile));
            }
            var de = Spread(enemy, enemySide);
            var dm = Spread(mine, enemySide == Side.Attackers ? Side.Defenders : Side.Attackers);
            for (int i = 0; i < _w * _h; i++)
            {
                if (de[i] >= Inf && dm[i] >= Inf) continue;
                var t = World(i);
                control.Set(t.X, t.Y, de[i] < dm[i]);
            }
        }

        /// <summary>Distance from the nearest of several tiles, for a side without siege kit.</summary>
        private int[] Spread(List<int> sources, Side side)
        {
            int n = _w * _h;
            var dist = new int[n];
            for (int i = 0; i < n; i++) dist[i] = Inf;
            var heap = new MinHeap(n / 4 + 16);
            foreach (int s in sources) { if (dist[s] == 0) continue; dist[s] = 0; heap.Push(s, 0); }
            while (heap.Count > 0)
            {
                heap.Pop(out int u, out int du);
                if (du > dist[u]) continue;
                int ux = u % _w, uy = u / _w;
                for (int d = 0; d < 4; d++)
                {
                    int vx = ux + DX[d], vy = uy + DY[d];
                    if (vx < 0 || vy < 0 || vx >= _w || vy >= _h) continue;
                    int v = vy * _w + vx;
                    int c = Cost(u, v, side, 0);
                    if (c >= Inf) continue;
                    if (du + c < dist[v]) { dist[v] = du + c; heap.Push(v, du + c); }
                }
            }
            // Buildings can't be walked into, but they belong to whoever holds the street beside them.
            for (int i = 0; i < n; i++)
            {
                if (!_building[i]) continue;
                int x = i % _w, y = i / _w, best = Inf;
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + DX[d], ny = y + DY[d];
                    if (nx < 0 || ny < 0 || nx >= _w || ny >= _h) continue;
                    int j = ny * _w + nx;
                    if (!_building[j] && dist[j] < best) best = dist[j];
                }
                if (best < Inf) dist[i] = best + 8;
            }
            // Deep inside a big building: spread once more from building to building.
            for (int pass = 0; pass < 3; pass++)
                for (int i = 0; i < n; i++)
                {
                    if (!_building[i] || dist[i] < Inf) continue;
                    int x = i % _w, y = i / _w;
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = x + DX[d], ny = y + DY[d];
                        if (nx < 0 || ny < 0 || nx >= _w || ny >= _h) continue;
                        int j = ny * _w + nx;
                        if (dist[j] < Inf && dist[j] + 8 < dist[i]) dist[i] = dist[j] + 8;
                    }
                }
            return dist;
        }
    }
}
