using System;
using System.Collections.Generic;
using MarbleIron.Core;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Geography;
using MarbleIron.Sim.Military;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim.Trade
{
    public enum TradeMode : byte { Land = 0, Sea = 1 }

    public enum TripPhase : byte { Home = 0, Outbound = 1, Inbound = 2 }

    /// <summary>
    /// A standing trade route from your settlement to another on the world map (D40, D41): what goes out, what comes
    /// back, and the caravans (baggage formations of the army) or ships that carry it. Trips repeat for as long as
    /// the route is open: load, travel, sell and buy at the partner's market, travel back, unload.
    /// </summary>
    public sealed class TradeRoute
    {
        public int Id { get; }
        public int PartnerId { get; }
        public TradeMode Mode { get; }
        public ResourceKind ExportKind { get; internal set; }
        public int ExportUnits { get; internal set; }
        public ResourceKind ImportKind { get; internal set; }
        public int ImportUnits { get; internal set; }
        /// <summary>Formation ids (land) or ship ids (sea) that work this route.</summary>
        public IReadOnlyList<int> Carriers => CarrierList;
        internal readonly List<int> CarrierList = new List<int>();

        public TradePath Path { get; internal set; }
        public TripPhase Phase { get; internal set; }
        public int DaysLeft { get; internal set; }
        /// <summary>Why the route is waiting at home, or null while all is well.</summary>
        public string Waiting { get; internal set; }
        /// <summary>Closed by the player: removed when the carriers are next home.</summary>
        public bool Closing { get; internal set; }

        // The cargo on the road now.
        public int CargoOut { get; internal set; }
        public int CargoBack { get; internal set; }
        public long Purse { get; internal set; }
        public int Capacity { get; internal set; }

        public int Trips { get; internal set; }
        /// <summary>Coin made on the last finished trip: sales and gold brought home, less gold sent out and tariffs.</summary>
        public long LastTripCoin { get; internal set; }
        public string LastTrip { get; internal set; }

        internal TradeRoute(int id, int partnerId, TradeMode mode)
        {
            Id = id; PartnerId = partnerId; Mode = mode;
        }

        /// <summary>How far through its trip, 0–1, for drawing it on the map: out along the path, then back.</summary>
        public TileCoord Position
        {
            get
            {
                if (Path == null) return default;
                int n = Path.Days;
                return Phase == TripPhase.Outbound ? Path.At(n - DaysLeft, n)
                    : Phase == TripPhase.Inbound ? Path.At(DaysLeft, n)
                    : Path.Cells[0];
            }
        }
    }

    /// <summary>A month of trade, for the ledger.</summary>
    public sealed class TradeMonth
    {
        public int Month { get; internal set; }
        public long Sales, Purchases, Tariffs, Wages, Lost;
        public int Trips;
        public long Net => Sales - Purchases - Tariffs - Wages;
    }

    /// <summary>
    /// The settlement's trade (D40 land, D41 sea). Land trade needs a market and a caravanserai, and uses the army's
    /// baggage formations (pack donkeys, mules, ox carts, horse wagons) as caravans; sea trade needs a market and a
    /// harbour on the sea, and ships built at a shipyard. Each other settlement has a market whose prices follow its
    /// land; selling gluts it and buying makes it short, easing month by month. Foreign realms take a tariff on
    /// what you sell; your own tributaries don't. Bandits on land and pirates at sea strike outside your realm's
    /// land; storms in the shoulder months; no sailing in winter (mare clausum). Engine-free and deterministic.
    /// Every number is PROVISIONAL.
    /// </summary>
    public sealed class TradeSystem
    {
        public const string MarketId = "com_2x2_Market", CaravanseraiId = "com_3x3_Caravanserai",
            HarbourId = "com_3x3_Harbour", ShipyardId = "com_3x3_Shipyard";

        /// <summary>Routes each caravanserai (land) or harbour (sea) can serve.</summary>
        public const int RoutesPerBuilding = 3;
        /// <summary>Percent of a sale a foreign realm keeps as tariff.</summary>
        public const int TariffPercent = 10;
        /// <summary>The longest one-way trip allowed, in days.</summary>
        public const int MaxTripDays = 90;
        /// <summary>Months (1–12) when no ship leaves port: the calendar starts in spring, so these are late autumn and winter.</summary>
        public const int ClosedSeaFrom = 9, ClosedSeaTo = 12;
        /// <summary>Shoulder months with a chance of storms.</summary>
        public const int StormMonthA = 1, StormMonthB = 8, StormPercent = 4;
        public const int MaxRoutes = 24;

        private readonly World _world;
        private readonly Pcg32 _rng;
        private readonly Dictionary<int, Market> _markets = new Dictionary<int, Market>();
        private readonly List<TradeRoute> _routes = new List<TradeRoute>();
        private readonly List<Ship> _ships = new List<Ship>();
        private readonly List<ShipKind> _keels = new List<ShipKind>();
        private readonly List<TradeMonth> _history = new List<TradeMonth>();
        private readonly List<string> _news = new List<string>();
        private int _nextRoute = 1, _nextShip = 1;
        private long _coinCarry;

        public TradeSystem(World world)
        {
            _world = world ?? throw new ArgumentNullException(nameof(world));
            _rng = new Pcg32(world.Seed, RandomStreams.Trade);
            ThisMonth = new TradeMonth { Month = 0 };
        }

        public static void Register(Simulation sim)
        {
            if (sim.World.Trade == null) return;
            sim.Scheduler.Daily("trade", w => w.Trade.Daily());
            sim.Scheduler.Monthly("trade month", w => w.Trade.Monthly(), dayOfMonth: 29);
        }

        // ---- Reading ----

        public IReadOnlyList<TradeRoute> Routes => _routes;
        public IReadOnlyList<Ship> Ships => _ships;
        /// <summary>Ships ordered at the shipyards, first is on the slip.</summary>
        public IReadOnlyList<ShipKind> Keels => _keels;
        /// <summary>Shipyard days spent on the ship on the slip.</summary>
        public int KeelProgress { get; private set; }
        public TradeMonth ThisMonth { get; private set; }
        /// <summary>Up to twelve finished months, oldest first.</summary>
        public IReadOnlyList<TradeMonth> History => _history;
        /// <summary>Recent happenings, newest last (losses, arrivals of ships), at most 20.</summary>
        public IReadOnlyList<string> News => _news;
        public int Revision { get; private set; }
        /// <summary>Gold (in coin) brought home but not yet banked: kept in the trade chest until the strongrooms have room.</summary>
        public long Chest => _coinCarry;

        public int Markets => CountWorking(MarketId);
        public int Caravanserais => CountWorking(CaravanseraiId);
        public int Harbours => CountWorking(HarbourId);
        public int Shipyards => CountWorking(ShipyardId);

        public bool SeaOpen => _world.Date.Month < ClosedSeaFrom || _world.Date.Month > ClosedSeaTo;

        public int RoutesOf(TradeMode mode)
        {
            int n = 0;
            foreach (var r in _routes) if (r.Mode == mode && !r.Closing) n++;
            return n;
        }

        public TradeRoute FindRoute(int id)
        {
            foreach (var r in _routes) if (r.Id == id) return r;
            return null;
        }

        public Ship FindShip(int id)
        {
            foreach (var s in _ships) if (s.Id == id) return s;
            return null;
        }

        /// <summary>The market of a settlement on the world map (made the first time it is asked for).</summary>
        public Market MarketOf(MapSettlement s)
        {
            if (s == null || _world.Map == null) return null;
            if (!_markets.TryGetValue(s.Id, out var m))
            {
                m = new Market(s, _world.Map, _world.Seed);
                _markets.Add(s.Id, m);
            }
            return m;
        }

        public Market HomeMarket => _world.Politics == null ? null : MarketOf(_world.Politics.PlayerHome);

        /// <summary>The route a formation or ship already works, or null.</summary>
        public TradeRoute RouteOfCarrier(TradeMode mode, int id)
        {
            foreach (var r in _routes) if (r.Mode == mode && r.CarrierList.Contains(id)) return r;
            return null;
        }

        /// <summary>Baggage formations of the army that are home and not tied to a route: free to become caravans.</summary>
        public IEnumerable<Formation> FreeCaravans()
        {
            if (_world.Army == null) yield break;
            foreach (var f in _world.Army.Formations)
                if (f.Type.IsBaggage && f.AwayOn == 0 && RouteOfCarrier(TradeMode.Land, f.Id) == null) yield return f;
        }

        public IEnumerable<Ship> FreeShips()
        {
            foreach (var s in _ships) if (s.RouteId == 0) yield return s;
        }

        /// <summary>The path a route would take with these carriers, or null if there is no way.</summary>
        public TradePath PathTo(MapSettlement partner, TradeMode mode, IReadOnlyList<int> carriers)
        {
            if (_world.Politics == null || partner == null) return null;
            var profile = Profile(mode, carriers);
            if (profile.Km <= 0) return null;
            return Routing.Find(_world.Map, _world.Politics.PlayerHome.Cell, partner.Cell, profile, IsOwnWaters);
        }

        /// <summary>Whether a cell is in (or within two cells of) your realm's land: safe from bandits and pirates.</summary>
        public bool IsOwnWaters(int x, int y)
        {
            var p = _world.Politics;
            var realm = p.RealmOf(p.PlayerHome);
            for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                {
                    int cx = x + dx, cy = y + dy;
                    if (!_world.Map.InBounds(cx, cy)) continue;
                    var t = p.TerritoryAt(cx, cy);
                    if (t != null && p.RealmOf(t) == realm) return true;
                }
            return false;
        }

        /// <summary>Goods the carriers can take on one trip.</summary>
        public int CapacityOf(TradeMode mode, IReadOnlyList<int> carriers)
        {
            int cap = 0;
            foreach (int id in carriers)
            {
                if (mode == TradeMode.Land) { var f = _world.Army?.Find(id); if (f != null) cap += f.Strength * f.Type.Carry; }
                else { var s = FindShip(id); if (s != null) cap += s.Type.Hold; }
            }
            return cap;
        }

        /// <summary>The slowest carrier sets the pace; mountains only if every beast is sure-footed.</summary>
        private TravelProfile Profile(TradeMode mode, IReadOnlyList<int> carriers)
        {
            int km = int.MaxValue; bool sure = true;
            foreach (int id in carriers)
            {
                if (mode == TradeMode.Land)
                {
                    var f = _world.Army?.Find(id);
                    if (f == null) continue;
                    km = Math.Min(km, f.Type.MarchKm);
                    sure &= f.Type.SureFooted;
                }
                else
                {
                    var s = FindShip(id);
                    if (s != null) km = Math.Min(km, s.Type.Km);
                }
            }
            return km == int.MaxValue ? default : new TravelProfile(km, mode == TradeMode.Sea, mode == TradeMode.Land && sure);
        }

        private int CountWorking(string id)
        {
            if (_world.Buildings == null || _world.Farmland == null) return 0;
            int n = 0;
            foreach (var b in _world.Buildings.All)
                if (b.Type.Id == id && _world.Farmland.HasRoad(b) && (_world.Jobs == null || _world.Jobs.Staffed(b) > 0)) n++;   // and someone to run it (D53)
            return n;
        }

        private MapSettlement Partner(TradeRoute r) =>
            _world.Politics != null && r.PartnerId >= 0 && r.PartnerId < _world.Politics.Settlements.Count ? _world.Politics.Settlements[r.PartnerId] : null;

        /// <summary>Whether a sale at <paramref name="partner"/> pays a tariff: it isn't in your realm.</summary>
        public bool PaysTariff(MapSettlement partner) => TariffFor(partner) > 0;

        /// <summary>
        /// Percent of a sale kept as tariff at <paramref name="partner"/>: none in your realm or with an ally,
        /// half with traders, triple with a realm at war with you (D51); otherwise <see cref="TariffPercent"/>.
        /// </summary>
        public int TariffFor(MapSettlement partner)
        {
            if (partner == null || _world.Politics.InPlayerRealm(partner)) return 0;
            return _world.Rivals != null ? _world.Rivals.TariffPercent(partner, TariffPercent) : TariffPercent;
        }

        // ---- Orders ----

        public CommandResult CanOpen(int partnerId, TradeMode mode, ResourceKind export, int exportUnits, ResourceKind import, int importUnits, IReadOnlyList<int> carriers)
        {
            var p = _world.Politics;
            if (p == null) return CommandResult.Reject("No world map");
            if (partnerId < 0 || partnerId >= p.Settlements.Count) return CommandResult.Reject("No such settlement");
            var partner = p.Settlements[partnerId];
            if (partner.IsPlayerHome) return CommandResult.Reject("That is your own settlement");
            if (Markets == 0) return CommandResult.Reject("Build a market (with a road) first");
            if (_routes.Count >= MaxRoutes) return CommandResult.Reject("Too many trade routes");
            if (mode == TradeMode.Land)
            {
                if (Caravanserais == 0) return CommandResult.Reject("Caravans need a caravanserai (with a road)");
                if (RoutesOf(TradeMode.Land) >= Caravanserais * RoutesPerBuilding) return CommandResult.Reject($"Each caravanserai serves {RoutesPerBuilding} routes: build another");
            }
            else
            {
                if (Harbours == 0) return CommandResult.Reject("Ships need a harbour on the sea (with a road)");
                if (RoutesOf(TradeMode.Sea) >= Harbours * RoutesPerBuilding) return CommandResult.Reject($"Each harbour serves {RoutesPerBuilding} routes: build another");
                if (!Routing.IsPort(_world.Map, partner.Cell)) return CommandResult.Reject($"{partner.Name} has no harbour on the sea");
            }
            var goods = CheckGoods(export, exportUnits, import, importUnits);
            if (!goods.Accepted) return goods;
            if (carriers == null || carriers.Count == 0) return CommandResult.Reject(mode == TradeMode.Land ? "Pick at least one caravan (baggage formation)" : "Pick at least one ship");
            var seen = new HashSet<int>();
            bool merchant = false;
            foreach (int id in carriers)
            {
                if (!seen.Add(id)) return CommandResult.Reject("A carrier is listed twice");
                if (RouteOfCarrier(mode, id) != null) return CommandResult.Reject("A carrier already works another route");
                if (mode == TradeMode.Land)
                {
                    var f = _world.Army?.Find(id);
                    if (f == null || !f.Type.IsBaggage) return CommandResult.Reject("Only pack animals and carts can be caravans");
                    if (f.Strength <= 0) return CommandResult.Reject($"{f.Name} has no beasts yet");
                }
                else
                {
                    var s = FindShip(id);
                    if (s == null) return CommandResult.Reject("No such ship");
                    merchant |= s.Type.IsMerchant;
                }
            }
            if (mode == TradeMode.Sea && !merchant) return CommandResult.Reject("Escort galleys carry no goods: add a merchant ship");
            var path = PathTo(partner, mode, carriers);
            if (path == null) return CommandResult.Reject(mode == TradeMode.Land ? $"No way over land to {partner.Name} for these beasts" : $"No sea way to {partner.Name}");
            if (path.Days > MaxTripDays) return CommandResult.Reject($"Too far: {path.Days} days each way (most {MaxTripDays})");
            return CommandResult.Ok;
        }

        private static CommandResult CheckGoods(ResourceKind export, int exportUnits, ResourceKind import, int importUnits)
        {
            if (export != ResourceKind.None && !TradeGoods.IsTradeable(export)) return CommandResult.Reject(ResourceKinds.Name(export) + " can't be traded");
            if (import != ResourceKind.None && !TradeGoods.IsTradeable(import)) return CommandResult.Reject(ResourceKinds.Name(import) + " can't be traded");
            if (exportUnits < 0 || importUnits < 0) return CommandResult.Reject("Amounts can't be negative");
            bool sends = export != ResourceKind.None && exportUnits > 0, brings = import != ResourceKind.None && importUnits > 0;
            if (!sends && !brings) return CommandResult.Reject("Choose something to sell or to buy");
            return CommandResult.Ok;
        }

        internal TradeRoute Open(int partnerId, TradeMode mode, ResourceKind export, int exportUnits, ResourceKind import, int importUnits, IReadOnlyList<int> carriers)
        {
            var r = new TradeRoute(_nextRoute++, partnerId, mode)
            {
                ExportKind = export, ExportUnits = exportUnits, ImportKind = import, ImportUnits = importUnits,
            };
            r.CarrierList.AddRange(carriers);
            if (mode == TradeMode.Sea) foreach (int id in carriers) FindShip(id).RouteId = r.Id;
            r.Path = PathTo(Partner(r), mode, carriers);
            _routes.Add(r);
            Revision++;
            return r;
        }

        public CommandResult CanSetGoods(int routeId, ResourceKind export, int exportUnits, ResourceKind import, int importUnits) =>
            FindRoute(routeId) == null ? CommandResult.Reject("No such route") : CheckGoods(export, exportUnits, import, importUnits);

        internal void SetGoods(int routeId, ResourceKind export, int exportUnits, ResourceKind import, int importUnits)
        {
            var r = FindRoute(routeId);
            r.ExportKind = export; r.ExportUnits = exportUnits; r.ImportKind = import; r.ImportUnits = importUnits;
            Revision++;
        }

        /// <summary>Closes a route now if its carriers are home, otherwise when they get back.</summary>
        internal void Close(int routeId)
        {
            var r = FindRoute(routeId);
            if (r == null) return;
            r.Closing = true;
            if (r.Phase == TripPhase.Home) Remove(r);
            Revision++;
        }

        private void Remove(TradeRoute r)
        {
            foreach (int id in r.CarrierList)
            {
                if (r.Mode == TradeMode.Land) { var f = _world.Army?.Find(id); if (f != null && f.AwayOn == -r.Id) f.AwayOn = 0; }
                else { var s = FindShip(id); if (s != null) { s.RouteId = 0; s.Away = false; } }
            }
            _routes.Remove(r);
        }

        public CommandResult CanBuildShip(ShipKind kind)
        {
            if (Shipyards == 0) return CommandResult.Reject("Ships are built at a shipyard on the sea (with a road)");
            if (_keels.Count >= 6) return CommandResult.Reject("The shipyards' order book is full");
            foreach (var (k, n) in ShipTypes.Get(kind).Cost)
                if (_world.Stockpile.Amount(k) < n) return CommandResult.Reject($"Needs {n} {ResourceKinds.Name(k).ToLowerInvariant()}");
            return CommandResult.Ok;
        }

        internal void OrderShip(ShipKind kind)
        {
            foreach (var (k, n) in ShipTypes.Get(kind).Cost) _world.Stockpile.TryTake(k, n);
            _keels.Add(kind);
            Revision++;
        }

        // ---- Days ----

        internal void Daily()
        {
            BuildShips();
            for (int i = 0; i < _routes.Count; i++)
            {
                var r = _routes[i];
                switch (r.Phase)
                {
                    case TripPhase.Home: TryDepart(r); break;
                    case TripPhase.Outbound:
                        if (--r.DaysLeft <= 0) Arrive(r);
                        break;
                    case TripPhase.Inbound:
                        if (--r.DaysLeft <= 0) ComeHome(r);
                        break;
                }
                if (r.Closing && r.Phase == TripPhase.Home) { Remove(r); i--; Revision++; }
            }
        }

        private void BuildShips()
        {
            if (_keels.Count == 0) return;
            int yards = Shipyards;
            if (yards == 0) return;
            KeelProgress += yards;
            var type = ShipTypes.Get(_keels[0]);
            if (KeelProgress < type.BuildDays) return;
            KeelProgress = 0;
            _keels.RemoveAt(0);
            var ship = new Ship(_nextShip, ShipNames[(_nextShip - 1) % ShipNames.Length] + ((_nextShip - 1) / ShipNames.Length > 0 ? " " + ((_nextShip - 1) / ShipNames.Length + 1) : ""), type.Kind, _world.Date.Day);
            _nextShip++;
            _ships.Add(ship);
            Say($"The {type.Name.ToLowerInvariant()} {ship.Name} is launched");
            Revision++;
        }

        private void TryDepart(TradeRoute r)
        {
            if (r.Closing) return;
            var partner = Partner(r);
            string wait = null;
            if (partner == null) wait = "The partner is gone";
            else if (Markets == 0) wait = "No market with a road";
            else if (r.Mode == TradeMode.Land && Caravanserais == 0) wait = "No caravanserai with a road";
            else if (r.Mode == TradeMode.Sea && Harbours == 0) wait = "No harbour with a road";
            else if (r.Mode == TradeMode.Sea && !SeaOpen) wait = "Winter: the sea is closed";
            if (wait == null)
            {
                // Carriers must all be home (a formation may be away with the army).
                r.CarrierList.RemoveAll(id => r.Mode == TradeMode.Land ? _world.Army?.Find(id) == null : FindShip(id) == null);
                if (r.CarrierList.Count == 0) wait = "No carriers left";
                else if (r.Mode == TradeMode.Land)
                    foreach (int id in r.CarrierList) { var f = _world.Army.Find(id); if (f.AwayOn != 0) { wait = f.Name + " is away"; break; } }
            }
            int cap = wait == null ? CapacityOf(r.Mode, r.CarrierList) : 0;
            if (wait == null && cap <= 0) wait = "The carriers have no room";
            if (wait == null)
            {
                r.Path = PathTo(partner, r.Mode, r.CarrierList);
                if (r.Path == null) wait = "No way to get there";
            }
            int load = 0;
            long purse = 0;
            if (wait == null)
            {
                var market = MarketOf(partner);
                if (r.ExportKind != ResourceKind.None) load = Math.Min(Math.Min(r.ExportUnits, cap), _world.Stockpile.Amount(r.ExportKind));
                if (r.ImportKind != ResourceKind.None && r.ImportUnits > 0)
                {
                    // Gold to buy the imports: their price, less what today's cargo should fetch, with a tenth to spare.
                    long need = (long)Math.Min(r.ImportUnits, cap) * market.Ask(r.ImportKind) * 11 / 10;
                    if (load > 0) need -= (long)load * market.Bid(r.ExportKind) * (100 - TariffFor(partner)) / 100;
                    int gold = (int)Math.Min(_world.Stockpile.Amount(ResourceKind.GoldMetal), Math.Max(0, (need + TradeGoods.CoinPerGold - 1) / TradeGoods.CoinPerGold));
                    purse = (long)gold * TradeGoods.CoinPerGold;
                }
                if (load == 0 && purse == 0) wait = r.ExportKind != ResourceKind.None && r.ExportUnits > 0 ? $"No {ResourceKinds.Name(r.ExportKind).ToLowerInvariant()} to sell" : "No gold to buy with";
            }
            if (r.Waiting != wait) { r.Waiting = wait; Revision++; }
            if (wait != null) return;

            if (load > 0) _world.Stockpile.TryTake(r.ExportKind, load);
            if (purse > 0) _world.Stockpile.TryTake(ResourceKind.GoldMetal, (int)(purse / TradeGoods.CoinPerGold));
            r.CargoOut = load; r.CargoBack = 0; r.Purse = purse; r.Capacity = cap;
            r.Phase = TripPhase.Outbound;
            r.DaysLeft = r.Path.Days;
            foreach (int id in r.CarrierList)
            {
                if (r.Mode == TradeMode.Land) _world.Army.Find(id).AwayOn = -r.Id;
                else FindShip(id).Away = true;
            }
            Revision++;
        }

        /// <summary>At the partner's market: sell what came, buy what was asked for, and turn for home.</summary>
        private void Arrive(TradeRoute r)
        {
            var partner = Partner(r);
            Hazards(r, outbound: true);
            long money = r.Purse;
            long sales = 0, tariff = 0;
            if (partner != null)
            {
                var market = MarketOf(partner);
                if (r.CargoOut > 0)
                {
                    sales = market.Sell(r.ExportKind, r.CargoOut);
                    tariff = sales * TariffFor(partner) / 100;
                    money += sales - tariff;
                }
                int bought = 0;
                long before = money;
                // Buy no more than the stores at home have room for (D38) today.
                if (r.ImportKind != ResourceKind.None && r.ImportUnits > 0)
                    bought = market.Buy(r.ImportKind, Math.Min(Math.Min(r.ImportUnits, r.Capacity), _world.Stockpile.Room(r.ImportKind)), ref money);
                r.CargoBack = bought;
                ThisMonth.Purchases += before - money;
                r.LastTrip = $"Sold {r.CargoOut} {Low(r.ExportKind)} for {TradeGoods.Gold(sales)} gold"
                    + (tariff > 0 ? $" ({TradeGoods.Gold(tariff)} tariff)" : "")
                    + (r.ImportKind != ResourceKind.None && r.ImportUnits > 0 ? $", bought {bought} {Low(r.ImportKind)} for {TradeGoods.Gold(before - money)}" : "");
            }
            ThisMonth.Sales += sales;
            ThisMonth.Tariffs += tariff;
            r.LastTripCoin = sales - tariff - (r.Purse - money);   // provisional until the purse is home
            r.CargoOut = 0;
            r.Purse = money;
            r.Phase = TripPhase.Inbound;
            r.DaysLeft = r.Path.Days;
            Revision++;
        }

        private void ComeHome(TradeRoute r)
        {
            Hazards(r, outbound: false);
            if (r.CargoBack > 0)
            {
                int room = _world.Stockpile.Room(r.ImportKind);
                if (room < r.CargoBack) Say($"{r.CargoBack - room} {Low(r.ImportKind)} spoiled on the quay: the stores are full");
                _world.Stockpile.Add(r.ImportKind, r.CargoBack);
            }
            _coinCarry += r.Purse;
            // Gold waits in the trade chest when the strongrooms are full (D38) and is banked when there is room.
            int gold = (int)Math.Min(_coinCarry / TradeGoods.CoinPerGold, _world.Stockpile.Room(ResourceKind.GoldMetal));
            if (gold > 0) { _world.Stockpile.Add(ResourceKind.GoldMetal, gold); _coinCarry -= (long)gold * TradeGoods.CoinPerGold; }
            r.CargoBack = 0; r.Purse = 0;
            r.Trips++;
            ThisMonth.Trips++;
            r.Phase = TripPhase.Home;
            foreach (int id in r.CarrierList)
            {
                if (r.Mode == TradeMode.Land) { var f = _world.Army?.Find(id); if (f != null && f.AwayOn == -r.Id) f.AwayOn = 0; }
                else { var s = FindShip(id); if (s != null) s.Away = false; }
            }
            Revision++;
        }

        /// <summary>Bandits, pirates and storms on one leg of a trip. Losses take cargo, gold, beasts or ships.</summary>
        private void Hazards(TradeRoute r, bool outbound)
        {
            var partner = Partner(r);
            string where = partner != null ? (outbound ? "on the way to " : "on the way back from ") + partner.Name : "on the road";
            if (r.Mode == TradeMode.Land)
            {
                int chance = BanditPercent(r.Path.WildKm);
                if (chance == 0 || _rng.NextInt(100) >= chance) return;
                LoseShare(r, 50, outbound);
                foreach (int id in r.CarrierList)
                {
                    var f = _world.Army?.Find(id);
                    if (f != null && f.Strength > 1) f.Strength -= Math.Max(1, f.Strength / 10);
                }
                Say($"Bandits robbed the caravan {where}");
                return;
            }

            int escorts = 0;
            var merchants = new List<Ship>();
            foreach (int id in r.CarrierList)
            {
                var s = FindShip(id);
                if (s == null) continue;
                if (s.Type.IsMerchant) merchants.Add(s); else escorts++;
            }
            int month = _world.Date.Month;
            if ((month == StormMonthA || month == StormMonthB) && _rng.NextInt(100) < StormPercent)
            {
                var all = new List<Ship>();
                foreach (int id in r.CarrierList) { var s = FindShip(id); if (s != null) all.Add(s); }
                if (all.Count > 0) SinkOne(r, all[_rng.NextInt(all.Count)], outbound, $"was lost in a storm {where}");
            }
            int pirates = PiracyPercent(r.Path.WildKm, escorts);
            if (pirates > 0 && merchants.Count > 0 && _rng.NextInt(100) < pirates)
            {
                merchants.RemoveAll(s => !_ships.Contains(s));
                if (merchants.Count > 0) SinkOne(r, merchants[_rng.NextInt(merchants.Count)], outbound, $"was taken by pirates {where}");
            }
        }

        /// <summary>Chance in a hundred that bandits strike a caravan on one leg: 1 + 1 per 150 km outside your realm, at most 25.</summary>
        public static int BanditPercent(int wildKm) => wildKm <= 0 ? 0 : Math.Min(25, 1 + wildKm / 150);

        /// <summary>Chance in a hundred that pirates take a merchant on one leg: 1 per 200 km of wild sea, at most 20, halved by each of up to two escort galleys.</summary>
        public static int PiracyPercent(int wildKm, int escorts)
        {
            int p = Math.Min(20, Math.Max(0, wildKm) / 200);
            for (int i = 0; i < Math.Min(2, escorts); i++) p /= 2;
            return p;
        }

        private void SinkOne(TradeRoute r, Ship ship, bool outbound, string what)
        {
            int capBefore = Math.Max(1, r.Capacity);
            int share = ship.Type.IsMerchant ? (int)Math.Min(100, (long)ship.Type.Hold * 100 / capBefore) : 0;
            if (share > 0) LoseShare(r, share, outbound);
            r.Capacity = Math.Max(0, r.Capacity - ship.Type.Hold);
            r.CarrierList.Remove(ship.Id);
            _ships.Remove(ship);
            Say($"The {ship.Type.Name.ToLowerInvariant()} {ship.Name} {what}");
        }

        private void LoseShare(TradeRoute r, int percent, bool outbound)
        {
            var market = HomeMarket;
            if (outbound)
            {
                int lost = r.CargoOut * percent / 100;
                if (lost > 0 && market != null) ThisMonth.Lost += (long)lost * market.MidPrice(r.ExportKind);
                r.CargoOut -= lost;
            }
            else
            {
                int lost = r.CargoBack * percent / 100;
                if (lost > 0 && market != null) ThisMonth.Lost += (long)lost * market.MidPrice(r.ImportKind);
                r.CargoBack -= lost;
            }
            long gold = r.Purse * percent / 100;
            ThisMonth.Lost += gold;
            r.Purse -= gold;
        }

        /// <summary>Crews are paid; markets' gluts and shortages ease; the month goes into the ledger.</summary>
        internal void Monthly()
        {
            int bank = (int)Math.Min(_coinCarry / TradeGoods.CoinPerGold, _world.Stockpile.Room(ResourceKind.GoldMetal));
            if (bank > 0) { _world.Stockpile.Add(ResourceKind.GoldMetal, bank); _coinCarry -= (long)bank * TradeGoods.CoinPerGold; }
            int pay = 0;
            foreach (var s in _ships) pay += s.Type.PayPerMonth;
            if (pay > 0)
            {
                int paid = Math.Min(pay, _world.Stockpile.Amount(ResourceKind.GoldMetal));
                _world.Stockpile.TryTake(ResourceKind.GoldMetal, paid);
                ThisMonth.Wages += (long)paid * TradeGoods.CoinPerGold;
                if (paid < pay) Say($"Crews went {pay - paid} gold unpaid this month");
            }
            foreach (var m in _markets.Values) m.Ease();
            ThisMonth.Month = _world.Date.Day / GameDate.DaysPerMonth;
            _history.Add(ThisMonth);
            if (_history.Count > 12) _history.RemoveAt(0);
            ThisMonth = new TradeMonth();
            Revision++;
        }

        private void Say(string text)
        {
            _news.Add($"{_world.Date}: {text}");
            if (_news.Count > 20) _news.RemoveAt(0);
        }

        private static string Low(ResourceKind k) => ResourceKinds.Name(k).ToLowerInvariant();

        private static readonly string[] ShipNames =
        {
            "Nike", "Tyche", "Eirene", "Fortuna", "Thalassa", "Galene", "Euploia", "Concordia", "Delphis", "Aura",
            "Hermes", "Pax", "Isis", "Victoria", "Hygieia", "Nereis", "Kymothoe", "Felicitas", "Selene", "Spes",
        };
    }

    // ---- Commands ----

    /// <summary>Opens a standing trade route to another settlement (D40 land, D41 sea).</summary>
    public sealed class OpenTradeRouteCommand : ICommand
    {
        public readonly int PartnerId;
        public readonly TradeMode Mode;
        public readonly ResourceKind Export, Import;
        public readonly int ExportUnits, ImportUnits;
        public readonly int[] Carriers;

        public OpenTradeRouteCommand(int partnerId, TradeMode mode, ResourceKind export, int exportUnits, ResourceKind import, int importUnits, params int[] carriers)
        {
            PartnerId = partnerId; Mode = mode; Export = export; ExportUnits = exportUnits; Import = import; ImportUnits = importUnits;
            Carriers = carriers ?? Array.Empty<int>();
        }

        public CommandResult Validate(World world) => world.Trade == null ? CommandResult.Reject("No trade here")
            : world.Trade.CanOpen(PartnerId, Mode, Export, ExportUnits, Import, ImportUnits, Carriers);

        public void Apply(World world) => world.Trade.Open(PartnerId, Mode, Export, ExportUnits, Import, ImportUnits, Carriers);
    }

    /// <summary>Changes what a route sells and buys, from its next trip.</summary>
    public sealed class SetTradeGoodsCommand : ICommand
    {
        public readonly int RouteId;
        public readonly ResourceKind Export, Import;
        public readonly int ExportUnits, ImportUnits;

        public SetTradeGoodsCommand(int routeId, ResourceKind export, int exportUnits, ResourceKind import, int importUnits)
        {
            RouteId = routeId; Export = export; ExportUnits = exportUnits; Import = import; ImportUnits = importUnits;
        }

        public CommandResult Validate(World world) => world.Trade == null ? CommandResult.Reject("No trade here")
            : world.Trade.CanSetGoods(RouteId, Export, ExportUnits, Import, ImportUnits);

        public void Apply(World world) => world.Trade.SetGoods(RouteId, Export, ExportUnits, Import, ImportUnits);
    }

    /// <summary>Closes a route: at once if its carriers are home, otherwise when they return.</summary>
    public sealed class CloseTradeRouteCommand : ICommand
    {
        public readonly int RouteId;
        public CloseTradeRouteCommand(int routeId) { RouteId = routeId; }

        public CommandResult Validate(World world) =>
            world.Trade?.FindRoute(RouteId) == null ? CommandResult.Reject("No such route") : CommandResult.Ok;

        public void Apply(World world) => world.Trade.Close(RouteId);
    }

    /// <summary>Orders a ship from the shipyards; its materials are taken now.</summary>
    public sealed class BuildShipCommand : ICommand
    {
        public readonly ShipKind Kind;
        public BuildShipCommand(ShipKind kind) { Kind = kind; }

        public CommandResult Validate(World world) => world.Trade == null ? CommandResult.Reject("No trade here") : world.Trade.CanBuildShip(Kind);

        public void Apply(World world) => world.Trade.OrderShip(Kind);
    }
}
