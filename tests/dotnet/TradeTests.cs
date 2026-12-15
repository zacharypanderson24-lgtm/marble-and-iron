using System.Collections.Generic;
using System.Linq;
using MarbleIron.Core;
using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Geography;
using MarbleIron.Sim.Military;
using MarbleIron.Sim.Terrain;
using MarbleIron.Sim.Trade;

namespace MarbleIron.Tests
{
    /// <summary>D40 land trade (markets, caravans of pack animals) and D41 maritime trade (harbours, ships, sea routes).</summary>
    public static class TradeTests
    {
        private static Simulation NewGame(ulong seed)
        {
            var world = WorldFactory.Create(seed);
            var t = world.BuildingTypes;
            t.Register(new BuildingType(TradeSystem.MarketId, 2, "commerce"));
            t.Register(new BuildingType(TradeSystem.CaravanseraiId, 3, "commerce"));
            t.Register(new BuildingType(TradeSystem.HarbourId, 3, "commerce"));
            t.Register(new BuildingType(TradeSystem.ShipyardId, 3, "commerce"));
            world.Army.PeopleOverride = 1000;
            world.Stockpile.RoomFor = null;   // storage (D38) is tested on its own; here the stores never fill
            world.Jobs.StaffAll = true;   // these tests are about trade; staffing is tested in JobsTests (D53)
            return new Simulation(world);
        }

        /// <summary>Places a building on a flat square with a road along it.</summary>
        private static void PlaceWithRoad(Simulation sim, string type)
        {
            var at = HousingTests.FlatSquare(sim.World, 8);
            Assert.That(sim.Submit(new BuildRoadCommand(RoadMap.Path(new TileCoord(at.X, at.Y + 1), new TileCoord(at.X + 7, at.Y + 1)))).Accepted, "road for " + type);
            Assert.That(sim.Submit(new PlaceBuildingCommand(type, new TileCoord(at.X + 2, at.Y + 2))).Accepted, "placed " + type);
            sim.Tick();
        }

        /// <summary>Places a harbour or shipyard on the sea shore with a road touching its land half.</summary>
        private static bool PlaceOnShore(Simulation sim, string type)
        {
            var w = sim.World;
            w.BuildingTypes.TryGet(type, out var bt);
            var map = w.Terrain;
            for (int y = 1; y < map.Height - 4; y++)
                for (int x = 1; x < map.Width - 4; x++)
                {
                    if (!w.Buildings.CanPlace(bt, x, y).Accepted) continue;
                    // A road tile beside the footprint on dry land.
                    foreach (var r in Around(x, y, 3))
                    {
                        if (!map.InBounds(r.X, r.Y) || map.IsWater(r.X, r.Y)) continue;
                        if (!sim.Submit(new BuildRoadCommand(new[] { r })).Accepted) continue;
                        Assert.That(sim.Submit(new PlaceBuildingCommand(type, new TileCoord(x, y))).Accepted, "placed " + type);
                        sim.Tick();
                        var b = w.Buildings.At(x, y);
                        if (b != null && w.Farmland.HasRoad(b)) return true;
                    }
                }
            return false;
        }

        private static IEnumerable<TileCoord> Around(int x, int y, int f)
        {
            for (int i = 0; i < f; i++)
            {
                yield return new TileCoord(x + i, y - 1);
                yield return new TileCoord(x + i, y + f);
                yield return new TileCoord(x - 1, y + i);
                yield return new TileCoord(x + f, y + i);
            }
        }

        private static Formation RaiseCaravan(Simulation sim, UnitKind kind)
        {
            var army = sim.World.Army;
            sim.World.Research.Grant(MarbleIron.Sim.Tech.TechId.Horsemanship);   // mules and wagons need it
            var r = sim.Submit(new RaiseFormationCommand(kind));
            Assert.That(r.Accepted, "raise " + kind + ": " + r.Reason);
            sim.Tick();
            var f = army.Formations.Last();
            f.Strength = f.Type.Size;   // skip the recruiting days
            return f;
        }

