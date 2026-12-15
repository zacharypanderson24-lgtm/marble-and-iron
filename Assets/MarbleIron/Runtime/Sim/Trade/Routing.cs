using System;
using System.Collections.Generic;
using MarbleIron.Sim.Geography;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim.Trade
{
    /// <summary>How a caravan or a ship moves on the world map: its pace and what ground or water it can cross.</summary>
    public readonly struct TravelProfile
    {
        /// <summary>Kilometres a day on open ground or open sea.</summary>
        public readonly int Km;
        public readonly bool BySea;
        /// <summary>Land only: every beast is sure-footed (mules), so mountains can be crossed and hills cost nothing extra.</summary>
        public readonly bool SureFooted;

        public TravelProfile(int km, bool bySea, bool sureFooted)
        {
            Km = Math.Max(1, km); BySea = bySea; SureFooted = sureFooted;
        }
    }

    /// <summary>A way from one settlement to another on the world map, and what it costs to travel.</summary>
    public sealed class TradePath
    {
        /// <summary>Cells from the home settlement to the partner, both ends included.</summary>
        public IReadOnlyList<TileCoord> Cells { get; }
        /// <summary>Days one way, at least 1.</summary>
        public int Days { get; }
        public int Km { get; }
        /// <summary>Kilometres through land or water outside your realm's territory: where bandits and pirates are.</summary>
        public int WildKm { get; }

        internal TradePath(List<TileCoord> cells, int days, int km, int wildKm)
        {
            Cells = cells; Days = Math.Max(1, days); Km = km; WildKm = wildKm;
        }

        /// <summary>Where along the path a traveller is after <paramref name="done"/> of <paramref name="of"/> days.</summary>
        public TileCoord At(int done, int of)
        {
            if (Cells.Count == 0) return default;
            if (of <= 0) return Cells[Cells.Count - 1];
            int i = (int)((long)(Cells.Count - 1) * Math.Max(0, Math.Min(done, of)) / of);
            return Cells[i];
        }
    }

    /// <summary>
    /// Finds trade paths on the world map (D40, D41): the cheapest way over land for a caravan (mountains only for
    /// sure-footed mules; hills, forest and marsh at half pace for the rest) or over open sea for ships (lakes and
    /// land excluded). Integer Dijkstra over 8 neighbours, so it is the same on every device.
    /// </summary>
    public static class Routing
    {
        private const int Straight = 1000, Diagonal = 1414;
        private static readonly int[] Nx = { 0, 1, 0, -1, 1, 1, -1, -1 }, Ny = { -1, 0, 1, 0, -1, 1, 1, -1 };

        /// <summary>A port: land touching open sea (eight neighbours).</summary>
        public static bool IsPort(WorldMap map, TileCoord c)
        {
            for (int d = 0; d < 8; d++)
            {
                int x = c.X + Nx[d], y = c.Y + Ny[d];
                if (map.InBounds(x, y) && IsOpenSea(map, x, y)) return true;
            }
            return false;
        }

        private static bool IsOpenSea(WorldMap map, int x, int y) => map.Terrain(x, y) <= MapTerrain.Sea;

        /// <summary>
        /// The quickest path from <paramref name="from"/> to <paramref name="to"/>, or null if there is none (no land
        /// way round, or one end is not a port). <paramref name="isOwn"/> says whether a cell is in your realm's land.
        /// </summary>
        public static TradePath Find(WorldMap map, TileCoord from, TileCoord to, TravelProfile p, Func<int, int, bool> isOwn = null)
        {
            if (map == null || from.Equals(to)) return null;
            int w = map.Width, h = map.Height, n = w * h;
            var cost = new int[n];
            var prev = new int[n];
            for (int i = 0; i < n; i++) { cost[i] = int.MaxValue; prev[i] = -1; }
            var heap = new MinHeap();
            int goalCell = to.Y * w + to.X;

            if (p.BySea)
            {
                if (!IsPort(map, from) || !IsPort(map, to)) return null;
                for (int d = 0; d < 8; d++)
                {
                    int x = from.X + Nx[d], y = from.Y + Ny[d];
                    if (!map.InBounds(x, y) || !IsOpenSea(map, x, y)) continue;
                    int k = y * w + x, c = Step(map, x, y, p) * (d < 4 ? Straight : Diagonal) / Straight;
                    if (c < cost[k]) { cost[k] = c; prev[k] = from.Y * w + from.X; heap.Push(c, k); }
                }
            }
            else
            {
                int k = from.Y * w + from.X;
                cost[k] = 0;
                heap.Push(0, k);
            }

            while (heap.Count > 0)
            {
                heap.Pop(out int c0, out int k);
                if (c0 != cost[k]) continue;
                if (k == goalCell) break;
                int x0 = k % w, y0 = k / w;
                for (int d = 0; d < 8; d++)
                {
                    int x = x0 + Nx[d], y = y0 + Ny[d];
                    if (!map.InBounds(x, y)) continue;
                    int nk = y * w + x;
                    int step;
                    if (nk == goalCell)
                    {
                        // Ships step onto the partner's quay from the sea; caravans walk in like any land cell.
                        if (p.BySea) step = Step(map, x0, y0, p);
                        else { step = Step(map, x, y, p); if (step < 0) step = Step(map, x0, y0, p); }
                    }
                    else
                    {
                        if (p.BySea ? !IsOpenSea(map, x, y) : map.IsWater(x, y)) continue;
                        step = Step(map, x, y, p);
                    }
                    if (step < 0) continue;
                    if (d >= 4)
                    {
                        // No cutting corners past land (ships) or water (caravans).
                        if (Blocked(map, x0 + Nx[d], y0, p) || Blocked(map, x0, y0 + Ny[d], p)) continue;
                        step = step * Diagonal / Straight;
                    }
                    int nc = c0 + step;
                    if (nc < cost[nk]) { cost[nk] = nc; prev[nk] = k; heap.Push(nc, nk); }
                }
            }
            if (cost[goalCell] == int.MaxValue) return null;

            var cells = new List<TileCoord>();
            for (int k = goalCell; k >= 0; k = prev[k])
            {
                cells.Add(new TileCoord(k % w, k / w));
                if (k == from.Y * w + from.X) break;
            }
            cells.Reverse();
            int km = 0, wild = 0;
            for (int i = 1; i < cells.Count; i++)
            {
                bool diag = cells[i].X != cells[i - 1].X && cells[i].Y != cells[i - 1].Y;
                int stepKm = WorldMap.CellKm * (diag ? Diagonal : Straight) / Straight;
                km += stepKm;
                if (isOwn == null || !isOwn(cells[i].X, cells[i].Y)) wild += stepKm;
            }
            // Cost is in thousandths of a day.
            int days = (cost[goalCell] + 999) / 1000;
            return new TradePath(cells, days, km, wild);
        }

        private static bool Blocked(WorldMap map, int x, int y, TravelProfile p) =>
            !map.InBounds(x, y) || (p.BySea ? !IsOpenSea(map, x, y) : map.IsWater(x, y));

        /// <summary>Thousandths of a day to cross one cell straight, or −1 if it can't be entered.</summary>
        private static int Step(WorldMap map, int x, int y, TravelProfile p)
        {
            int baseCost = WorldMap.CellKm * 1000 / p.Km;
            if (p.BySea) return map.Terrain(x, y) == MapTerrain.Ocean ? baseCost * 5 / 4 : baseCost;   // open ocean is rougher
            switch (map.Terrain(x, y))
            {
                case MapTerrain.Mountains: return p.SureFooted ? baseCost * 3 / 2 : -1;
                case MapTerrain.Hills: case MapTerrain.Forest: case MapTerrain.Wetland:
                    return p.SureFooted ? baseCost : baseCost * 2;
                case MapTerrain.Desert: return baseCost * 3 / 2;
                default: return map.IsRiver(x, y) ? baseCost * 3 / 2 : baseCost;   // fording
            }
        }

        /// <summary>A small binary heap of (cost, cell) pairs.</summary>
        private sealed class MinHeap
        {
            private long[] _items = new long[1024];
            public int Count { get; private set; }

            public void Push(int cost, int cell)
            {
                if (Count == _items.Length) Array.Resize(ref _items, Count * 2);
                long v = (long)cost << 32 | (uint)cell;
                int i = Count++;
                while (i > 0)
                {
                    int parent = (i - 1) / 2;
                    if (_items[parent] <= v) break;
                    _items[i] = _items[parent];
                    i = parent;
                }
                _items[i] = v;
            }

            public void Pop(out int cost, out int cell)
            {
                long top = _items[0];
                cost = (int)(top >> 32); cell = (int)(uint)top;
                long last = _items[--Count];
                int i = 0;
                while (true)
                {
                    int l = 2 * i + 1;
                    if (l >= Count) break;
                    int r = l + 1, m = r < Count && _items[r] < _items[l] ? r : l;
                    if (_items[m] >= last) break;
                    _items[i] = _items[m];
                    i = m;
                }
                if (Count > 0) _items[i] = last;
            }
        }
    }
}
