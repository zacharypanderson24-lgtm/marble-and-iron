using System;
using MarbleIron.Sim.Buildings;

namespace MarbleIron.Sim.Economy
{
    /// <summary>The four kinds of store (D38): each resource is kept in one of them.</summary>
    public enum StorageKind : byte { Food = 0, Wood = 1, Stone = 2, Metal = 3 }

    /// <summary>
    /// How much the settlement can keep (D38). Every resource belongs to one of four kinds of store: food
    /// (and salt, which preserves it) in granaries, lumber and planks in woodyards, stone, marble and clay in
    /// stoneyards, ore and metal in strongrooms. The settlement itself keeps a little of each
    /// (<see cref="BaseCapacity"/>); each storage building with a road adds its share. When a store is full,
    /// mines, quarries, lumberyards and workshops stop rather than waste what they would make, and harvests,
    /// herds and catches beyond the room left are lost.
    /// PROVISIONAL: every number is a first guess. The ind_2x2_Warehouse counts as a strongroom until the
    /// strongroom model exists.
    /// </summary>
    public sealed class Storage
    {
        private readonly World _world;
        private readonly int[] _capacity = new int[4];
        private int _buildingRev = -1, _roadRev = -1;

        public static readonly StorageKind[] Kinds = { StorageKind.Food, StorageKind.Wood, StorageKind.Stone, StorageKind.Metal };

        public Storage(World world)
        {
            _world = world ?? throw new ArgumentNullException(nameof(world));
            world.Stockpile.RoomFor = k => Capacity(KindOf(k)) - Used(KindOf(k));
        }

        /// <summary>Which store a resource goes in.</summary>
        public static StorageKind KindOf(ResourceKind k)
        {
            if (k == ResourceKind.Lumber || k == ResourceKind.Planks) return StorageKind.Wood;
            if (k == ResourceKind.Stone || k == ResourceKind.Marble || k == ResourceKind.Clay) return StorageKind.Stone;
            if (k.IsOre() || k == ResourceKind.IronMetal || k == ResourceKind.CopperMetal || k == ResourceKind.GoldMetal) return StorageKind.Metal;
            return StorageKind.Food;   // food, farm goods and salt
        }

        public static string Name(StorageKind s) => s switch
        {
            StorageKind.Food => "Food",
            StorageKind.Wood => "Wood",
            StorageKind.Stone => "Stone",
            _ => "Ore & metal",
        };

        /// <summary>What the settlement keeps with no storage buildings at all (guesses).</summary>
        public static int BaseCapacity(StorageKind s) => s switch
        {
            StorageKind.Food => 2000,
            StorageKind.Wood => 500,
            StorageKind.Stone => 500,
            _ => 200,
        };

        /// <summary>The store a building type adds to and how much (guesses), or 0 for buildings that store nothing.</summary>
        public static int BuildingCapacity(BuildingType t, out StorageKind kind)
        {
            kind = StorageKind.Food;
            if (t == null) return 0;
            string id = t.Id;
            if (id.IndexOf("Granary", StringComparison.Ordinal) >= 0) { kind = StorageKind.Food; return 3000; }
            if (id.IndexOf("Woodyard", StringComparison.Ordinal) >= 0) { kind = StorageKind.Wood; return 2000; }
            if (id.IndexOf("Stoneyard", StringComparison.Ordinal) >= 0) { kind = StorageKind.Stone; return 2000; }
            if (id.IndexOf("Strongroom", StringComparison.Ordinal) >= 0 || id.IndexOf("Warehouse", StringComparison.Ordinal) >= 0) { kind = StorageKind.Metal; return 1000; }
            return 0;
        }

        public static bool IsStorage(BuildingType t) => BuildingCapacity(t, out _) > 0;

        /// <summary>Everything the store can hold: the settlement's own share plus every storage building with a road.</summary>
        public int Capacity(StorageKind s)
        {
            Refresh();
            return _capacity[(int)s];
        }

        /// <summary>Units held now of every resource kept in this store.</summary>
        public int Used(StorageKind s)
        {
            int n = 0;
            foreach (var k in ResourceKinds.All) if (KindOf(k) == s) n += _world.Stockpile.Amount(k);
            return n;
        }

        public int Free(StorageKind s) => Math.Max(0, Capacity(s) - Used(s));

        /// <summary>What raiders could carry off from this store: everything in it (the stockpile is one pool).</summary>
        public int Stealable(StorageKind s) => Used(s);

        private void Refresh()
        {
            var buildings = _world.Buildings;
            if (buildings == null) { for (int i = 0; i < 4; i++) _capacity[i] = BaseCapacity((StorageKind)i); return; }
            if (_buildingRev == buildings.Revision && _roadRev == _world.Roads.Revision) return;
            _buildingRev = buildings.Revision;
            _roadRev = _world.Roads.Revision;
            for (int i = 0; i < 4; i++) _capacity[i] = BaseCapacity((StorageKind)i);
            foreach (var b in buildings.All)
            {
                int add = BuildingCapacity(b.Type, out var kind);
                if (add > 0 && _world.Farmland.HasRoad(b)) _capacity[(int)kind] += add;
            }
        }
    }
}