        [Test]
        public static void MarketsPriceGoodsByTheirLand()
        {
            var world = WorldFactory.Create(42);
            var trade = world.Trade;
            var all = world.Politics.Settlements;
            Assert.That(all.Count > 100, "plenty of markets");
            var ports = all.Where(s => Routing.IsPort(world.Map, s.Cell)).ToList();
            var inland = all.Where(s => !Routing.IsPort(world.Map, s.Cell) && Market.Land.Survey(world.Map, s.Cell.X, s.Cell.Y).Sea == 0).ToList();
            Assert.That(ports.Count > 10 && inland.Count > 10, "ports and inland towns");
            double fishPort = ports.Average(s => trade.MarketOf(s).MidPrice(ResourceKind.Fish));
            double fishInland = inland.Average(s => trade.MarketOf(s).MidPrice(ResourceKind.Fish));
            Assert.That(fishPort < fishInland, $"fish is cheaper by the sea ({fishPort:0.0} against {fishInland:0.0})");
            // Ores are found in only some places, so their prices differ between markets.
            var ironPrices = all.Select(s => trade.MarketOf(s).MidPrice(ResourceKind.IronMetal)).Distinct().Count();
            Assert.That(ironPrices > 5, "iron prices vary");
            foreach (var s in all.Take(40))
            {
                var m = trade.MarketOf(s);
                foreach (var k in TradeGoods.All)
                    Assert.That(m.Ask(k) > m.Bid(k), $"{s.Name}: buying {k} costs more than selling it fetches");
            }
            Assert.That(!TradeGoods.IsTradeable(ResourceKind.GoldMetal), "gold is the money, not a good");
            Assert.Equal(TradeGoods.All.Count, TradeGoods.All.Distinct().Count(), "no good twice");
        }

        [Test]
        public static void SellingGlutsAMarketAndTheGlutEases()
        {
            var sim = NewGame(42);
            var trade = sim.World.Trade;
            var m = trade.MarketOf(sim.World.Politics.Settlements.First(s => !s.IsPlayerHome));
            int before = m.Bid(ResourceKind.Wheat);
            m.Sell(ResourceKind.Wheat, m.Depth * 2);
            int glutted = m.Bid(ResourceKind.Wheat);
            Assert.That(glutted < before, $"price fell from {before} to {glutted}");
            for (int i = 0; i < 12; i++) trade.Monthly();
            Assert.Equal(before, m.Bid(ResourceKind.Wheat), "back to normal after a year");
            long coin = 1_000_000_000;
            int ask = m.Ask(ResourceKind.Marble);
            int got = m.Buy(ResourceKind.Marble, m.Depth * 2, ref coin);
            Assert.Equal(m.Depth * 2, got, "bought it all");
            Assert.That(m.Ask(ResourceKind.Marble) > ask, "buying makes it dear");
        }

        [Test]
        public static void ShipsStayAtSeaAndCaravansOnLand()
        {
            foreach (ulong seed in new ulong[] { 42, 7 })
            {
                var world = WorldFactory.Create(seed);
                var map = world.Map;
                var ports = world.Politics.Settlements.Where(s => Routing.IsPort(map, s.Cell)).Take(30).ToList();
                int found = 0;
                for (int i = 0; i + 1 < ports.Count; i += 2)
                {
                    var path = Routing.Find(map, ports[i].Cell, ports[i + 1].Cell, new TravelProfile(60, true, false));
                    if (path == null) continue;
                    found++;
                    Assert.Equal(ports[i].Cell, path.Cells[0], "starts at home");
                    Assert.Equal(ports[i + 1].Cell, path.Cells[path.Cells.Count - 1], "ends at the partner");
                    for (int c = 1; c < path.Cells.Count - 1; c++)
                        Assert.That(map.Terrain(path.Cells[c].X, path.Cells[c].Y) <= MapTerrain.Sea, $"seed {seed}: at sea");
                    Assert.That(path.Days >= path.Km / 60, "a day per 60 km at least");
                }
                Assert.That(found >= 3, $"seed {seed}: sea paths between ports");

                var home = world.Politics.PlayerHome;
                var near = world.Politics.Settlements.Where(s => !s.IsPlayerHome).OrderBy(s => WorldPolitics.Distance2(s, home.Cell.X, home.Cell.Y)).Take(10);
                int land = 0;
                foreach (var s in near)
                {
                    var carts = Routing.Find(map, home.Cell, s.Cell, new TravelProfile(15, false, false));
                    var mules = Routing.Find(map, home.Cell, s.Cell, new TravelProfile(15, false, true));
                    if (carts == null) continue;
                    land++;
                    foreach (var c in carts.Cells)
                    {
                        Assert.That(!map.IsWater(c.X, c.Y), $"seed {seed}: carts stay on land");
                        Assert.That(map.Terrain(c.X, c.Y) != MapTerrain.Mountains, $"seed {seed}: carts can't cross mountains");
                    }
                    Assert.That(mules != null && mules.Days <= carts.Days, "sure-footed mules are never slower at the same pace");
                }
                Assert.That(land >= 3, $"seed {seed}: land paths to neighbours");
            }
        }

