using System;
using MarbleIron.Core;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim.Economy
{
    /// <summary>
    /// Lumberyards fell trees into lumber (D29). A lumberyard with a road touching it fells the nearest tree
    /// in the 16×16 square round it (the same square as farms, quarries and mines, D25), one tree every
    /// <see cref="DaysPerTree"/> days, and each tree gives <see cref="LumberPerTree"/> lumber. Felled ground
    /// grows back slowly if nothing is built on it: once a month each felled tile that is still free has a
    /// 1-in-<see cref="RegrowthOdds"/> chance of a new tree, up to the trees it had before.
    /// PROVISIONAL: all numbers are first guesses; no workers until 1.7.
    /// </summary>
    public sealed class Forestry
    {
        public const int LumberPerTree = 10;
        public const int DaysPerTree = 2;
        public const int RegrowthOdds = 4;

        private readonly World _world;
        private readonly Pcg32 _rng;
        private readonly byte[] _felledFrom;   // trees the tile had before felling started; 0 = never felled
        private readonly int[] _lastDay = new int[256];

        public Forestry(World world)
        {
            _world = world ?? throw new ArgumentNullException(nameof(world));
            _rng = world.Random(RandomStreams.Forestry);
            _felledFrom = new byte[world.Terrain.Width * world.Terrain.Height];
        }

        public static void Register(Simulation sim)
        {
            if (sim.World.Forestry == null) return;
            sim.Scheduler.Daily("felling", w => w.Forestry.Daily(w.Date.Day));
            sim.Scheduler.Monthly("regrowth", w => w.Forestry.Regrow());
        }

        public static bool IsLumberyard(BuildingType t) =>
            t != null && (t.Id.IndexOf("Lumberyard", StringComparison.Ordinal) >= 0 || t.Id.IndexOf("LumberCamp", StringComparison.Ordinal) >= 0);

        /// <summary>A lumberyard with a road beside it.</summary>
        public bool IsWorking(Building b) => IsLumberyard(b.Type) && _world.Usable(b);

        /// <summary>Lumber felled on the last day simulated, across all lumberyards.</summary>
        public int LastDayOutput(ResourceKind kind) => _lastDay[(int)kind];

        /// <summary>Trees still standing in a lumberyard's square that it can fell.</summary>
        public int TreesInReach(Building yard)
        {
            int n = 0;
            ForSquare(yard, (x, y) => { if (CanFell(x, y)) n += _world.Terrain.Trees(x, y); });
            return n;
        }

        /// <summary>Lumber a day a working lumberyard brings in on average (0 if it has no road or no trees).</summary>
        public int DailyOutput(Building yard) => IsWorking(yard) && TreesInReach(yard) > 0 ? LumberPerTree / DaysPerTree : 0;

        private bool CanFell(int x, int y) =>
            _world.Terrain.Trees(x, y) > 0 && _world.Buildings.At(x, y) == null && !_world.Roads.Has(x, y);

        public void Daily(int day)
        {
            _lastDay[(int)ResourceKind.Lumber] = 0;
            if (day % DaysPerTree != 0) return;
            var map = _world.Terrain;
            foreach (var yard in _world.Buildings.All)
            {
                if (!IsWorking(yard)) continue;
                if (_world.Stockpile.Room(ResourceKind.Lumber) < LumberPerTree) break;   // woodyards full (D38)
                if (_world.Jobs != null && !_world.Jobs.Works(yard, day / DaysPerTree)) continue;   // fells as often as it has hands (D53, D33)
                // Nearest tree to the yard's centre; ties go to the first in row order, so felling is deterministic.
                int cx2 = yard.Origin.X * 2 + yard.Footprint, cy2 = yard.Origin.Y * 2 + yard.Footprint;
                int bestX = -1, bestY = -1, bestD = int.MaxValue;
                ForSquare(yard, (x, y) =>
                {
                    if (!CanFell(x, y)) return;
                    int dx = x * 2 + 1 - cx2, dy = y * 2 + 1 - cy2, d = dx * dx + dy * dy;
                    if (d < bestD) { bestD = d; bestX = x; bestY = y; }
                });
                if (bestX < 0) continue;
                int i = bestY * map.Width + bestX;
                if (_felledFrom[i] == 0) _felledFrom[i] = (byte)map.Trees(bestX, bestY);
                map.SetTrees(bestX, bestY, map.Trees(bestX, bestY) - 1);
                map.Touch(bestX, bestY);
                int lumber = _world.Court != null ? _world.Court.Output(LumberPerTree, yard.Id) : LumberPerTree;   // Steward (D42)
                _world.Stockpile.Add(ResourceKind.Lumber, lumber);
                _lastDay[(int)ResourceKind.Lumber] += lumber;
            }
        }

        /// <summary>Monthly: felled tiles nothing was built on grow a tree back now and then.</summary>
        public void Regrow()
        {
            var map = _world.Terrain;
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                {
                    int i = y * map.Width + x;
                    if (_felledFrom[i] == 0) continue;
                    if (_world.Buildings.At(x, y) != null || _world.Roads.Has(x, y) || _world.Zones.At(x, y) != ZoneKind.None)
                    {
                        _felledFrom[i] = 0;   // built on or zoned: the wood is gone for good
                        continue;
                    }
                    int trees = map.Trees(x, y);
                    if (trees >= _felledFrom[i]) { _felledFrom[i] = 0; continue; }
                    if (_rng.NextInt(RegrowthOdds) != 0) continue;
                    map.SetTrees(x, y, trees + 1);
                    map.Touch(x, y);
                }
        }

        private void ForSquare(Building b, Action<int, int> visit)
        {
            int x0 = b.Origin.X + b.Footprint / 2 - Farmland.WorkArea / 2, y0 = b.Origin.Y + b.Footprint / 2 - Farmland.WorkArea / 2;
            for (int y = y0; y < y0 + Farmland.WorkArea; y++)
                for (int x = x0; x < x0 + Farmland.WorkArea; x++)
                    if (_world.Terrain.InBounds(x, y)) visit(x, y);
        }
    }
}
