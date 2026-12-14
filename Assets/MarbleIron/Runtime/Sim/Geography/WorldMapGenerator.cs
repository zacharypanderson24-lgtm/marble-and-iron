using System;
using System.Collections.Generic;
using MarbleIron.Core;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim.Geography
{
    public sealed class WorldMapSettings
    {
        /// <summary>
        /// D32: 256×160 cells of 8 km (<see cref="WorldMap.CellKm"/>), 2,048 × 1,280 km: about half the size of the real
        /// Mediterranean and its shores (owner, 2026-12-14). With 8 m tiles a cell is 1,000 × 1,000 local tiles.
        /// </summary>
        public int Width = 256, Height = 160;
    }

    /// <summary>
    /// Generates the greater world map from the world seed (D32). Every map follows a Mediterranean template that
    /// the seed varies: an inland sea joined to a western ocean by a narrow strait; a northern landmass with two to
    /// four peninsulas (a long boot-like one, a broad ragged one with an archipelago, sometimes more), an
    /// eastern landmass with a large westward peninsula and often an inner sea behind a second strait, and a
    /// southern landmass that turns to desert inland, often with a long north-flowing river and its delta. Big
    /// islands sit in the sea. Mountain chains follow the peninsulas and the coasts; rivers run from the mountains
    /// to the sea. The land is then split into named regions, each with a city, and the player's settlement is
    /// placed where the local map's coast and river fit.
    /// <para>Integer maths only (D20): the same seed gives the same map on every device. It uses its own random
    /// stream (<see cref="RandomStreams.WorldMap"/>), so the local terrain and its pinned hash are unchanged. Any
    /// change to the output must bump <see cref="Version"/> and the pinned hash.</para>
    /// </summary>
    public static class WorldMapGenerator
    {
        public const int Version = 1;

        /// <summary>Sub-cell fixed point: shapes are measured in sixteenths of a cell.</summary>
        private const int S = 16;
        public const int MountainHeight = 1600, HillHeight = 750;

        /// <param name="local">The local map's layout, so the player's settlement is put on a coast and/or a river to match.</param>
        public static WorldMap Generate(ulong seed, TerrainLayout local = TerrainLayout.River | TerrainLayout.Coast, WorldMapSettings settings = null)
        {
            settings ??= new WorldMapSettings();
            var b = new Builder(seed, Math.Max(120, settings.Width), Math.Max(80, settings.Height));
            b.Run(local);
            return b.Map;
        }

        // =====================================================================================

        private struct Capsule
        {
            public int Ax, Ay, Bx, By, R0, R1; // sub units
            public Capsule(int ax, int ay, int bx, int by, int r0, int r1) { Ax = ax; Ay = ay; Bx = bx; By = by; R0 = r0; R1 = r1; }
        }

        private struct Ellipse
        {
            public int Cx, Cy, Rx, Ry; // sub units
            public Ellipse(int cx, int cy, int rx, int ry) { Cx = cx; Cy = cy; Rx = rx; Ry = ry; }
        }

        private struct Ridge
        {
            public int Ax, Ay, Bx, By, Width, Peak; // cells, metres
            public Ridge(int ax, int ay, int bx, int by, int width, int peak) { Ax = ax; Ay = ay; Bx = bx; By = by; Width = width; Peak = peak; }
        }

        private sealed class Builder
        {
            public readonly WorldMap Map;
            private readonly int W, H, N;
            private readonly ulong _gen;
            private readonly Pcg32 _rng;

            // Template parameters (cells).
            private int _oceanEdge, _strait, _seaEast, _seaMidY, _seaHalf;
            private readonly List<Capsule> _landCapsules = new List<Capsule>();
            private readonly List<Capsule> _waterCapsules = new List<Capsule>();
            private readonly List<Ellipse> _islands = new List<Ellipse>();
            private readonly List<Ridge> _ridges = new List<Ridge>();
            private Ellipse _innerSea;
            private bool _hasInnerSea, _hasGreatRiver;
            private int _italyBaseX, _italyTipX, _italyTipY, _greeceBaseX, _greeceTipX, _greeceTipY, _anatoliaTipX, _anatoliaY, _anatoliaHalf;

            private int[] _score;
            private bool[] _land;
            private int[] _distSea;   // land cells: steps to sea or ocean
            private int[] _distLand;  // water cells: steps to land

            public Builder(ulong seed, int w, int h)
            {
                W = w; H = h; N = w * h;
                Map = new WorldMap(w, h);
                _gen = StableHash.Combine(seed, RandomStreams.WorldMap);
                _rng = new Pcg32(seed, RandomStreams.WorldMap);
            }

            public void Run(TerrainLayout local)
            {
                ChooseTemplate();
                ScoreLand(withIslands: false);
                ThresholdLand();
                PlaceIslands();
                ScoreLand(withIslands: true);
                ThresholdLand();
                ClassifyWater();
                _distSea = Distances(k => Map.TerrainCells[k] <= MapTerrain.Sea, k => _land[k], 60);
                _distLand = Distances(k => _land[k], k => !_land[k], 30);
                Elevation();
                Rivers();
                Lakes();
                _distSea = Distances(k => Map.TerrainCells[k] <= MapTerrain.Sea, k => _land[k], 60);
                Climate();
                Regions();
                PlacePlayer(local);
                Names();
            }

            // ---- 1. Template ------------------------------------------------------------------

            private int R(int lo, int hiInclusive) => lo + _rng.NextInt(hiInclusive - lo + 1);
            private bool Chance(int percent) => _rng.NextInt(100) < percent;
            private ulong Sub(ulong layer) => StableHash.Combine(_gen, layer);

            /// <summary>Centre line of the inland sea at column x (cells).</summary>
            private int SeaCentre(int x) => _seaMidY + Signed(Noise1(Sub(1), x, 70), H * 6 / 100);

            /// <summary>Half the sea's north–south width at column x, in sub units. Narrow at the strait, widening east of it.</summary>
            private int SeaHalf(int x)
            {
                int full = (_seaHalf + Signed(Noise1(Sub(2), x, 45), H * 5 / 100)) * S;
                const int strait = S + S / 4;
                if (x < _strait) return strait;
                int ramp = W * 10 / 100;
                if (x >= _strait + ramp) return full;
                return strait + (full - strait) * (x - _strait) / ramp;
            }

            private int SeaEast(int y) => _seaEast + Signed(Noise1(Sub(3), y, 30), 5);
            private int OceanEdge(int y) => _oceanEdge + Signed(Noise1(Sub(4), y, 25), 3);
            private int NorthCoast(int x) => SeaCentre(x) - SeaHalf(Clamp(x, 0, W - 1)) / S;
            private int SouthCoast(int x) => SeaCentre(x) + SeaHalf(Clamp(x, 0, W - 1)) / S;

            private void ChooseTemplate()
            {
                _oceanEdge = W * 3 / 100 + R(0, W * 3 / 100);
                _strait = _oceanEdge + W * 4 / 100 + R(0, W * 4 / 100);
                _seaEast = W * 82 / 100 + R(0, W * 6 / 100);
                _seaMidY = H / 2 + R(-5, 5);
                _seaHalf = H * 17 / 100;

                // A bay of the ocean cutting into the north-west, making a western peninsula (70%).
                if (Chance(70))
                {
                    int by = H * 12 / 100 + R(0, H * 8 / 100);
                    int len = W * 8 / 100 + R(0, W * 8 / 100);
                    _waterCapsules.Add(Cap(0, by, _oceanEdge + len, by + R(-3, 3), 6 + R(0, 3), 3 + R(0, 2)));
                    // Mountains across the neck of that peninsula.
                    int nx = _oceanEdge + len + R(-2, 3);
                    _ridges.Add(new Ridge(nx, by + 2, nx + R(-4, 6), NorthCoast(nx) - 1, 3, 2100 + R(0, 500)));
                }

                // The long boot-like peninsula, pointing south-east, sometimes bending.
                _italyBaseX = W * 36 / 100 + R(0, W * 10 / 100);
                int ibY = NorthCoast(_italyBaseX) - 3;
                int seaW = SouthCoast(_italyBaseX) - NorthCoast(_italyBaseX);
                int len1 = seaW * (40 + R(0, 20)) / 100;
                int midX = _italyBaseX + R(4, 12), midY = ibY + 3 + len1;
                int r0 = R(4, 6), rMid = r0 - 1;
                _landCapsules.Add(Cap(_italyBaseX, ibY, midX, midY, r0, rMid));
                _italyTipX = midX + R(4, 12);
                _italyTipY = Math.Min(midY + seaW * R(15, 28) / 100, SouthCoast(_italyTipX) - 9);
                _landCapsules.Add(Cap(midX, midY, _italyTipX, _italyTipY, rMid, R(2, 3)));
                _ridges.Add(new Ridge(_italyBaseX, ibY, midX, midY, 3, 1300 + R(0, 600)));
                _ridges.Add(new Ridge(midX, midY, _italyTipX, _italyTipY, 2, 1200 + R(0, 600)));
                if (Chance(50)) // a heel
                    _landCapsules.Add(Cap(midX + 2, midY, midX + R(6, 10), midY + R(2, 6), 2, 1));

                // The broad ragged peninsula with an archipelago east of it.
                _greeceBaseX = Math.Max(_italyTipX + 12, W * 57 / 100 + R(0, W * 7 / 100));
                int gbY = NorthCoast(_greeceBaseX) - 4;
                int gSea = SouthCoast(_greeceBaseX) - NorthCoast(_greeceBaseX);
                _greeceTipX = _greeceBaseX - R(0, 8);
                _greeceTipY = gbY + 4 + gSea * (40 + R(0, 20)) / 100;
                _landCapsules.Add(Cap(_greeceBaseX, gbY, _greeceTipX, _greeceTipY, R(8, 11), R(3, 5)));
                _ridges.Add(new Ridge(_greeceBaseX - 2, gbY, _greeceTipX, _greeceTipY - 2, 3, 1500 + R(0, 600)));
                int fingers = R(2, 4);
                for (int i = 0; i < fingers; i++)
                    _landCapsules.Add(Cap(_greeceTipX, _greeceTipY - 2, _greeceTipX + R(-8, 6), _greeceTipY + R(3, 9), R(2, 3), 1));

                // Sometimes a short third peninsula west of the boot.
                if (Chance(55))
                {
                    int x = W * 18 / 100 + R(0, W * 12 / 100);
                    if (x < _italyBaseX - 14)
                    {
                        int y = NorthCoast(x) - 2;
                        _landCapsules.Add(Cap(x, y, x + R(-4, 4), y + R(6, 12), R(3, 5), R(1, 3)));
                    }
                }

                // The great eastern peninsula, pointing west.
                _anatoliaHalf = H * (8 + R(0, 3)) / 100;
                int eastX = SeaEast(_seaMidY) + 6;
                _anatoliaY = NorthCoast(eastX - 10) + _anatoliaHalf - R(0, 4);
                _anatoliaTipX = Math.Max(_greeceBaseX + 14, W * 66 / 100 + R(0, W * 5 / 100));
                _landCapsules.Add(Cap(W + 10, _anatoliaY - 2, _anatoliaTipX, _anatoliaY, _anatoliaHalf + 4, _anatoliaHalf * 2 / 3));
                _ridges.Add(new Ridge(_anatoliaTipX + 8, _anatoliaY + _anatoliaHalf * 2 / 3, W - 1, _anatoliaY + _anatoliaHalf, 3, 2000 + R(0, 700)));
                _ridges.Add(new Ridge(_anatoliaTipX + 12, _anatoliaY - _anatoliaHalf * 2 / 3, W - 1, _anatoliaY - _anatoliaHalf - 2, 3, 1500 + R(0, 600)));

                // The inner sea behind it (80%), joined to the main sea by a strait carved later.
                if (Chance(80))
                {
                    _hasInnerSea = true;
                    int rx = W * (6 + R(0, 3)) / 100, ry = H * (5 + R(0, 3)) / 100;
                    int cx = _anatoliaTipX + W * 8 / 100 + R(0, W * 6 / 100);
                    int cy = Math.Max(ry + 5, _anatoliaY - _anatoliaHalf - ry - R(3, 6));
                    _innerSea = new Ellipse(cx * S, cy * S, rx * S, ry * S);
                    // Mountains on its far shore.
                    _ridges.Add(new Ridge(cx + rx - 2, cy + ry - 1, W - 1, cy + ry + R(4, 10), 4, 2800 + R(0, 600)));
                }

                // The southern bulges pointing north: one west of the boot's tip, one further east (60%).
                int tx = _italyTipX - R(6, 14);
                int ty = SouthCoast(tx) + 4;
                _landCapsules.Add(Cap(tx - 2, ty, tx, Math.Max(_italyTipY + 9, ty - R(8, 14)), R(5, 7), R(2, 4)));
                if (Chance(60))
                {
                    int cx = (_greeceTipX + _anatoliaTipX) / 2 - R(0, 10);
                    int cy = SouthCoast(cx) + 5;
                    _landCapsules.Add(Cap(cx - 4, cy, cx + 4, cy - R(4, 8), R(6, 9), R(4, 6)));
                }

                // Mountain chains on the mainland.
                int nc = NorthCoast(_italyBaseX);
                int ax = _italyBaseX - R(18, 26), bx = _italyBaseX - R(2, 8), cxA = _italyBaseX + R(14, 22);
                _ridges.Add(new Ridge(ax, NorthCoast(ax) - 3, bx, nc - 13, 5, 2800 + R(0, 600)));
                _ridges.Add(new Ridge(bx, nc - 13, cxA, nc - 11 + R(-2, 2), 5, 2900 + R(0, 600)));
                _ridges.Add(new Ridge(cxA, nc - 11, _greeceBaseX - 6, NorthCoast(_greeceBaseX) - 2, 4, 1600 + R(0, 500)));
                _ridges.Add(new Ridge(_greeceBaseX - 2, NorthCoast(_greeceBaseX) - 13, _greeceBaseX + R(14, 24), NorthCoast(_greeceBaseX) - R(10, 16), 3, 1500 + R(0, 500)));
                int atlasEnd = W * (28 + R(0, 8)) / 100;
                _ridges.Add(new Ridge(_oceanEdge + 2, SouthCoast(_oceanEdge + 2) + 5, atlasEnd, SouthCoast(atlasEnd) + R(2, 5), 4, 2400 + R(0, 600)));
                int lx = SeaEast(_seaMidY) + 4;
                _ridges.Add(new Ridge(lx, _anatoliaY + _anatoliaHalf + 2, lx - R(0, 3), SouthCoast(lx - 8) + R(4, 10), 3, 1400 + R(0, 600)));
                if (Chance(70)) // eastern ranges at the map's edge
                    _ridges.Add(new Ridge(W - R(6, 12), _anatoliaY + _anatoliaHalf + 6, W - R(2, 6), H * (70 + R(0, 10)) / 100, 4, 2000 + R(0, 600)));
                int extra = R(3, 5);
                for (int i = 0; i < extra; i++)
                {
                    int x0 = R(_strait, W * 80 / 100);
                    int y0 = R(4, Math.Max(5, NorthCoast(x0) - 10));
                    _ridges.Add(new Ridge(x0, y0, x0 + R(-18, 18), y0 + R(-8, 8), 3, 1100 + R(0, 1000)));
                }
                int desert = R(1, 2);
                for (int i = 0; i < desert; i++)
                {
                    int x0 = R(W * 30 / 100, W * 70 / 100), y0 = R(H * 86 / 100, H - 4);
                    _ridges.Add(new Ridge(x0, y0, x0 + R(-8, 8), y0 + R(-5, 5), 4, 1300 + R(0, 900)));
                }

                _hasGreatRiver = Chance(75);
            }

            private static Capsule Cap(int ax, int ay, int bx, int by, int r0, int r1) =>
                new Capsule(ax * S + S / 2, ay * S + S / 2, bx * S + S / 2, by * S + S / 2, r0 * S, r1 * S);

            // ---- 2. Land and water --------------------------------------------------------------

            private void ScoreLand(bool withIslands)
            {
                _score ??= new int[N];
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        // Warp the coordinates so the template's straight lines become coastlines.
                        int px = x * S + S / 2 + Signed(Fractal(Sub(5), x, y, 22, 3), 4 * S);
                        int py = y * S + S / 2 + Signed(Fractal(Sub(6), x, y, 22, 3), 4 * S);
                        int cx = Clamp(px / S, 0, W - 1), cy = Clamp(py / S, 0, H - 1);

                        int sea = Math.Min(SeaHalf(cx) - Math.Abs(py - SeaCentre(cx) * S - S / 2), SeaEast(cy) * S - px);
                        int ocean = OceanEdge(cy) * S - px;
                        int land = -Math.Max(sea, ocean) + Signed(Fractal(Sub(7), x, y, 10, 3), 3 * S);

                        int rough = Signed(Fractal(Sub(8), x, y, 6, 2), S * 3 / 2);
                        foreach (var c in _landCapsules) land = Math.Max(land, CapsuleScore(c, px, py) + rough);
                        if (withIslands)
                            foreach (var e in _islands) land = Math.Max(land, EllipseScore(e, px, py) + rough);
                        foreach (var c in _waterCapsules) land = Math.Min(land, -(CapsuleScore(c, px, py) + rough));
                        if (_hasInnerSea) land = Math.Min(land, -(EllipseScore(_innerSea, px, py) + Signed(Fractal(Sub(9), x, y, 9, 2), 3 * S)));
                        _score[y * W + x] = land;
                    }
            }

            private void ThresholdLand()
            {
                _land ??= new bool[N];
                for (int k = 0; k < N; k++) _land[k] = _score[k] > 0;
            }

            private void PlaceIslands()
            {
                var dist = Distances(k => _land[k], k => !_land[k], 30);
                var taken = new List<Ellipse>();

                bool Fits(int cx, int cy, int rx, int ry, int gap)
                {
                    if (cx - rx - 2 < 0 || cy - ry - 2 < 0 || cx + rx + 2 >= W || cy + ry + 2 >= H) return false;
                    if (_land[cy * W + cx] || dist[cy * W + cx] < Math.Max(rx, ry) + gap) return false;
                    foreach (var t in taken)
                    {
                        int dx = Math.Abs(t.Cx / S - cx) - t.Rx / S - rx, dy = Math.Abs(t.Cy / S - cy) - t.Ry / S - ry;
                        if (dx < gap && dy < gap) return false;
                    }
                    return true;
                }
                void Add(int cx, int cy, int rx, int ry)
                {
                    var e = new Ellipse(cx * S + S / 2, cy * S + S / 2, rx * S, ry * S);
                    taken.Add(e);
                    _islands.Add(e);
                }

                // Off the boot's tip (75%).
                if (Chance(75))
                {
                    int rx = R(3, 5), ry = R(2, 4);
                    int cx = _italyTipX + R(-2, 1), cy = _italyTipY + ry + R(3, 5);
                    if (Fits(cx, cy, rx, ry, 1)) Add(cx, cy, rx, ry);
                }
                // A long island closing the archipelago's sea to the south (70%).
                if (Chance(70))
                {
                    int cx = (_greeceTipX + _anatoliaTipX) / 2 + R(-4, 4), cy = _greeceTipY + R(5, 9);
                    int rx = R(6, 9), ry = R(1, 2);
                    for (int t = 0; t < 6 && !Fits(cx, cy, rx, ry, 2); t++) cy++;
                    if (Fits(cx, cy, rx, ry, 2)) Add(cx, cy, rx, ry);
                }
                // An island in the eastern corner (60%).
                if (Chance(60))
                {
                    int cx = SeaEast(_seaMidY) - R(10, 16), cy = _anatoliaY + _anatoliaHalf + R(5, 8);
                    int rx = R(3, 5), ry = R(2, 3);
                    if (Fits(cx, cy, rx, ry, 2)) Add(cx, cy, rx, ry);
                }
                // Two to four big islands in the open western sea.
                int big = R(2, 4);
                for (int i = 0, tries = 0; i < big && tries < 400; tries++)
                {
                    int rx = R(2, 6), ry = R(2, 6);
                    int cx = R(_strait + W * 8 / 100, _italyBaseX + 6), cy = R(H * 25 / 100, H * 75 / 100);
                    if (!Fits(cx, cy, rx, ry, 3)) continue;
                    Add(cx, cy, rx, ry);
                    i++;
                    if (Chance(50)) // a pair, like two islands either side of a strait
                    {
                        int qy = cy + ry + R(3, 4) + 2, qrx = R(2, 4), qry = R(2, 4);
                        if (Fits(cx, qy + qry - 2, qrx, qry, 1)) Add(cx, qy + qry - 2, qrx, qry);
                    }
                }
                // The archipelago between the two eastern peninsulas.
                int small = R(9, 16);
                int x0 = _greeceBaseX + 2, x1 = _anatoliaTipX - 2, y0 = NorthCoast(_greeceBaseX) + 2, y1 = _greeceTipY + 6;
                for (int i = 0, tries = 0; i < small && tries < 600 && x1 > x0 && y1 > y0; tries++)
                {
                    int cx = R(x0, x1), cy = R(y0, y1), rx = R(1, 2), ry = R(1, 2);
                    if (!Fits(cx, cy, rx, ry, 1)) continue;
                    Add(cx, cy, rx, ry);
                    i++;
                }
                // A few scattered islets anywhere in the sea.
                int islets = R(3, 7);
                for (int i = 0, tries = 0; i < islets && tries < 400; tries++)
                {
                    int cx = R(_strait + 6, SeaEast(_seaMidY) - 4), cy = R(NorthCoast(cx) + 2, SouthCoast(cx) - 2);
                    if (!Fits(cx, cy, 1, 1, 2)) continue;
                    Add(cx, cy, 1, 1);
                    i++;
                }
            }

            /// <summary>Marks water as ocean (west of the strait), sea or lake, and carves the straits so every sea joins up.</summary>
            private void ClassifyWater()
            {
                // The ocean edge and the top/bottom rows in the far west are always water; keep the north and
                // south edges solid land elsewhere so the landmasses read as continents running off the map.
                var labels = new int[N];
                var sizes = new List<int>();
                LabelWater(labels, sizes);

                int Comp(int x, int y) => labels[Clamp(y, 0, H - 1) * W + Clamp(x, 0, W - 1)];
                int ocean = Comp(0, _seaMidY);
                int mainSea = FindWater(labels, _italyBaseX - 10, SeaCentre(_italyBaseX - 10));

                if (mainSea > 0 && ocean > 0 && mainSea != ocean)
                {
                    Connect(labels, ocean, mainSea, maxX: _strait + 12);
                    LabelWater(labels, sizes);
                    ocean = Comp(0, _seaMidY);
                    mainSea = FindWater(labels, _italyBaseX - 10, SeaCentre(_italyBaseX - 10));
                }
                if (_hasInnerSea)
                {
                    int inner = FindWater(labels, _innerSea.Cx / S, _innerSea.Cy / S);
                    if (inner > 0 && inner != mainSea)
                    {
                        Connect(labels, inner, mainSea, maxX: W);
                        LabelWater(labels, sizes);
                        mainSea = FindWater(labels, _italyBaseX - 10, SeaCentre(_italyBaseX - 10));
                    }
                }
                // Big water bodies cut off by chance (a bay pinched shut) are joined to the sea; small ones stay lakes.
                for (int pass = 0; pass < 8; pass++)
                {
                    int cut = -1;
                    for (int i = 1; i < sizes.Count; i++)
                        if (i != mainSea && labels.Length > 0 && sizes[i] >= 40 && !Joined(labels, i, mainSea)) { cut = i; break; }
                    if (cut < 0) break;
                    Connect(labels, cut, mainSea, maxX: W);
                    LabelWater(labels, sizes);
                    mainSea = FindWater(labels, _italyBaseX - 10, SeaCentre(_italyBaseX - 10));
                }

                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        int k = y * W + x;
                        if (_land[k]) { Map.TerrainCells[k] = MapTerrain.Plains; continue; }
                        if (labels[k] == mainSea) Map.TerrainCells[k] = x < _strait - 1 || x < OceanEdge(y) + 2 ? MapTerrain.Ocean : MapTerrain.Sea;
                        else Map.TerrainCells[k] = MapTerrain.Lake;
                    }
            }

            private bool Joined(int[] labels, int a, int b) => a == b;

            private int FindWater(int[] labels, int x, int y)
            {
                // The water component nearest to (x, y), searching outwards.
                for (int r = 0; r < Math.Max(W, H); r++)
                    for (int dy = -r; dy <= r; dy++)
                        for (int dx = -r; dx <= r; dx++)
                        {
                            if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                            int nx = x + dx, ny = y + dy;
                            if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
                            int l = labels[ny * W + nx];
                            if (l > 0) return l;
                        }
                return 0;
            }

            /// <summary>Labels 4-connected water components from 1; <paramref name="sizes"/>[label] is the size.</summary>
            private void LabelWater(int[] labels, List<int> sizes)
            {
                Array.Clear(labels, 0, N);
                sizes.Clear();
                sizes.Add(0);
                var q = new Queue<int>();
                for (int s = 0; s < N; s++)
                {
                    if (_land[s] || labels[s] != 0) continue;
                    int id = sizes.Count, count = 0;
                    labels[s] = id;
                    q.Enqueue(s);
                    while (q.Count > 0)
                    {
                        int k = q.Dequeue(); count++;
                        int x = k % W, y = k / W;
                        for (int d = 0; d < 4; d++)
                        {
                            int nx = x + WorldMap.Dx[d], ny = y + WorldMap.Dy[d];
                            if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
                            int nk = ny * W + nx;
                            if (_land[nk] || labels[nk] != 0) continue;
                            labels[nk] = id;
                            q.Enqueue(nk);
                        }
                    }
                    sizes.Add(count);
                }
            }

            /// <summary>Digs the shortest 4-connected channel of land from water body <paramref name="from"/> to <paramref name="to"/>.</summary>
            private void Connect(int[] labels, int from, int to, int maxX)
            {
                var prev = new int[N];
                for (int k = 0; k < N; k++) prev[k] = -2;
                var q = new Queue<int>();
                for (int k = 0; k < N; k++)
                    if (labels[k] == from) { prev[k] = -1; q.Enqueue(k); }
                int hit = -1;
                while (q.Count > 0 && hit < 0)
                {
                    int k = q.Dequeue(), x = k % W, y = k / W;
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = x + WorldMap.Dx[d], ny = y + WorldMap.Dy[d];
                        if (nx < 1 || ny < 1 || nx >= W - 1 || ny >= H - 1 || nx > maxX) continue;
                        int nk = ny * W + nx;
                        if (prev[nk] != -2) continue;
                        prev[nk] = k;
                        if (labels[nk] == to) { hit = nk; break; }
                        q.Enqueue(nk);
                    }
                }
                if (hit < 0) return;
                for (int k = prev[hit]; k >= 0 && labels[k] != from; k = prev[k])
                {
                    _land[k] = false;
                    _score[k] = -1;
                }
            }

            // ---- 3. Elevation -------------------------------------------------------------------

            private void Elevation()
            {
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        int k = y * W + x;
                        if (!_land[k])
                        {
                            int deep = Map.TerrainCells[k] == MapTerrain.Ocean ? 400 : 250;
                            Map.ElevationCells[k] = (short)-(40 + Math.Min(_distLand[k], 12) * deep);
                            continue;
                        }
                        int e = 20 + Math.Min(_distSea[k], 30) * 14 + Signed(Fractal(Sub(30), x, y, 16, 3), 260);
                        e = Math.Max(5, e);
                        int gaps = 45 + (Fractal(Sub(31), x, y, 7, 2) * 80 >> 16); // 45–125%: passes and peaks along a chain
                        int best = 0;
                        foreach (var r in _ridges)
                        {
                            int d = SegmentDistance(x * S, y * S, r.Ax * S, r.Ay * S, r.Bx * S, r.By * S, out _);
                            int wsub = r.Width * S;
                            if (d >= wsub) continue;
                            int c = r.Peak * (wsub - d) / wsub;
                            if (c > best) best = c;
                        }
                        e += best * gaps / 100;
                        // Low coastal strips near the sea.
                        if (_distSea[k] <= 1) e = Math.Min(e, 160 + best / 3);
                        Map.ElevationCells[k] = (short)Clamp(e, 1, 4500);
                    }
            }

            // ---- 4. Rivers and lakes ------------------------------------------------------------

            private void Rivers()
            {
                if (_hasGreatRiver) GreatRiver();
                FlowField();

                // Sources high in the hills and mountains, spread out, each running downhill to the sea.
                var candidates = new List<int>();
                for (int k = 0; k < N; k++)
                {
                    if (!_land[k] || _flow[k] == int.MaxValue) continue;
                    int e = Map.ElevationCells[k], x = k % W, y = k / W;
                    bool high = e >= 900 && _distSea[k] >= 8;
                    bool wetUpland = y < NorthCoast(x) - 6 && e >= 250 && _distSea[k] >= 12; // rain-fed rivers of the north
                    if (high || wetUpland) candidates.Add(k);
                }
                Shuffle(candidates);
                var sources = new List<int>();
                int want = R(20, 28);
                foreach (int k in candidates)
                {
                    if (sources.Count >= want) break;
                    int x = k % W, y = k / W;
                    if (x < 4 || y < 4 || x >= W - 4 || y >= H - 4) continue;
                    bool far = true;
                    foreach (int s in sources)
                    {
                        int dx = s % W - x, dy = s / W - y;
                        if (dx * dx + dy * dy < 16 * 16) { far = false; break; }
                    }
                    if (far) sources.Add(k);
                }
                foreach (int s in sources) TraceRiver(s);
            }

            private int[] _flow; // land cells: noisy cost of the way down to the sea, so rivers meander along valleys

            /// <summary>
            /// The cost of the cheapest way from each land cell down to the sea, where every step costs more on high
            /// ground and by a noise field, so the ways bend like valleys. Rivers follow it downhill.
            /// </summary>
            private void FlowField()
            {
                const int maxStep = 16;
                _flow = new int[N];
                var buckets = new List<int>[maxStep + 1];
                for (int i = 0; i <= maxStep; i++) buckets[i] = new List<int>();
                int pending = 0;
                for (int k = 0; k < N; k++)
                {
                    _flow[k] = int.MaxValue;
                    if (!_land[k] && Map.TerrainCells[k] <= MapTerrain.Sea) { _flow[k] = 0; buckets[0].Add(k); pending++; }
                }
                for (int c = 0; pending > 0; c++)
                {
                    var bucket = buckets[c % (maxStep + 1)];
                    for (int i = 0; i < bucket.Count; i++)
                    {
                        int k = bucket[i];
                        pending--;
                        if (_flow[k] != c) continue;
                        int x = k % W, y = k / W;
                        for (int d = 0; d < 4; d++)
                        {
                            int nx = x + WorldMap.Dx[d], ny = y + WorldMap.Dy[d];
                            if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
                            int nk = ny * W + nx;
                            if (!_land[nk]) continue;
                            int step = 1 + (Fractal(Sub(42), nx, ny, 5, 2) * 9 >> 16) + Math.Min(6, Map.ElevationCells[nk] / 500);
                            int nc = c + step;
                            if (nc >= _flow[nk]) continue;
                            _flow[nk] = nc;
                            buckets[nc % (maxStep + 1)].Add(nk);
                            pending++;
                        }
                    }
                    bucket.Clear();
                }
            }

            /// <summary>Follows the flow field down to the sea, stopping at water or another river.</summary>
            private void TraceRiver(int source)
            {
                var path = new List<int>();
                int k = source;
                for (int guard = 0; guard < N; guard++)
                {
                    if (Map.RiverCells[k] != 0) break; // joined another river
                    path.Add(k);
                    int x = k % W, y = k / W, best = -1, bestDir = 0, bestFlow = _flow[k];
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = x + WorldMap.Dx[d], ny = y + WorldMap.Dy[d];
                        if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
                        int nk = ny * W + nx;
                        if (_flow[nk] < bestFlow) { bestFlow = _flow[nk]; best = nk; bestDir = d + 1; }
                    }
                    if (best < 0) { path.Clear(); break; }
                    Map.RiverCells[k] = (byte)bestDir;
                    if (!_land[best]) break;
                    k = best;
                }
                if (path.Count < 8) // too short to matter: undo
                    foreach (int p in path) Map.RiverCells[p] = 0;
            }

            /// <summary>A long river from the southern desert north to the sea, with a delta of wetland at its mouth.</summary>
            private void GreatRiver()
            {
                int east = SeaEast(_seaMidY);
                int x0 = east - R(10, 24);
                int y = H - 1, prevX = x0, water = -1;
                var cells = new List<int>();
                while (y > 0 && water < 0)
                {
                    int k = y * W + prevX;           // the step up from the row below
                    if (!_land[k]) { water = k; break; }
                    cells.Add(k);
                    // Then sideways along this row, so the course stays 4-connected.
                    int tx = x0 + Signed(Noise1(Sub(41), y, 18), 5);
                    while (prevX != tx && water < 0)
                    {
                        int kk = k + Math.Sign(tx - prevX);
                        if (!_land[kk]) water = kk; else { prevX += Math.Sign(tx - prevX); k = kk; cells.Add(kk); }
                    }
                    y--;
                }
                if (water < 0) { cells.Clear(); return; } // never reached the sea: no great river on this map
                // Flow directions along the course.
                for (int i = 0; i < cells.Count; i++)
                {
                    int k = cells[i], next = i + 1 < cells.Count ? cells[i + 1] : water;
                    int dx = next % W - k % W, dy = next / W - k / W;
                    Map.RiverCells[k] = (byte)(dy < 0 ? 1 : dx > 0 ? 2 : dy > 0 ? 3 : 4);
                }
                // The delta: low wetland fanning out by the mouth.
                if (cells.Count > 0)
                {
                    int mouth = cells[cells.Count - 1];
                    int mx = mouth % W, my = mouth / W;
                    for (int dy = 0; dy <= 6; dy++)
                        for (int dx = -dy - 1; dx <= dy + 1; dx++)
                        {
                            int nx = mx + dx, ny = my + dy;
                            if (nx < 0 || ny >= H || nx >= W) continue;
                            int nk = ny * W + nx;
                            if (_land[nk]) _delta.Add(nk);
                        }
                }
                foreach (int k in cells) _greatRiver.Add(k);
            }

            private readonly HashSet<int> _delta = new HashSet<int>();
            private readonly HashSet<int> _greatRiver = new HashSet<int>();

            private void Lakes()
            {
                int want = R(1, 3);
                for (int i = 0, tries = 0; i < want && tries < 300; tries++)
                {
                    int x = R(_strait + 4, W - 8), y = R(4, H - 5);
                    if (y > NorthCoast(x) - 4) continue; // lakes in the wetter north only
                    int k = y * W + x;
                    if (!_land[k] || _distSea[k] < 6 || Map.ElevationCells[k] > 600 || Map.RiverCells[k] != 0) continue;
                    int r = R(1, 2);
                    bool ok = true;
                    for (int dy = -r - 1; dy <= r + 1 && ok; dy++)
                        for (int dx = -r - 1; dx <= r + 1 && ok; dx++)
                        {
                            int nk = (y + dy) * W + x + dx;
                            if (!_land[nk] || Map.RiverCells[nk] != 0) ok = false;
                        }
                    if (!ok) continue;
                    for (int dy = -r; dy <= r; dy++)
                        for (int dx = -r; dx <= r; dx++)
                        {
                            if (dx * dx + dy * dy > r * r + 1) continue;
                            int nk = (y + dy) * W + x + dx;
                            _land[nk] = false;
                            Map.TerrainCells[nk] = MapTerrain.Lake;
                            Map.ElevationCells[nk] = (short)-30;
                        }
                    i++;
                }
            }

            // ---- 5. Climate, land cover and fertility --------------------------------------------

            private void Climate()
            {
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        int k = y * W + x;
                        int elev = Math.Max(0, (int)Map.ElevationCells[k]);
                        int temp = 12 + y * 72 / H - elev / 55 + Signed(Fractal(Sub(50), x, y, 24, 2), 4);
                        Map.TemperatureCells[k] = (byte)Clamp(temp, 0, 100);
                        if (!_land[k]) { Map.MoistureCells[k] = 100; continue; }

                        int ds = _distSea[k];
                        int m = 80 - y * 50 / H;                             // wet north, dry south
                        if (y > SouthCoast(x) - 2) m -= Math.Min(ds, 30) * 2; // the southern landmass dries inland
                        if (x > SeaEast(y) + 4 && y > _anatoliaY + _anatoliaHalf) m -= Math.Min(x - SeaEast(y), 30); // and so does the far east
                        if (ds <= 2) m += 8; else if (ds <= 6) m += 4;
                        if (x < W * 25 / 100 && y < SeaCentre(x)) m += 6;    // ocean winds in the north-west
                        if (elev >= HillHeight) m += 8;
                        m += Signed(Fractal(Sub(51), x, y, 14, 3), 12);
                        Map.MoistureCells[k] = (byte)Clamp(m, 0, 100);
                    }

                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        int k = y * W + x;
                        if (!_land[k]) continue;
                        int elev = Map.ElevationCells[k], m = Map.MoistureCells[k], t = Map.TemperatureCells[k];
                        bool river = Map.RiverCells[k] != 0 || NextToRiver(x, y);
                        int forestNoise = Fractal(Sub(52), x, y, 9, 2);
                        MapTerrain c;
                        if (elev >= MountainHeight) c = MapTerrain.Mountains;
                        else if (elev >= HillHeight) c = m >= 62 && forestNoise > 30000 ? MapTerrain.Forest : MapTerrain.Hills;
                        else if (_delta.Contains(k) || (elev < 90 && river && m >= 40 && forestNoise > 47000)) c = MapTerrain.Wetland;
                        else if (m < 22) c = river ? MapTerrain.Plains : MapTerrain.Desert;
                        else if (m < 38) c = t >= 55 ? MapTerrain.Scrub : MapTerrain.Grassland;
                        else if (m >= 58 && forestNoise > 33000) c = MapTerrain.Forest;
                        else if (elev < 330 || river) c = t >= 64 && _distSea[k] <= 4 && !river ? MapTerrain.Scrub : MapTerrain.Plains;
                        else c = MapTerrain.Grassland;
                        Map.TerrainCells[k] = c;

                        int f = c switch
                        {
                            MapTerrain.Plains => 68,
                            MapTerrain.Grassland => 50,
                            MapTerrain.Forest => 42,
                            MapTerrain.Scrub => 34,
                            MapTerrain.Wetland => 45,
                            MapTerrain.Hills => 30,
                            MapTerrain.Desert => 4,
                            _ => 3,
                        };
                        if (river) f += m < 30 ? 45 : 22;
                        if (_greatRiver.Contains(k) || _delta.Contains(k)) f += 15;
                        f += Signed(Fractal(Sub(53), x, y, 8, 2), 10);
                        Map.FertilityCells[k] = (byte)Clamp(f, 0, 100);
                    }
            }

            private bool NextToRiver(int x, int y)
            {
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + WorldMap.Dx[d], ny = y + WorldMap.Dy[d];
                    if (Map.InBounds(nx, ny) && Map.RiverCells[ny * W + nx] != 0) return true;
                }
                return false;
            }

            // ---- 6. Regions ---------------------------------------------------------------------

            private void Regions()
            {
                // Seeds spread over the land, at least one on every island big enough to hold a city.
                var seeds = new List<int>();
                var cells = new List<int>();
                for (int k = 0; k < N; k++) if (_land[k] && Map.TerrainCells[k] != MapTerrain.Mountains) cells.Add(k);
                Shuffle(cells);
                foreach (int k in cells)
                {
                    int x = k % W, y = k / W;
                    // Regions are about 150 km across where people can farm and twice that in desert.
                    int spacing = Map.MoistureCells[k] < 22 ? 34 : 19;
                    bool far = true;
                    foreach (int s in seeds)
                    {
                        int dx = s % W - x, dy = s / W - y;
                        int sp = Math.Max(spacing, Map.MoistureCells[s] < 22 ? 34 : 19);
                        if (dx * dx + dy * dy < sp * sp) { far = false; break; }
                    }
                    if (far) seeds.Add(k);
                }
                var island = LandComponents(out var islandSizes);
                var seeded = new bool[islandSizes.Count];
                foreach (int s in seeds) seeded[island[s]] = true;
                for (int k = 0; k < N; k++)
                {
                    int c = island[k];
                    if (c > 0 && !seeded[c] && islandSizes[c] >= 10 && Map.TerrainCells[k] != MapTerrain.Mountains)
                    {
                        seeds.Add(k);
                        seeded[c] = true;
                    }
                }

                // Grow regions over land, slowed by mountains and hills, so ranges tend to become borders.
                var cost = new int[N];
                for (int k = 0; k < N; k++) cost[k] = int.MaxValue;
                var buckets = new List<int>[8];
                for (int i = 0; i < buckets.Length; i++) buckets[i] = new List<int>();
                for (int i = 0; i < seeds.Count; i++)
                {
                    Map.RegionCells[seeds[i]] = (ushort)(i + 1);
                    cost[seeds[i]] = 0;
                    buckets[0].Add(seeds[i]);
                }
                int pending = seeds.Count;
                for (int c = 0; pending > 0; c++)
                {
                    var bucket = buckets[c & 7];
                    for (int i = 0; i < bucket.Count; i++)
                    {
                        int k = bucket[i];
                        pending--;
                        if (cost[k] != c) continue;
                        int x = k % W, y = k / W;
                        for (int d = 0; d < 4; d++)
                        {
                            int nx = x + WorldMap.Dx[d], ny = y + WorldMap.Dy[d];
                            if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
                            int nk = ny * W + nx;
                            if (!_land[nk]) continue;
                            var t = Map.TerrainCells[nk];
                            int step = t == MapTerrain.Mountains ? 5 : t == MapTerrain.Hills ? 2 : 1;
                            int nc = c + step;
                            if (nc >= cost[nk]) continue;
                            cost[nk] = nc;
                            Map.RegionCells[nk] = Map.RegionCells[k];
                            buckets[nc & 7].Add(nk);
                            pending++;
                        }
                    }
                    bucket.Clear();
                }

                // Islets too small for a city join the nearest region across the water.
                var q = new Queue<int>();
                var near = new ushort[N];
                for (int k = 0; k < N; k++) if (Map.RegionCells[k] != 0) { near[k] = Map.RegionCells[k]; q.Enqueue(k); }
                while (q.Count > 0)
                {
                    int k = q.Dequeue(), x = k % W, y = k / W;
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = x + WorldMap.Dx[d], ny = y + WorldMap.Dy[d];
                        if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
                        int nk = ny * W + nx;
                        if (near[nk] != 0) continue;
                        near[nk] = near[k];
                        if (_land[nk]) Map.RegionCells[nk] = near[k];
                        q.Enqueue(nk);
                    }
                }

                for (int i = 0; i < seeds.Count; i++) Map.RegionList.Add(new MapRegion { Id = i + 1 });
                SummariseRegions();
            }

            private void SummariseRegions()
            {
                int n = Map.RegionList.Count;
                var cover = new int[n + 1, 11];
                var sumF = new long[n + 1]; var sumT = new long[n + 1]; var sumM = new long[n + 1];
                var count = new int[n + 1]; var high = new int[n + 1];
                var coastal = new bool[n + 1]; var river = new bool[n + 1];
                var bestSeat = new int[n + 1]; var bestScore = new int[n + 1];
                for (int i = 0; i <= n; i++) { bestSeat[i] = -1; bestScore[i] = int.MinValue; }
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        int k = y * W + x, r = Map.RegionCells[k];
                        if (r == 0 || !_land[k]) continue;
                        var t = Map.TerrainCells[k];
                        cover[r, (int)t]++;
                        count[r]++;
                        sumF[r] += Map.FertilityCells[k]; sumT[r] += Map.TemperatureCells[k]; sumM[r] += Map.MoistureCells[k];
                        if (t == MapTerrain.Hills || t == MapTerrain.Mountains) high[r]++;
                        bool coast = Map.IsCoast(x, y), riv = Map.RiverCells[k] != 0;
                        if (coast) coastal[r] = true;
                        if (riv) river[r] = true;
                        if (t == MapTerrain.Mountains) continue;
                        int score = Map.FertilityCells[k] + (coast ? 30 : 0) + (riv ? 25 : 0) - Map.ElevationCells[k] / 40
                            + (int)(StableHash.Combine(Sub(60), (ulong)k) & 15);
                        if (score > bestScore[r]) { bestScore[r] = score; bestSeat[r] = k; }
                    }
                for (int r = 1; r <= n; r++)
                {
                    var reg = Map.RegionList[r - 1];
                    int c = Math.Max(1, count[r]);
                    reg.Cells = count[r];
                    reg.Fertility = (int)(sumF[r] / c); reg.Temperature = (int)(sumT[r] / c); reg.Moisture = (int)(sumM[r] / c);
                    reg.Highlands = high[r] * 100 / c;
                    reg.Coastal = coastal[r]; reg.HasRiver = river[r];
                    int bestT = (int)MapTerrain.Plains;
                    for (int t = (int)MapTerrain.Plains; t <= (int)MapTerrain.Wetland; t++) if (cover[r, t] > cover[r, bestT]) bestT = t;
                    reg.MainTerrain = (MapTerrain)bestT;
                    int seat = bestSeat[r] >= 0 ? bestSeat[r] : FirstCell(r);
                    reg.Seat = new TileCoord(seat % W, seat / W);
                }
            }

            private int FirstCell(int region)
            {
                for (int k = 0; k < N; k++) if (Map.RegionCells[k] == region) return k;
                return 0;
            }

            private int[] LandComponents(out List<int> sizes)
            {
                var labels = new int[N];
                sizes = new List<int> { 0 };
                var q = new Queue<int>();
                for (int s = 0; s < N; s++)
                {
                    if (!_land[s] || labels[s] != 0) continue;
                    int id = sizes.Count, count = 0;
                    labels[s] = id; q.Enqueue(s);
                    while (q.Count > 0)
                    {
                        int k = q.Dequeue(); count++;
                        int x = k % W, y = k / W;
                        for (int d = 0; d < 4; d++)
                        {
                            int nx = x + WorldMap.Dx[d], ny = y + WorldMap.Dy[d];
                            if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
                            int nk = ny * W + nx;
                            if (!_land[nk] || labels[nk] != 0) continue;
                            labels[nk] = id; q.Enqueue(nk);
                        }
                    }
                    sizes.Add(count);
                }
                return labels;
            }

            // ---- 7. The player's settlement ------------------------------------------------------

            /// <summary>
            /// Puts the player's settlement on a cell that fits the local map: on the sea coast if the local map has
            /// a coast, on a river if it has one, preferring fertile lowland on the mainland around the sea's middle.
            /// The player's region's seat moves there.
            /// </summary>
            private void PlacePlayer(TerrainLayout local)
            {
                bool wantCoast = (local & TerrainLayout.Coast) != 0, wantRiver = (local & TerrainLayout.River) != 0;
                var island = LandComponents(out var sizes);
                int mainland = 1;
                for (int i = 2; i < sizes.Count; i++) if (sizes[i] > sizes[mainland]) mainland = i;

                int best = -1, bestScore = int.MinValue;
                for (int y = 2; y < H - 2; y++)
                    for (int x = W * 15 / 100; x < W * 80 / 100; x++)
                    {
                        int k = y * W + x;
                        if (!_land[k]) continue;
                        var t = Map.TerrainCells[k];
                        if (t == MapTerrain.Mountains || t == MapTerrain.Desert || t == MapTerrain.Wetland) continue;
                        bool coast = Map.IsCoast(x, y), river = Map.RiverCells[k] != 0;
                        int score = Map.FertilityCells[k] + (int)(StableHash.Combine(Sub(70), (ulong)k) & 63);
                        if (coast != wantCoast) score -= 200;
                        if (river != wantRiver) score -= 200;
                        if (island[k] != mainland) score -= 60;
                        if (Map.MoistureCells[k] < 40) score -= 70; // a green start, like the local map's grass and forest
                        if (score > bestScore) { bestScore = score; best = k; }
                    }
                if (best < 0) best = Map.RegionList.Count > 0 ? Map.RegionList[0].Seat.Y * W + Map.RegionList[0].Seat.X : 0;
                Map.PlayerSite = new TileCoord(best % W, best / W);
                var reg = Map.RegionAt(best % W, best / W);
                if (reg != null)
                {
                    reg.IsPlayer = true;
                    reg.Seat = Map.PlayerSite;
                }
            }

            // ---- 8. Names -------------------------------------------------------------------------

            private static readonly string[] Onsets = { "", "", "b", "c", "d", "g", "l", "m", "n", "p", "r", "s", "t", "v", "th", "ph", "tr", "c", "s", "h", "z", "l", "m", "t" };
            private static readonly string[] Vowels = { "a", "a", "e", "i", "o", "u", "a", "e", "o", "i", "ae", "ia", "au", "y" };
            private static readonly string[] Codas = { "n", "r", "s", "l", "nt", "st", "m", "x", "rn", "n", "r", "s" };
            private static readonly string[] CityEnds = { "um", "a", "os", "is", "on", "ae", "ium", "", "ia", "a", "eia", "ara", "us", "polis" };
            private static readonly string[] RegionEnds = { "ia", "ica", "ene", "is", "itis", "ania", "aea", "onia", "ria" };

            private void Names()
            {
                var rng = new Pcg32(StableHash.Combine(_gen, 80), RandomStreams.WorldMap);
                var used = new HashSet<string>();
                foreach (var reg in Map.RegionList)
                {
                    // Every land and city name is different from every other.
                    string city, land;
                    do
                    {
                        string root = Root(rng);
                        city = Capital(Join(root, CityEnds[rng.NextInt(CityEnds.Length)]));
                        land = Capital(Join(root, RegionEnds[rng.NextInt(RegionEnds.Length)]));
                    } while (city == land || used.Contains(city) || used.Contains(land));
                    used.Add(city);
                    used.Add(land);
                    reg.CityName = city;
                    reg.Name = land;
                }
            }

            private static string Root(Pcg32 rng)
            {
                int syll = rng.NextInt(100) < 65 ? 2 : 1;
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < syll; i++)
                {
                    sb.Append(Onsets[rng.NextInt(Onsets.Length)]);
                    sb.Append(Vowels[rng.NextInt(Vowels.Length)]);
                    if (rng.NextInt(100) < (i < syll - 1 ? 45 : 60)) sb.Append(Codas[rng.NextInt(Codas.Length)]);
                }
                string s = sb.ToString();
                if (s.Length > 7) s = s.Substring(0, 7);
                return s.Length < 3 ? s + "r" + Vowels[rng.NextInt(5)] + "n" : s;
            }

            /// <summary>Joins a root and an ending, dropping a doubled vowel ("Tarsa" + "ia" → "Tarsia").</summary>
            private static string Join(string root, string end)
            {
                if (end.Length == 0) return root;
                while (root.Length > 2 && IsVowel(root[root.Length - 1]) && IsVowel(end[0])) root = root.Substring(0, root.Length - 1);
                return root + end;
            }

            private static bool IsVowel(char c) => "aeiouy".IndexOf(c) >= 0;
            private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

            // ---- Helpers --------------------------------------------------------------------------

            private void Shuffle(List<int> list)
            {
                for (int i = list.Count - 1; i > 0; i--)
                {
                    int j = _rng.NextInt(i + 1);
                    (list[i], list[j]) = (list[j], list[i]);
                }
            }

            /// <summary>4-neighbour steps from the nearest source cell, through cells that pass, capped.</summary>
            private int[] Distances(Func<int, bool> source, Func<int, bool> through, int cap)
            {
                var dist = new int[N];
                var q = new Queue<int>();
                for (int k = 0; k < N; k++)
                {
                    if (source(k)) { dist[k] = 0; q.Enqueue(k); }
                    else dist[k] = cap;
                }
                while (q.Count > 0)
                {
                    int k = q.Dequeue(), x = k % W, y = k / W, d = dist[k] + 1;
                    if (d >= cap) continue;
                    for (int i = 0; i < 4; i++)
                    {
                        int nx = x + WorldMap.Dx[i], ny = y + WorldMap.Dy[i];
                        if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
                        int nk = ny * W + nx;
                        if (dist[nk] <= d || !through(nk)) continue;
                        dist[nk] = d;
                        q.Enqueue(nk);
                    }
                }
                return dist;
            }
        }

        // ---- Integer geometry and noise -----------------------------------------------------------

        /// <summary>Positive inside the capsule (tapering from R0 at A to R1 at B), in sub units.</summary>
        private static int CapsuleScore(Capsule c, int px, int py)
        {
            int d = SegmentDistance(px, py, c.Ax, c.Ay, c.Bx, c.By, out int t);
            int r = c.R0 + (int)((long)(c.R1 - c.R0) * t >> 16);
            return r - d;
        }

        /// <summary>Roughly the distance inside the ellipse's edge, in sub units (positive inside).</summary>
        private static int EllipseScore(Ellipse e, int px, int py)
        {
            long dx = px - e.Cx, dy = py - e.Cy;
            long n = ISqrt(dx * dx * e.Ry * e.Ry + dy * dy * e.Rx * e.Rx);
            long rr = (long)e.Rx * e.Ry;
            return (int)((rr - n) * 2 / Math.Max(1, e.Rx + e.Ry));
        }

        /// <summary>Distance from P to segment AB; <paramref name="t"/> is the position along it in Q16 (0 at A, 65536 at B).</summary>
        private static int SegmentDistance(int px, int py, int ax, int ay, int bx, int by, out int t)
        {
            long dx = bx - ax, dy = by - ay, len2 = dx * dx + dy * dy;
            long dot = (long)(px - ax) * dx + (long)(py - ay) * dy;
            if (len2 == 0 || dot <= 0) { t = 0; return (int)ISqrt((long)(px - ax) * (px - ax) + (long)(py - ay) * (py - ay)); }
            if (dot >= len2) { t = 65536; return (int)ISqrt((long)(px - bx) * (px - bx) + (long)(py - by) * (py - by)); }
            t = (int)(dot * 65536 / len2);
            long qx = ax + dx * dot / len2, qy = ay + dy * dot / len2;
            return (int)ISqrt((px - qx) * (px - qx) + (py - qy) * (py - qy));
        }

        internal static long ISqrt(long v)
        {
            if (v <= 0) return 0;
            long r = (long)Math.Sqrt(v); // corrected below, so the result is exact on every platform
            while (r * r > v) r--;
            while ((r + 1) * (r + 1) <= v) r++;
            return r;
        }

        private static int Noise1(ulong seed, int x, int cell) => TerrainGenerator.Noise(seed, x, 0, cell);
        private static int Fractal(ulong seed, int x, int y, int cell, int octaves) => TerrainGenerator.Fractal(seed, x, y, cell, octaves);
        private static int Signed(int noise, int amp) => (int)(((long)noise - 32768) * amp / 32768);
        private static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;
    }
}