        [Test]
        public static void ARouteNeedsAMarketACaravanseraiAndCaravans()
        {
            var sim = NewGame(42);
            var w = sim.World;
            var partner = NearestByLand(w);
            var donkeys = RaiseCaravan(sim, UnitKind.PackDonkey);
            var cmd = new OpenTradeRouteCommand(partner.Id, TradeMode.Land, ResourceKind.Wheat, 500, ResourceKind.None, 0, donkeys.Id);
            Assert.That(sim.Submit(cmd).Reason.Contains("market"), "a market first");
            PlaceWithRoad(sim, TradeSystem.MarketId);
            Assert.That(sim.Submit(cmd).Reason.Contains("caravanserai"), "then a caravanserai");
            PlaceWithRoad(sim, TradeSystem.CaravanseraiId);
            var militia = sim.Submit(new RaiseFormationCommand(UnitKind.Militia));
            sim.Tick();
            int soldiers = w.Army.Formations.First(f => f.Kind == UnitKind.Militia).Id;
            Assert.That(!sim.Submit(new OpenTradeRouteCommand(partner.Id, TradeMode.Land, ResourceKind.Wheat, 500, ResourceKind.None, 0, soldiers)).Accepted, "soldiers aren't caravans");
            Assert.That(!sim.Submit(new OpenTradeRouteCommand(w.Politics.PlayerHomeId, TradeMode.Land, ResourceKind.Wheat, 500, ResourceKind.None, 0, donkeys.Id)).Accepted, "not with yourself");
            Assert.That(!sim.Submit(new OpenTradeRouteCommand(partner.Id, TradeMode.Land, ResourceKind.None, 0, ResourceKind.None, 0, donkeys.Id)).Accepted, "something to trade");
            Assert.That(!sim.Submit(new OpenTradeRouteCommand(partner.Id, TradeMode.Sea, ResourceKind.Wheat, 500, ResourceKind.None, 0, donkeys.Id)).Accepted, "donkeys don't sail");
            var ok = sim.Submit(cmd);
            Assert.That(ok.Accepted, "opened: " + ok.Reason);
            sim.Tick();
            Assert.Equal(1, w.Trade.Routes.Count, "one route");
            Assert.That(!sim.Submit(cmd).Accepted, "the donkeys already work a route");
        }

        [Test]
        public static void ACaravanSellsAbroadAndBringsGoodsAndGoldHome()
        {
            var sim = NewGame(42);
            var w = sim.World;
            PlaceWithRoad(sim, TradeSystem.MarketId);
            PlaceWithRoad(sim, TradeSystem.CaravanseraiId);
            var partner = NearestByLand(w);
            var mules = RaiseCaravan(sim, UnitKind.PackMule);
            w.Stockpile.Add(ResourceKind.Wheat, 5000);
            int wheat = w.Stockpile.Amount(ResourceKind.Wheat);
            int salt = w.Stockpile.Amount(ResourceKind.Salt);
            var r = sim.Submit(new OpenTradeRouteCommand(partner.Id, TradeMode.Land, ResourceKind.Wheat, 1000, ResourceKind.Salt, 100, mules.Id));
            Assert.That(r.Accepted, r.Reason);
            sim.Tick();   // opened
            var route = w.Trade.Routes[0];
            sim.Tick();   // departs
            Assert.Equal(TripPhase.Outbound, route.Phase, "on the road: " + route.Waiting);
            Assert.Equal(-route.Id, mules.AwayOn, "the army sees the mules are away");
            Assert.Equal(wheat - 1000, w.Stockpile.Amount(ResourceKind.Wheat), "wheat loaded");
            Assert.That(!w.Trade.FreeCaravans().Any(), "no free caravans while out");
            for (int i = 0; i < 200 && route.Trips == 0; i++) sim.Tick();
            Assert.That(route.Trips >= 1, "a trip done");
            Assert.Equal(0, mules.AwayOn, "home again");
            int gotSalt = w.Stockpile.Amount(ResourceKind.Salt) - salt;
            Assert.That(gotSalt > 0 || w.Trade.News.Any(n => n.Contains("Bandits")), $"salt came home ({gotSalt})");
            Assert.That(route.LastTrip != null && route.LastTrip.StartsWith("Sold"), "the trip is reported");
            Assert.That(w.Trade.ThisMonth.Sales > 0 || w.Trade.History.Any(m => m.Sales > 0), "sales in the ledger");
        }

