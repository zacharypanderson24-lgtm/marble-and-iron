using System.Linq;
using MarbleIron.Core;
using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Tests
{
    /// <summary>D47 town services and household needs; D48 every building needs a road.</summary>
    public static class ServicesTests
    {
        private static Simulation NewGame(ulong seed = 42)
        {
            var sim = HousingTests.NewGame(seed);
            var t = sim.World.BuildingTypes;
            TestWater.Register(sim.World);
            t.Register(new BuildingType("civ_2x2_Temple", 2, "civic"));
            t.Register(new BuildingType("civ_2x2_Healer", 2, "civic"));
            t.Register(new BuildingType("civ_3x3_Baths", 3, "civic"));
            t.Register(new BuildingType("civ_3x3_Theatre", 3, "civic"));
            t.Register(new BuildingType("civ_2x2_TaxOffice", 2, "civic"));
            t.Register(new BuildingType("com_2x2_Market", 2, "commerce"));
            t.Register(new BuildingType("ind_2x2_Pottery", 2, "industrial"));
            t.Register(new BuildingType("ind_2x2_Weaver", 2, "industrial"));
            t.Register(new BuildingType("ind_2x2_WinePress", 2, "industrial"));
            t.Register(new BuildingType("ind_2x2_OlivePress", 2, "industrial"));
            t.Register(new BuildingType("ind_2x2_Warehouse", 2, "industrial"));
            sim.World.Jobs.StaffAll = true;   // these tests are about services; staffing is tested in JobsTests (D53)
            return sim;
        }

        /// <summary>A street of homes at a level, grown until at least <paramref name="homes"/> stand. Returns the block's corner.</summary>
        private static TileCoord Street(Simulation sim, int level, int homes = 6)
        {
            var at = HousingTests.FlatSquare(sim.World, 9);
            HousingTests.Street(sim, at, 9, ZoneKind.LowDensityHousing, level);
            for (int d = 0; d < 200 && sim.World.Buildings.All.Count(b => b.Type.IsHousing) < homes; d++) sim.Tick();
            Assert.That(sim.World.Buildings.All.Count(b => b.Type.IsHousing) >= homes, "homes grew");
            return at;
        }

        /// <summary>An aqueduct along the street from a spring house, and a fountain on it (D50).</summary>
        private static Building FountainByStreet(Simulation sim, TileCoord at)
        {
            TestWater.Aqueduct(sim, at);
            return PlaceByStreet(sim, at, TestWater.Fountain);
        }

        /// <summary>Places a building on a free tile touching the street's road (column at.X + 4), or throws.</summary>
        private static Building PlaceByStreet(Simulation sim, TileCoord at, string id)
        {
            var w = sim.World;
            w.BuildingTypes.TryGet(id, out var type);
            int f = type.Footprint;
            for (int y = at.Y - f; y <= at.Y + 9; y++)
                foreach (int x in new[] { at.X + 5, at.X + 4 - f })
                    if (PlaceBuildingCommand.Check(w, type, x, y).Accepted)
                    {
                        Assert.That(sim.Submit(new PlaceBuildingCommand(id, new TileCoord(x, y))).Accepted, "placed " + id);
                        sim.Tick();
                        return w.Buildings.At(x, y);
                    }
            // Off the end of the street: extend the road and put it there.
            var end = new TileCoord(at.X + 4, at.Y + 9);
            Assert.That(sim.Submit(new BuildRoadCommand(RoadMap.Path(end, new TileCoord(at.X + 4, at.Y + 9 + f)))).Accepted, "street extended");
            sim.Tick();
            Assert.That(sim.Submit(new PlaceBuildingCommand(id, new TileCoord(at.X + 5, at.Y + 9))).Accepted, "placed " + id + " at the street's end");
            sim.Tick();
            return w.Buildings.At(at.X + 5, at.Y + 9);
        }

        [Test]
        public static void EveryBuildingNeedsARoadBesideIt()
        {
            var sim = NewGame();
            var w = sim.World;
            var at = HousingTests.FlatSquare(w, 6);
            var o = new TileCoord(at.X + 2, at.Y + 2);
            var r = sim.Submit(new PlaceBuildingCommand("civ_2x2_Temple", o));
            Assert.That(!r.Accepted && r.Reason == PlaceBuildingCommand.NoRoad, "refused without a road: " + r);
            // A road two tiles away doesn't count; one touching a corner does.
            Assert.That(sim.Submit(new BuildRoadCommand(new[] { new TileCoord(o.X - 2, o.Y) })).Accepted, "road nearby");
            sim.Tick();
            Assert.That(!sim.Submit(new PlaceBuildingCommand("civ_2x2_Temple", o)).Accepted, "not touching");
            // Ordered in the same pause: the road is laid first, so the building is accepted.
            Assert.That(sim.Submit(new BuildRoadCommand(new[] { new TileCoord(o.X - 1, o.Y - 1) })).Accepted, "corner road ordered");
            Assert.That(sim.Submit(new PlaceBuildingCommand("civ_2x2_Temple", o)).Accepted, "accepted beside a road ordered in the same pause");
            sim.Tick();
            var temple = w.Buildings.At(o.X, o.Y);
            Assert.That(temple != null && w.Services.IsWorking(temple), "built and working");
            // Cut off: it stands, but stops working.
            Assert.That(sim.Submit(new DemolishCommand(new TileCoord(o.X - 1, o.Y - 1))).Accepted, "road demolished");
            sim.Tick();
            Assert.That(w.Buildings.At(o.X, o.Y) == temple && !w.Services.IsWorking(temple), "still standing, not working");
        }

        [Test]
        public static void EachLevelWantsMore()
        {
            int Count(int m) { int n = 0; while (m != 0) { n += m & 1; m >>= 1; } return n; }
            Assert.Equal(1, Count(Services.Required(1)), "common people: water");
            Assert.Equal(3, Count(Services.Required(2)), "working citizens: water, market, temple");
            Assert.Equal(7, Count(Services.Required(3)), "merchants: healer, baths, pottery, cloth too");
            Assert.Equal(10, Count(Services.Required(4)), "aristocracy: theatre, wine, olive oil too");
            for (int l = 1; l < 4; l++) Assert.Equal(Services.Required(l), Services.Required(l) & Services.Required(l + 1), $"level {l + 1} wants everything level {l} does");
            Assert.That(Services.TypeOf(new BuildingType("civ_1x1_Fountain", 1, "civic")) == Services.Fountain, "a fountain is a service");
            Assert.That(Services.TypeOf(new BuildingType("civ_1x1_Well", 1, "civic")) == null, "wells are gone (D50)");
            Assert.That(Services.TypeOf(new BuildingType("civ_3x3_Forum", 3, "civic")).CollectsTaxes, "the forum collects taxes");
            Assert.That(Services.TypeOf(new BuildingType("ind_2x2_Bloomery", 2, "industrial")) == null, "a bloomery isn't");
        }

        [Test]
        public static void AFountainFillsTheHomesItReaches()
        {
            var sim = NewGame();
            var w = sim.World;
            var at = Street(sim, 1);
            var home = w.Buildings.All.First(b => b.Type.IsHousing);
            int full = Population.HomeCapacity(home);
            Assert.Equal(full / 2, w.Services.Beds(home), "no water: half the beds");
            Assert.Equal(Services.Bit(Need.Water), w.Services.Missing(home), "water is what it lacks");
            var well = FountainByStreet(sim, at);
            Assert.That(Services.InReach(well, Services.Fountain.Reach, home), "the street is within a fountain's reach");
            Assert.Equal(full, w.Services.Beds(home), "water: every bed");
            Assert.Equal(0, w.Services.Missing(home), "nothing missing");
            Assert.That(w.Services.HomesReached(well) >= 6, "the fountain reaches the street");
            // Far homes aren't reached.
            var far = new Building(0, home.Type, new TileCoord(well.Origin.X + Services.Fountain.Reach + 2, well.Origin.Y), 0, 0, 0);
            Assert.That(!Services.InReach(well, Services.Fountain.Reach, far), "out of reach");
        }

        [Test]
        public static void HomesLoseFolkWhenTheirFountainGoes()
        {
            var sim = NewGame();
            var w = sim.World;
            var at = Street(sim, 1, 8);
            var well = FountainByStreet(sim, at);
            sim.RunDays(90);
            int withWater = w.Population.Count(SocialClass.Common);
            Assert.That(withWater > 0, "people moved in");
            Assert.That(sim.Submit(new DemolishCommand(well.Origin)).Accepted, "fountain demolished");
            sim.RunDays(60);
            foreach (var h in w.Buildings.All.Where(b => b.Type.IsHousing))
                Assert.That(h.Residents <= w.Services.Beds(h), $"home {h.Id} down to its beds without water: {h.Residents} of {w.Services.Beds(h)}");
        }

        [Test]
        public static void MarketsHandOutGoodsAndUnmetGoodsCost()
        {
            var sim = NewGame();
            var w = sim.World;
            var at = Street(sim, 3, 2);
            var home = w.Buildings.All.First(b => b.Type.IsHousing && b.Level == 3);
            home.Residents = 12;
            FountainByStreet(sim, at);
            foreach (var id in new[] { "com_2x2_Market", "civ_2x2_Temple", "civ_2x2_Healer", "civ_3x3_Baths" }) PlaceByStreet(sim, at, id);
            int missing = w.Services.Missing(home);
            Assert.Equal(Services.Bit(Need.Pottery) | Services.Bit(Need.Cloth), missing & (Services.Bit(Need.Pottery) | Services.Bit(Need.Cloth)), "no goods yet");
            w.Stockpile.Add(ResourceKind.Pottery, 50);
            int before = Population.HomeCapacity(home) - w.Services.Beds(home);
            while (w.Date.Day % GameDate.DaysPerMonth != 0) sim.Tick();   // past a month end
            Assert.That((w.Services.Met(home) & Services.Bit(Need.Pottery)) != 0, "pottery handed out");
            Assert.That((w.Services.Met(home) & Services.Bit(Need.Cloth)) == 0, "no cloth in the stores");
            Assert.That(w.Stockpile.Amount(ResourceKind.Pottery) < 50, "pottery used up");
            Assert.That(Population.HomeCapacity(home) - w.Services.Beds(home) < before, "more beds with pottery");
        }

        [Test]
        public static void WorkshopsMakeGoodsIntoTheWarehouse()
        {
            Assert.Equal(StorageKind.Goods, Storage.KindOf(ResourceKind.Wine), "wine keeps in the goods store");
            var sim = NewGame();
            var w = sim.World;
            WoodTests.Place(sim, "ind_2x2_Pottery");
            WoodTests.Place(sim, "ind_2x2_WinePress");
            WoodTests.Place(sim, "ind_2x2_Weaver");
            WoodTests.Place(sim, "ind_2x2_OlivePress");
            w.Stockpile.Add(ResourceKind.Clay, 10);
            w.Stockpile.Add(ResourceKind.Grapes, 30);
            w.Stockpile.Add(ResourceKind.Wool, 10);
            w.Stockpile.Add(ResourceKind.Olives, 30);
            sim.RunDays(10);
            Assert.Equal(20, w.Stockpile.Amount(ResourceKind.Pottery), "1 clay makes 2 pottery");
            Assert.Equal(20, w.Stockpile.Amount(ResourceKind.Wine), "3 grapes make 2 wine");
            Assert.Equal(5, w.Stockpile.Amount(ResourceKind.Cloth), "2 wool make 1 cloth");
            Assert.Equal(10, w.Stockpile.Amount(ResourceKind.OliveOil), "3 olives make 1 oil");
            int room = w.Storage.Capacity(StorageKind.Goods);
            WoodTests.Place(sim, "ind_2x2_Warehouse");
            Assert.Equal(room + 1500, w.Storage.Capacity(StorageKind.Goods), "a warehouse keeps goods");
        }

        [Test]
        public static void TaxesComeFromHomesAForumOrTaxOfficeReaches()
        {
            var sim = NewGame();
            var w = sim.World;
            var at = Street(sim, 1, 8);
            FountainByStreet(sim, at);
            sim.RunDays(60);
            Assert.Equal(0, w.Services.TaxLastMonth, "no office, no taxes");
            Assert.That(w.Services.TaxMissedLastMonth > 0, "the homes could pay");
            PlaceByStreet(sim, at, "civ_2x2_TaxOffice");
            int gold = w.Stockpile.Amount(ResourceKind.GoldMetal);
            sim.RunDays(GameDate.DaysPerMonth);
            Assert.That(w.Services.TaxLastMonth > 0, "a tax office collects");
            Assert.That(w.Stockpile.Amount(ResourceKind.GoldMetal) >= gold + w.Services.TaxLastMonth - w.Army.PaidLastMonth, "into the treasury");
        }

        [Test]
        public static void BuildingsDescribeThemselvesPlainly()
        {
            Assert.Equal("Wine press", BuildingInfo.Name(new BuildingType("ind_2x2_WinePress", 2, "industrial")), "spaced name");
            Assert.Equal("Tax office", BuildingInfo.Name(new BuildingType("civ_2x2_TaxOffice", 2, "civic")), "tax office");
            Assert.Equal("Mine", BuildingInfo.Name(new BuildingType("ind_3x3_MineExterior", 3, "industrial")), "mine");
            Assert.Equal("Water for homes within 8; stands on an aqueduct", BuildingInfo.Purpose(new BuildingType("civ_1x1_Fountain", 1, "civic")), "fountain");
            Assert.Equal("Clay → pottery", BuildingInfo.Purpose(new BuildingType("ind_2x2_Pottery", 2, "industrial")), "pottery");
            Assert.That(!BuildingInfo.NeedsRoad(new BuildingType("res_1x1_L1_A_Gabled", 1, "residential")), "homes grow by roads, they aren't placed");
            var sim = NewGame();
            var w = sim.World;
            var at = Street(sim, 2, 2);
            var home = w.Buildings.All.First(b => b.Type.IsHousing && b.Level == 2);
            var lines = BuildingInfo.Status(w, home);
            Assert.That(lines.Any(l => l.StartsWith("!Wants water")), "says it wants water: " + string.Join(" | ", lines));
            Assert.That(lines.Any(l => l.StartsWith("Pays no taxes")), "and pays no taxes");
            var well = FountainByStreet(sim, at);
            Assert.That(BuildingInfo.Status(w, well).Contains("Connected to a road"), "the fountain is connected");
            Assert.That(!BuildingInfo.Status(w, home).Any(l => l.StartsWith("!Wants water")), "water met");
        }

        [Test]
        public static void ServicesAreDeterministic()
        {
            string Run()
            {
                var sim = NewGame(7);
                var at = Street(sim, 2, 6);
                FountainByStreet(sim, at);
            foreach (var id in new[] { "com_2x2_Market", "civ_2x2_TaxOffice" }) PlaceByStreet(sim, at, id);
                sim.RunDays(120);
                var w = sim.World;
                return string.Join(";", w.Buildings.All.Where(b => b.Type.IsHousing).Select(b => $"{b.Id}:{b.Residents}:{b.Covered}:{b.Supplied}")) + "|" + w.Stockpile.Amount(ResourceKind.GoldMetal);
            }
            Assert.Equal(Run(), Run(), "replay");
        }
    }
}
