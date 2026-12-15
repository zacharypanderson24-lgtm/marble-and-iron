using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Economy;

namespace MarbleIron.Tests
{
    /// <summary>D30: a bloomery smelts iron, copper and gold ore into metal.</summary>
    public static class MetalTests
    {
        private const string Bloomery = "ind_2x2_Bloomery";

        private static Simulation NewGame()
        {
            var world = WorldFactory.Create(42);
            world.BuildingTypes.Register(new BuildingType(Bloomery, 2, "industrial"));
            world.BuildingTypes.Register(new BuildingType("ind_3x3_MineExterior", 3, "industrial"));
            world.Jobs.StaffAll = true;   // these tests are about smelting; staffing is tested in JobsTests (D53)
            return new Simulation(world);
        }

        [Test]
        public static void BloomerySmeltsEachOreIntoItsMetal()
        {
            var sim = NewGame();
            var w = sim.World;
            WoodTests.Place(sim, Bloomery);
            int warChest = w.Stockpile.Amount(ResourceKind.GoldMetal);   // the army's starting gold (D33)
            w.Stockpile.Add(ResourceKind.Iron, 20);
            w.Stockpile.Add(ResourceKind.Copper, 3);
            w.Stockpile.Add(ResourceKind.Gold, 5);
            sim.Tick();
            Assert.Equal(20 - 4, w.Stockpile.Amount(ResourceKind.Iron), "2 batches of 2 iron ore");
            Assert.Equal(2, w.Stockpile.Amount(ResourceKind.IronMetal), "2 iron");
            Assert.Equal(1, w.Stockpile.Amount(ResourceKind.Copper), "one whole batch of copper ore, 1 left over");
            Assert.Equal(1, w.Stockpile.Amount(ResourceKind.CopperMetal), "1 copper");
            Assert.Equal(3, w.Stockpile.Amount(ResourceKind.Gold), "gold: 1 batch a day");
            Assert.Equal(warChest + 1, w.Stockpile.Amount(ResourceKind.GoldMetal), "1 gold");
            Assert.Equal(1, w.Workshops.LastDayOutput(ResourceKind.GoldMetal), "output reported");
            Assert.Equal(4, w.Workshops.LastDayInput(ResourceKind.Iron), "input reported");
            sim.RunDays(20);
            Assert.Equal(10, w.Stockpile.Amount(ResourceKind.IronMetal), "all iron ore smelted");
            Assert.Equal(1, w.Stockpile.Amount(ResourceKind.Copper), "an odd unit of ore waits for more");
        }

        [Test]
        public static void BloomeryWithoutARoadSmeltsNothing()
        {
            var sim = NewGame();
            WoodTests.Place(sim, Bloomery, road: false);
            sim.World.Stockpile.Add(ResourceKind.Iron, 20);
            sim.RunDays(5);
            Assert.Equal(0, sim.World.Stockpile.Amount(ResourceKind.IronMetal), "no road, no smelting");
        }

        [Test]
        public static void NamesTellOreFromMetal()
        {
            Assert.Equal("Iron ore", ResourceKinds.Name(ResourceKind.Iron), "ore");
            Assert.Equal("Iron", ResourceKinds.Name(ResourceKind.IronMetal), "metal");
            Assert.That(Workshops.IsWorkshop(new BuildingType(Bloomery, 2, "industrial")), "bloomery is a workshop");
            Assert.That(!Workshops.IsWorkshop(new BuildingType("ind_3x3_MineExterior", 3, "industrial")), "a mine isn't");
        }
    }
}