        [Test]
        public static void CaravansBuyNoMoreThanTheStoresHold()
        {
            var sim = NewGame(42);
            var w = sim.World;
            PlaceWithRoad(sim, TradeSystem.MarketId);
            PlaceWithRoad(sim, TradeSystem.CaravanseraiId);
            var partner = NearestByLand(w);
            var mules = RaiseCaravan(sim, UnitKind.PackMule);
            w.Stockpile.Add(ResourceKind.Wheat, 5000);
            w.Stockpile.RoomFor = k => k == ResourceKind.Salt ? 0 : int.MaxValue;   // the food stores are full
            Assert.That(sim.Submit(new OpenTradeRouteCommand(partner.Id, TradeMode.Land, ResourceKind.Wheat, 1000, ResourceKind.Salt, 500, mules.Id)).Accepted, "opened");
            sim.Tick();
            var route = w.Trade.Routes[0];
            for (int i = 0; i < 200 && route.Trips == 0; i++) sim.Tick();
            Assert.That(route.Trips == 1, "a trip done");
            Assert.Equal(0, w.Stockpile.Amount(ResourceKind.Salt), "no salt bought with no room for it");
            Assert.That(w.Stockpile.Amount(ResourceKind.GoldMetal) + w.Trade.Chest / TradeGoods.CoinPerGold > Army.StartingGold, "the wheat was sold for gold instead");
        }

        [Test]
        public static void CaravansAreDeterministic()
        {
            long Run()
            {
                var sim = NewGame(7);
                var w = sim.World;
                PlaceWithRoad(sim, TradeSystem.MarketId);
                PlaceWithRoad(sim, TradeSystem.CaravanseraiId);
                var donkeys = RaiseCaravan(sim, UnitKind.PackDonkey);
                w.Stockpile.Add(ResourceKind.Stone, 100000);
                var far = w.Politics.Settlements.Where(s => !s.IsPlayerHome)
                    .OrderByDescending(s => WorldPolitics.Distance2(s, w.Politics.PlayerHome.Cell.X, w.Politics.PlayerHome.Cell.Y))
                    .First(s => w.Trade.PathTo(s, TradeMode.Land, new[] { donkeys.Id }) is TradePath p && p.Days <= 40);
                Assert.That(sim.Submit(new OpenTradeRouteCommand(far.Id, TradeMode.Land, ResourceKind.Stone, 1000, ResourceKind.None, 0, donkeys.Id)).Accepted, "opened");
                sim.RunDays(720);
                return w.Stockpile.Amount(ResourceKind.GoldMetal) * 1000L + w.Trade.Routes[0].Trips * 7 + donkeys.Strength;
            }
            Assert.Equal(Run(), Run(), "same seed, same trade");
        }

