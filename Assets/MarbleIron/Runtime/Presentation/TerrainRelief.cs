using System;
using System.Runtime.CompilerServices;
using MarbleIron.Core;
using MarbleIron.Sim.Terrain;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Mountain relief (D44): extra height that the view adds to the inside of mountain ranges, so they rise as
    /// real peaks and ridges instead of grey plateaus. Presentation only: the simulation's heights, the map hash
    /// and every rule that reads heights are unchanged.
    ///
    /// The uplift is zero at any corner that touches a tile that isn't mountain, so buildable ground, roads,
    /// rivers and the foot of every range stay exactly where the simulation has them. Inside a range it grows
    /// with the distance from the range's edge (an integer chamfer distance), eased in over the first tiles, and
    /// is shaped by two layers of ridged value noise from <see cref="StableHash"/>, so every map gets its own peaks
    /// and every run of the same map the same ones. Then each corner may rise at most a set amount per tile above
    /// its neighbours, and that amount itself varies across a range (owner 2026-12-15: a range of steepness,
    /// gentle in places, steep in others). Finally the uplift is a whole number of preset height steps
    /// (<see cref="HeightStep"/>, owner 2026-12-15: "a tile system with preset elevation heights"), and no corner is
    /// more than one step above any of its eight neighbours, so every mountain tile is either flat or rises by one
    /// step: a tiled staircase of terraces and single-step slopes, like the plains' height levels.
    /// One instance per map, made on first use.
    /// </summary>
    public sealed class TerrainRelief
    {
        /// <summary>The most any corner is raised, in world units (tiles). Bounds and picking allow for it.</summary>
        public const float MaxUplift = 22f;
        /// <summary>The preset height step of mountain ground, in world units (one tile, 8 m).</summary>
        public const float HeightStep = 1f;

        // PROVISIONAL (D44): tuned by eye on seed 42's 512-tile map.
        // Owner 2026-12-15: realistic heights, a range of steepness, preset steps; peaks end up about 16 steps (130 m).
        private const float Peak = 22f;          // height scale of the uplift
        private const float Rise = 20f;          // tiles over which the uplift approaches Peak
        private const float Foot = 8f;           // tiles from the range edge over which it eases in
        private const float RidgeCell = 26f, DetailCell = 9f;    // value noise spacing, in tiles
        private const float Base = 0.35f, Ridges = 1.0f;
        private const float GentlestRise = 0.35f, SteepestRise = 1f;   // most a corner rises per tile, in steps
        private const float SteepnessCell = 22f;
        private const ulong RidgeSalt = 0x41D6E, DetailSalt = 0x41D6F, TreeSalt = 0x7EE5, SteepnessSalt = 0x51E9E;

        private static readonly ConditionalWeakTable<TerrainMap, TerrainRelief> Cache = new ConditionalWeakTable<TerrainMap, TerrainRelief>();

        private readonly TerrainMap _map;
        private readonly int _w1, _h1;
        private readonly float[] _uplift;

        /// <summary>The relief of <paramref name="map"/>, computed once and kept while the map lives.</summary>
        public static TerrainRelief Of(TerrainMap map) => Cache.GetValue(map, m => new TerrainRelief(m));

        private TerrainRelief(TerrainMap map)
        {
            _map = map;
            _w1 = map.Width + 1; _h1 = map.Height + 1;
            _uplift = new float[_w1 * _h1];
            var dist = InteriorDistance(map);
            for (int b = 0; b < _h1; b++)
                for (int a = 0; a < _w1; a++)
                {
                    int d3 = dist[b * _w1 + a];
                    if (d3 == 0) continue;
                    float d = d3 / 3f;
                    float r1 = 1f - Math.Abs(2f * ValueNoise(a, b, RidgeCell, RidgeSalt) - 1f);
                    float r2 = 1f - Math.Abs(2f * ValueNoise(a, b, DetailCell, DetailSalt) - 1f);
                    float ridge = 0.65f * r1 * r1 + 0.35f * r2;
                    float t = Mathf.Clamp01(d / Foot);
                    float foot = t * t * (3f - 2f * t);
                    float u = Peak * (1f - Mathf.Exp(-d / Rise)) * foot * (Base + Ridges * ridge);
                    _uplift[b * _w1 + a] = Mathf.Min(u, MaxUplift);
                }
            for (int i = 0; i < _uplift.Length; i++) _uplift[i] /= HeightStep;   // in steps from here
            LimitSlopes();
            // Whole steps. Neighbours differ by at most one step before flooring, so by at most one after.
            for (int i = 0; i < _uplift.Length; i++)
                _uplift[i] = (float)Math.Floor(_uplift[i] + 1e-4f) * HeightStep;
        }

        /// <summary>
        /// Caps every corner at its eight neighbours' uplift plus its allowed rise per tile, in steps (the same on
        /// the diagonal, so a tile's opposite corners also differ by at most one step). The allowed rise comes from smooth value noise, so some slopes are gentle and some steep.
        /// Two forward and backward sweeps, like a distance transform.
        /// </summary>
        private void LimitSlopes()
        {
            var rise = new float[_uplift.Length];
            for (int b = 0; b < _h1; b++)
                for (int a = 0; a < _w1; a++)
                {
                    float n = ValueNoise(a, b, SteepnessCell, SteepnessSalt);
                    rise[b * _w1 + a] = GentlestRise + (SteepestRise - GentlestRise) * n * n;
                }
            const float diag = 1f;
            var u = _uplift;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int b = 0; b < _h1; b++)
                {
                    int row = b * _w1;
                    if (b > 0)
                        for (int a = 0; a < _w1; a++)
                        {
                            int i = row + a, up = i - _w1; float r = rise[i];
                            float v = Math.Min(u[i], u[up] + r);
                            if (a > 0) v = Math.Min(v, u[up - 1] + r * diag);
                            if (a < _w1 - 1) v = Math.Min(v, u[up + 1] + r * diag);
                            u[i] = v;
                        }
                    for (int a = 1; a < _w1; a++) u[row + a] = Math.Min(u[row + a], u[row + a - 1] + rise[row + a]);
                }
                for (int b = _h1 - 1; b >= 0; b--)
                {
                    int row = b * _w1;
                    if (b < _h1 - 1)
                        for (int a = 0; a < _w1; a++)
                        {
                            int i = row + a, dn = i + _w1; float r = rise[i];
                            float v = Math.Min(u[i], u[dn] + r);
                            if (a > 0) v = Math.Min(v, u[dn - 1] + r * diag);
                            if (a < _w1 - 1) v = Math.Min(v, u[dn + 1] + r * diag);
                            u[i] = v;
                        }
                    for (int a = _w1 - 2; a >= 0; a--) u[row + a] = Math.Min(u[row + a], u[row + a + 1] + rise[row + a]);
                }
            }
        }

        /// <summary>Extra height of vertex (a, b) in world units, clamped to the map edge.</summary>
        public float Uplift(int a, int b)
        {
            a = a < 0 ? 0 : a >= _w1 ? _w1 - 1 : a;
            b = b < 0 ? 0 : b >= _h1 ? _h1 - 1 : b;
            return _uplift[b * _w1 + a];
        }

        /// <summary>Height of vertex (a, b) as drawn: the simulation's height plus the uplift.</summary>
        public float VertexY(int a, int b) => _map.VertexHeight(a, b) * TerrainMeshBuilder.LevelHeight + Uplift(a, b);

        /// <summary>Average uplift of tile (x, y)'s four corners.</summary>
        public float TileUplift(int x, int y) => 0.25f * (Uplift(x, y) + Uplift(x + 1, y) + Uplift(x, y + 1) + Uplift(x + 1, y + 1));

        /// <summary>Highest minus lowest drawn corner of tile (x, y), in world units.</summary>
        public float TileSpread(int x, int y)
        {
            float a = VertexY(x, y), b = VertexY(x + 1, y), c = VertexY(x, y + 1), d = VertexY(x + 1, y + 1);
            return Mathf.Max(Mathf.Max(a, b), Mathf.Max(c, d)) - Mathf.Min(Mathf.Min(a, b), Mathf.Min(c, d));
        }

        /// <summary>
        /// Whether tile (x, y)'s quad is split along the 00–11 diagonal. The mesh, picking and placement all use
        /// this, so the ground under a tree or a road is the ground that is drawn.
        /// </summary>
        public bool SplitsMainDiagonal(int x, int y) =>
            Math.Abs(VertexY(x, y) - VertexY(x + 1, y + 1)) <= Math.Abs(VertexY(x + 1, y) - VertexY(x, y + 1));

        /// <summary>Ground height at (x, z) on the drawn terrain triangles.</summary>
        public float HeightAt(float x, float z)
        {
            x = Mathf.Clamp(x, 0f, _map.Width - 0.0001f);
            z = Mathf.Clamp(z, 0f, _map.Height - 0.0001f);
            int a = (int)x, b = (int)z;
            float u = x - a, v = z - b;
            float h00 = VertexY(a, b), h10 = VertexY(a + 1, b), h01 = VertexY(a, b + 1), h11 = VertexY(a + 1, b + 1);
            if (SplitsMainDiagonal(a, b))
                return u >= v ? h00 + (h10 - h00) * u + (h11 - h10) * v : h00 + (h11 - h01) * u + (h01 - h00) * v;
            return u + v <= 1f ? h00 + (h10 - h00) * u + (h01 - h00) * v : h11 + (h11 - h01) * (u - 1f) + (h11 - h10) * (v - 1f);
        }

        /// <summary>
        /// Scenery trees on a mountain tile (0–2): pines on the lower, gentler slopes of a range, thinning out
        /// with height; none on the bare rock above. Drawn only: they aren't timber and the simulation doesn't
        /// know them.
        /// </summary>
        public int MountainTrees(int x, int y)
        {
            if (!_map.InBounds(x, y) || !_map.IsMountain(x, y) || _map.Trees(x, y) > 0) return 0;
            float ut = TileUplift(x, y);
            if (ut <= 0.05f) return 0;   // the rim of the range is the plain's edge: its trees come from the map
            float chance = Mathf.Clamp01(1f - ut / 4f) * 0.5f;
            if (chance <= 0f) return 0;
            ulong h = StableHash.Combine(StableHash.Combine((ulong)x, (ulong)y), TreeSalt);
            int n = 0;
            if ((h & 0xFF) / 255f < chance) n++;
            if (((h >> 8) & 0xFF) / 255f < chance * 0.6f) n++;
            return n;
        }

        // ---- Shape ---------------------------------------------------------------------------------------------

        /// <summary>
        /// Three times the chamfer distance (3 straight, 4 diagonal) from each corner to the nearest corner that
        /// touches a tile that isn't mountain; 0 at such corners. Outside the map counts as mountain, so a range
        /// that runs off the edge keeps rising.
        /// </summary>
        private static int[] InteriorDistance(TerrainMap map)
        {
            int w1 = map.Width + 1, h1 = map.Height + 1;
            const int big = 1 << 28;
            var d = new int[w1 * h1];
            for (int b = 0; b < h1; b++)
                for (int a = 0; a < w1; a++)
                    d[b * w1 + a] = Mountain(map, a - 1, b - 1) && Mountain(map, a, b - 1) && Mountain(map, a - 1, b) && Mountain(map, a, b) ? big : 0;
            for (int b = 0; b < h1; b++)
            {
                int row = b * w1;
                if (b > 0)
                    for (int a = 0; a < w1; a++)
                    {
                        int up = row - w1 + a, v = d[row + a];
                        v = Math.Min(v, d[up] + 3);
                        if (a > 0) v = Math.Min(v, d[up - 1] + 4);
                        if (a < w1 - 1) v = Math.Min(v, d[up + 1] + 4);
                        d[row + a] = v;
                    }
                for (int a = 1; a < w1; a++) d[row + a] = Math.Min(d[row + a], d[row + a - 1] + 3);
            }
            for (int b = h1 - 1; b >= 0; b--)
            {
                int row = b * w1;
                if (b < h1 - 1)
                    for (int a = 0; a < w1; a++)
                    {
                        int dn = row + w1 + a, v = d[row + a];
                        v = Math.Min(v, d[dn] + 3);
                        if (a > 0) v = Math.Min(v, d[dn - 1] + 4);
                        if (a < w1 - 1) v = Math.Min(v, d[dn + 1] + 4);
                        d[row + a] = v;
                    }
                for (int a = w1 - 2; a >= 0; a--) d[row + a] = Math.Min(d[row + a], d[row + a + 1] + 3);
            }
            return d;
        }

        private static bool Mountain(TerrainMap map, int x, int y) => !map.InBounds(x, y) || map.IsMountain(x, y);

        /// <summary>Smooth value noise in 0–1 at corner (a, b), lattice spacing <paramref name="cell"/> tiles.</summary>
        private static float ValueNoise(int a, int b, float cell, ulong salt)
        {
            float gx = a / cell, gy = b / cell;
            int ix = (int)Math.Floor(gx), iy = (int)Math.Floor(gy);
            float fx = gx - ix, fy = gy - iy;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            float l00 = Lattice(ix, iy, salt), l10 = Lattice(ix + 1, iy, salt), l01 = Lattice(ix, iy + 1, salt), l11 = Lattice(ix + 1, iy + 1, salt);
            return (l00 * (1f - fx) + l10 * fx) * (1f - fy) + (l01 * (1f - fx) + l11 * fx) * fy;
        }

        private static float Lattice(int i, int j, ulong salt) =>
            (StableHash.Combine(StableHash.Combine((ulong)i, (ulong)j), salt) >> 40) / (float)(1 << 24);
    }
}
