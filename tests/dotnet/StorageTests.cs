using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Economy;

namespace MarbleIron.Tests
{
    /// <summary>D38: four kinds of store, sized by the settlement and its storage buildings.</summary>
    public static class StorageTests
    {
        private static Simulation NewGame()
        {
            var world = WorldFactory.Create(42);
            foreach (var id in new[] { "ind_2x2_Granary", "ind_2x2_Woodyard", "ind_2x2_Stoneyard", "ind_2x2_Strongroom", "ind_2x2_Warehouse", "ind_2x2_Sawmill" })
                world.BuildingTypes.Register(new BuildingType(id, 2, "industrial"));
            world.Jobs.StaffAll = true;   // these tests are about storage; staffing is tested in JobsTests (D53)
            return new Simulation(world);
        }

        [Test]
        public static void EveryResourceHasAStore()
        {
            Assert.Equal(StorageKind.Food, Storage.KindOf(ResourceKind.Wheat), "wheat");
            Assert.Equal(StorageKind.Food, Storage.KindOf(ResourceKind.Salt), "salt keeps with the food it preserves");
            Assert.Equal(StorageKind.Wood, Storage.KindOf(ResourceKind.Planks), "planks");
            Assert.Equal(StorageKind.Stone, Storage.KindOf(ResourceKind.Marble), "marble");
            Assert.Equal(StorageKind.Stone, Storage.KindOf(ResourceKind.Clay), "clay");
            Assert.Equal(StorageKind.Metal, Storage.KindOf(ResourceKind.Gold), "gold ore");
            Assert.Equal(StorageKind.Metal, Storage.KindOf(ResourceKind.IronMetal), "iron");
        }

        [Test]
        public static void AFullStoreKeepsOnlyWhatFits()
        {
            var w = NewGame().World;
            int cap = Storage.BaseCapacity(StorageKind.Stone);
            Assert.Equal(cap, w.Storage.Capacity(StorageKind.Stone), "the settlement's own share");
            Assert.Equal(300, w.Stockpile.Add(ResourceKind.Stone, 300), "fits");
            Assert.Equal(cap - 300, w.Stockpile.Add(ResourceKind.Marble, 10000), "only the room left");
            Assert.Equal(0, w.Stockpile.Add(ResourceKind.Clay, 5), "full");
            Assert.Equal(cap, w.Storage.Used(StorageKind.Stone), "full to the brim");
            Assert.Equal(cap, w.Storage.Stealable(StorageKind.Stone), "raiders could take it all");
            Assert.Equal(5, w.Stockpile.Add(ResourceKind.Planks, 5), "other stores unaffected");
        }

        [Test]
        public static void StorageBuildingsWithARoadAddRoom()
        {
            var sim = NewGame();
            var w = sim.World;
            var lonely = WoodTests.Place(sim, "ind_2x2_Woodyard", road: false);
            Assert.Equal(Storage.BaseCapacity(StorageKind.Wood), w.Storage.Capacity(StorageKind.Wood), "no road, no room");
            Assert.That(sim.Submit(new DemolishCommand(lonely)).Accepted, "demolish it");
            sim.Tick();
            WoodTests.Place(sim, "ind_2x2_Woodyard");
            WoodTests.Place(sim, "ind_2x2_Granary");
            WoodTests.Place(sim, "ind_2x2_Stoneyard");
            WoodTests.Place(sim, "ind_2x2_Strongroom");
            Assert.Equal(Storage.BaseCapacity(StorageKind.Wood) + 2000, w.Storage.Capacity(StorageKind.Wood), "a woodyard");
            Assert.Equal(Storage.BaseCapacity(StorageKind.Food) + 3000, w.Storage.Capacity(StorageKind.Food), "a granary");
            Assert.Equal(Storage.BaseCapacity(StorageKind.Stone) + 2000, w.Storage.Capacity(StorageKind.Stone), "a stoneyard");
            Assert.Equal(Storage.BaseCapacity(StorageKind.Metal) + 1000, w.Storage.Capacity(StorageKind.Metal), "a strongroom");
        }

        [Test]
        public static void WorkshopsStopWhenTheirStoreIsFull()
        {
            var sim = NewGame();
            var w = sim.World;
            WoodTests.Place(sim, "ind_2x2_Sawmill");
            int cap = w.Storage.Capacity(StorageKind.Wood);
            w.Stockpile.Add(ResourceKind.Lumber, cap);
            sim.Tick();
            // Lumber and planks share the woodyard: sawing 1 lumber into 2 planks needs 1 more unit of room.
            Assert.Equal(cap, w.Storage.Used(StorageKind.Wood), "nothing sawn into a full store");
            w.Stockpile.TryTake(ResourceKind.Lumber, 3);
            sim.Tick();
            Assert.Equal(6, w.Stockpile.Amount(ResourceKind.Planks), "3 units of room: 3 batches");
            Assert.Equal(cap, w.Storage.Used(StorageKind.Wood), "full again, nothing lost");
        }
    }
}