        [Test]
        public static void ShipsAreBuiltAndSailOnlyInTheSailingSeason()
        {
            var (sim, partner) = CoastalGame();
            if (sim == null) return;
            var w = sim.World;
            var t = w.Trade;
            Assert.That(!sim.Submit(new BuildShipCommand(ShipKind.Coaster)).Accepted, "no shipyard yet");
            Assert.That(PlaceOnShore(sim, TradeSystem.ShipyardId), "a shipyard on the shore");
            foreach (var (k, n) in ShipTypes.Get(ShipKind.Merchantman).Cost) w.Stockpile.Add(k, n * 2);
            int planks = w.Stockpile.Amount(ResourceKind.Planks);
            Assert.That(sim.Submit(new BuildShipCommand(ShipKind.Merchantman)).Accepted, "ordered");
            sim.Tick();
            Assert.Equal(planks - 200, w.Stockpile.Amount(ResourceKind.Planks), "timber taken when the keel is laid");
            sim.RunDays(ShipTypes.Get(ShipKind.Merchantman).BuildDays);
            Assert.Equal(1, t.Ships.Count, "launched");
            var ship = t.Ships[0];

            w.Stockpile.Add(ResourceKind.Stone, 200000);
            var open = sim.Submit(new OpenTradeRouteCommand(partner.Id, TradeMode.Sea, ResourceKind.Stone, 1500, ResourceKind.None, 0, ship.Id));
            Assert.That(open.Accepted, open.Reason);
            // Run to the first day of the closed season, with the ship in harbour.
            while (w.Date.Month != TradeSystem.ClosedSeaFrom) sim.Tick();
            var route = t.Routes[0];
            while (route.Phase != TripPhase.Home) sim.Tick();
            sim.Tick();
            Assert.Equal(TripPhase.Home, route.Phase, "no sailing in winter");
            Assert.That(route.Waiting != null && route.Waiting.Contains("Winter"), "says why: " + route.Waiting);
            while (w.Date.Month != 1) sim.Tick();
            sim.Tick();
            Assert.That(route.Phase == TripPhase.Outbound || t.Ships.Count == 0, "sails in spring: " + route.Waiting);
        }

        [Test]
        public static void EscortsAndOwnWatersCutThePirateRisk()
        {
            var (sim, partner) = CoastalGame();
            if (sim == null) return;
            var t = sim.World.Trade;
            // A path wholly in your own waters has no wild kilometres, so no bandits or pirates at all.
            var home = sim.World.Politics.PlayerHome;
            Assert.That(t.IsOwnWaters(home.Cell.X, home.Cell.Y), "home waters are yours");
            Assert.That(t.PathTo(partner, TradeMode.Sea, new int[0]) == null, "no ships, no path");
            Assert.Equal(0, TradeSystem.BanditPercent(0), "no bandits at home");
            Assert.Equal(0, TradeSystem.PiracyPercent(0, 0), "no pirates in your own waters");
            Assert.Equal(20, TradeSystem.PiracyPercent(4000, 0), "long wild voyages are risky");
            Assert.Equal(10, TradeSystem.PiracyPercent(4000, 1), "one escort halves it");
            Assert.Equal(5, TradeSystem.PiracyPercent(4000, 3), "two escorts at most count");
            Assert.That(TradeSystem.BanditPercent(300) < TradeSystem.BanditPercent(1500), "longer wild roads, more bandits");
        }

        private static MapSettlement NearestByLand(World w)
        {
            var home = w.Politics.PlayerHome;
            foreach (var s in w.Politics.Settlements.Where(s => !s.IsPlayerHome).OrderBy(s => WorldPolitics.Distance2(s, home.Cell.X, home.Cell.Y)))
                if (Routing.Find(w.Map, home.Cell, s.Cell, new TravelProfile(15, false, false)) is TradePath p && p.Days <= 30) return s;
            Assert.That(false, "a neighbour by land");
            return null;
        }

        /// <summary>A coastal game with a market and a harbour, and a port partner within a sea voyage.</summary>
        private static (Simulation, MapSettlement) CoastalGame()
        {
            for (ulong seed = 1; seed < 40; seed++)
            {
                if ((TerrainGenerator.LayoutFor(seed) & TerrainLayout.Coast) == 0) continue;
                var sim = NewGame(seed);
                var w = sim.World;
                if (!Routing.IsPort(w.Map, w.Politics.PlayerHome.Cell)) continue;
                var home = w.Politics.PlayerHome;
                var partner = w.Politics.Settlements.Where(s => !s.IsPlayerHome && Routing.IsPort(w.Map, s.Cell))
                    .OrderBy(s => WorldPolitics.Distance2(s, home.Cell.X, home.Cell.Y))
                    .FirstOrDefault(s => Routing.Find(w.Map, home.Cell, s.Cell, new TravelProfile(55, true, false)) is TradePath p && p.Days >= 2 && p.Days <= 20);
                if (partner == null) continue;
                PlaceWithRoad(sim, TradeSystem.MarketId);
                if (!PlaceOnShore(sim, TradeSystem.HarbourId)) continue;
                return (sim, partner);
            }
            Assert.That(false, "a coastal seed with a harbour spot");
            return (null, null);
        }
    }
}
