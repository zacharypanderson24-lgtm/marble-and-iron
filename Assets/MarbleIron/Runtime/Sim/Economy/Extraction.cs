using System;
using System.Collections.Generic;
using MarbleIron.Sim.Buildings;

namespace MarbleIron.Sim.Economy
{
    /// <summary>
    /// Mines and quarries dig deposits into the stockpile every day (D27).
    /// <list type="bullet">
    /// <item>A <b>mine</b> with a road beside it digs ore (iron, copper, gold) from every ore tile in the
    /// 16×16 square round it, mountain tiles included. No zone is needed: mountains can't be zoned.</item>
    /// <item>A <b>quarry</b> with a road beside it digs stone, marble, clay and salt from the quarry
    /// ground the player zoned inside its 16×16 square (D25), on tiles with nothing built on them.</item>
    /// </list>
    /// Each site digs every kind it can reach at that kind's daily rate, from the first tile of that kind
    /// in its square, until the tile is empty. PROVISIONAL: fixed rates with no workers or tools yet;
    /// jobs come with population, carrying goods to storage with 1.8.
    /// </summary>
    public sealed class Extraction
    {
        /// <summary>PROVISIONAL: workers a mine or quarry will employ once jobs are filled. Output doesn't depend on it yet.</summary>
        public const int WorkersPerSite = 8;

        private readonly World _world;
        private readonly int[] _lastDay = new int[256];
        private readonly int[] _today = new int[256];

        public Extraction(World world) { _world = world ?? throw new ArgumentNullException(nameof(world)); }

        public static void Register(Simulation sim)
        {
            if (sim.World.Extraction == null) return;
            sim.Scheduler.Daily("extraction", w => w.Extraction.Daily());
        }

        /// <summary>PROVISIONAL units a day one site digs of each kind (guesses: rarer and harder kinds come slower).</summary>
        public static int DailyRate(ResourceKind kind) => kind switch
        {
            ResourceKind.Iron => 4,
            ResourceKind.Copper => 3,
            ResourceKind.Gold => 1,
            ResourceKind.Stone => 6,
            ResourceKind.Marble => 3,
            ResourceKind.Clay => 5,
            ResourceKind.Salt => 4,
            _ => 0,
        };

        public static bool IsMine(BuildingType t) =>
            t != null && t.Id.IndexOf("Mine", StringComparison.Ordinal) >= 0 && t.Id.IndexOf("MinePatch", StringComparison.Ordinal) < 0;

        public static bool IsQuarry(BuildingType t) => Farmland.IsQuarry(t);

        /// <summary>Units of a kind dug on the last day simulated, across all sites.</summary>
        public int LastDayOutput(ResourceKind kind) => _lastDay[(int)kind];

        /// <summary>Whether a mine or quarry could dig this tile: inside its square, the right kind, and (for quarries) zoned and free.</summary>
        public bool Reaches(Building site, int x, int y)
        {
            var deposits = _world.Deposits;
            if (!Farmland.InWorkArea(site, x, y) || !deposits.InBounds(x, y)) return false;
            var kind = deposits.KindAt(x, y);
            if (IsMine(site.Type)) return kind.IsOre();
            if (!IsQuarry(site.Type) || !kind.IsQuarried()) return false;
            return _world.Zones.At(x, y) == ZoneKind.QuarryArea && _world.Buildings.At(x, y) == null && !_world.Roads.Has(x, y);
        }

        /// <summary>The units a day this site digs of each kind it reaches right now (empty if it has no road or nothing to dig).</summary>
        public Dictionary<ResourceKind, int> SiteOutput(Building site)
        {
            var result = new Dictionary<ResourceKind, int>();
            if (!IsWorking(site)) return result;
            ForEachReachable(site, (kind, x, y) => { if (!result.ContainsKey(kind)) result[kind] = DailyRate(kind); });
            return result;
        }

        /// <summary>A mine or quarry with a road beside it.</summary>
        public bool IsWorking(Building site) =>
            (IsMine(site.Type) || IsQuarry(site.Type)) && _world.Farmland.HasRoad(site);

        public void Daily()
        {
            Array.Clear(_today, 0, _today.Length);
            var taken = new bool[256];
            foreach (var site in _world.Buildings.All)
            {
                if (!IsWorking(site)) continue;
                if (_world.Army != null && !_world.Army.Works(site.Id, _world.Date.Day)) continue;   // men away under arms (D33)
                Array.Clear(taken, 0, taken.Length);
                ForEachReachable(site, (kind, x, y) =>
                {
                    if (taken[(int)kind]) return;
                    taken[(int)kind] = true;
                    int rate = _world.Court != null ? _world.Court.Output(DailyRate(kind), site.Id) : DailyRate(kind);   // Steward (D42)
                    int got = _world.Deposits.Dig(x, y, Math.Min(rate, _world.Stockpile.Room(kind)));   // a full store stops the digging (D38)
                    if (got > 0) { _world.Stockpile.Add(kind, got); _today[(int)kind] += got; }
                });
            }
            Array.Copy(_today, _lastDay, _today.Length);
        }

        /// <summary>Visits the reachable tiles of the site in a fixed order (row by row), so digging is deterministic.</summary>
        private void ForEachReachable(Building site, Action<ResourceKind, int, int> visit)
        {
            int x0 = site.Origin.X + site.Footprint / 2 - Farmland.WorkArea / 2;
            int y0 = site.Origin.Y + site.Footprint / 2 - Farmland.WorkArea / 2;
            for (int y = y0; y < y0 + Farmland.WorkArea; y++)
                for (int x = x0; x < x0 + Farmland.WorkArea; x++)
                    if (Reaches(site, x, y)) visit(_world.Deposits.KindAt(x, y), x, y);
        }
    }
}
