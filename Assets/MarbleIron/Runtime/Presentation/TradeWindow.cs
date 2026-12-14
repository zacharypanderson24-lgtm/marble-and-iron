using System.Collections.Generic;
using System.Linq;
using MarbleIron.Sim;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Geography;
using MarbleIron.Sim.Military;
using MarbleIron.Sim.Trade;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// The trade window (D40, D41), opened from the Trade button under the Court button, or from a settlement on the
    /// world map. Tabs: Routes (open routes and their trips), New route (partner, by land or sea, carriers, what to
    /// sell and buy, with the estimate), Markets (a partner's prices beside yours), Fleet (ships, the shipyard's
    /// orders, caravans) and Ledger (monthly sales, purchases, tariffs, wages, losses and news). The game keeps
    /// running while it is open. A dev-quality IMGUI window until the real UI (1.10); sized for touch and mouse.
    /// </summary>
    public sealed class TradeWindow : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;

        private enum Tab { Routes, NewRoute, Markets, Fleet, Ledger }
        private static readonly string[] TabNames = { "Routes", "New route", "Markets", "Fleet", "Ledger" };

        private bool _open;
        private Tab _tab;
        private Vector2 _scroll;
        private string _message;
        private float _messageUntil;
        private GUIStyle _title, _button, _label, _small, _bold;
        private readonly object _panelKey = new object();

        // The new-route form.
        private int _partnerId = -1;
        private TradeMode _mode;
        private readonly HashSet<int> _carriers = new HashSet<int>();
        private int _export = -1, _import = -1;   // index into TradeGoods.All, −1 none
        private int _exportUnits = 500, _importUnits = 200;

        public bool IsOpen => _open;
        public void Toggle() => _open = !_open;

        /// <summary>Opens the window on a new route to <paramref name="partner"/> (from the world map).</summary>
        public void OpenFor(MapSettlement partner)
        {
            _open = true;
            _tab = Tab.NewRoute;
            if (partner != null && partner.Id != _partnerId) { _partnerId = partner.Id; _carriers.Clear(); }
            var w = game?.Simulation?.World;
            if (w?.Map != null && partner != null && !Routing.IsPort(w.Map, partner.Cell)) _mode = TradeMode.Land;
        }

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
        }

        private void Start()
        {
            if (game != null) game.WorldReplaced += _ => { _partnerId = -1; _carriers.Clear(); _open = false; };
        }

        private void OnDisable()
        {
            PointerBlock.Clear(this);
            PointerBlock.Clear(_panelKey);
        }

        private void OnGUI()
        {
            var sim = game != null ? game.Simulation : null;
            var trade = sim?.World.Trade;
            if (trade == null || MainMenu.AnyOpen || sim.World.Battle != null) { OnDisable(); return; }
            float scale = Mathf.Max(1f, Screen.dpi / 160f);
            if (_button == null)
            {
                _title = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
                _title.normal.textColor = new Color(0.96f, 0.9f, 0.76f);
                _label = new GUIStyle(GUI.skin.label) { fontSize = 15, richText = true };
                _label.normal.textColor = Color.white;
                _bold = new GUIStyle(_label) { fontStyle = FontStyle.Bold };
                _small = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true, richText = true };
                _small.normal.textColor = new Color(0.82f, 0.82f, 0.82f);
                _button = new GUIStyle(GUI.skin.button) { fontSize = 16 };
            }
            GUI.depth = _open ? -6 : 0;   // above the world map when open from it
            var safe = Screen.safeArea;
            GUI.matrix = Matrix4x4.TRS(new Vector3(safe.x, Screen.height - safe.yMax, 0), Quaternion.identity, Vector3.one * scale);
            float w = safe.width / scale, h = safe.height / scale;

            // The button, under the Court button (hidden behind the world map unless the window is open).
            if (!WorldMapWindow.AnyOpen || _open)
            {
                var br = new Rect(w - 110, 158, 102, 44);
                PointerBlock.Set(this, ToScreen(br, safe, scale));
                GUI.color = _open ? new Color(1f, 0.85f, 0.4f) : Color.white;
                if (GUI.Button(br, $"Trade {trade.Routes.Count}", _button)) Toggle();
                GUI.color = Color.white;
            }
            else PointerBlock.Clear(this);
            if (!_open) { PointerBlock.Clear(_panelKey); return; }

            float pw = Mathf.Min(720f, w - 16f), ph = Mathf.Min(640f, h - 218f);
            var panel = new Rect((w - pw) * 0.5f, 210, pw, ph);
            PointerBlock.Set(_panelKey, ToScreen(panel, safe, scale));
            GUI.Box(panel, GUIContent.none);
            GUI.Box(panel, GUIContent.none);
            GUI.Box(panel, GUIContent.none);   // three times: it may sit over the world map
            float x = panel.x + 14, y = panel.y + 10, iw = pw - 28;

            if (GUI.Button(new Rect(panel.xMax - 52, panel.y + 8, 44, 36), "X", _button)) { _open = false; return; }
            float tw = Mathf.Min(124f, (iw - 60) / TabNames.Length);
            for (int i = 0; i < TabNames.Length; i++)
            {
                GUI.color = (int)_tab == i ? new Color(1f, 0.85f, 0.4f) : Color.white;
                if (GUI.Button(new Rect(x + i * (tw + 4), y, tw, 38), TabNames[i], _button)) { _tab = (Tab)i; _scroll = Vector2.zero; }
            }
            GUI.color = Color.white;
            y += 46;
            if (_message != null && Time.unscaledTime < _messageUntil) GUI.Label(new Rect(x, y, iw, 20), _message, _small);
            y += 22;

            var view = new Rect(x, y, iw, panel.yMax - y - 10);
            float contentH = _tab switch
            {
                Tab.Routes => 160 + trade.Routes.Count * 96,
                Tab.NewRoute => 640 + 40 * (trade.FreeCaravans().Count() + trade.FreeShips().Count()),
                Tab.Markets => 120 + TradeGoods.All.Count * 24,
                Tab.Fleet => 300 + trade.Ships.Count * 26 + 60 * ShipTypes.All.Count + (sim.World.Army?.Formations.Count ?? 0) * 24,
                _ => 260 + 26 * 13 + trade.News.Count * 20,
            };
            _scroll = GUI.BeginScrollView(view, _scroll, new Rect(0, 0, iw - 20, contentH));
            float cw = iw - 20;
            switch (_tab)
            {
                case Tab.Routes: DrawRoutes(sim, cw); break;
                case Tab.NewRoute: DrawNewRoute(sim, cw); break;
                case Tab.Markets: DrawMarkets(sim, cw); break;
                case Tab.Fleet: DrawFleet(sim, cw); break;
                default: DrawLedger(sim, cw); break;
            }
            GUI.EndScrollView();
        }

        // ---- Routes ----

        private void DrawRoutes(Simulation sim, float w)
        {
            var world = sim.World;
            var t = world.Trade;
            float y = 0;
            GUI.Label(new Rect(0, y, w, 22), $"Markets {t.Markets} · caravanserais {t.Caravanserais} ({t.RoutesOf(TradeMode.Land)}/{t.Caravanserais * TradeSystem.RoutesPerBuilding} land routes)"
                + $" · harbours {t.Harbours} ({t.RoutesOf(TradeMode.Sea)}/{t.Harbours * TradeSystem.RoutesPerBuilding} sea routes)", _label); y += 22;
            GUI.Label(new Rect(0, y, w, 20), (t.SeaOpen ? "The sea is open." : "<color=#ffbb77>Winter: no ship leaves port until month 1.</color>")
                + $" · {world.Stockpile.Amount(ResourceKind.GoldMetal)} gold in store"
                + (t.Chest >= TradeGoods.CoinPerGold ? $" · <color=#ffbb77>{TradeGoods.Gold(t.Chest)} gold waiting for room in the strongrooms</color>" : ""), _small); y += 26;
            if (t.Markets == 0)
            {
                GUI.Label(new Rect(0, y, w, 60), "Trade starts with a market: build one from the Trade tab of the build bar, beside a road. Caravans also need a caravanserai; ships a harbour on the sea, and a shipyard to build them.", _small);
                y += 64;
            }
            if (t.Routes.Count == 0) { GUI.Label(new Rect(0, y, w, 22), "No routes yet. Open one from New route, or tap a settlement on the world map.", _small); return; }
            TradeRoute close = null;
            foreach (var r in t.Routes)
            {
                var partner = world.Politics.Settlements[r.PartnerId];
                string by = r.Mode == TradeMode.Land ? "by land" : "by sea";
                GUI.Label(new Rect(0, y, w - 100, 22), $"<b>{partner.Name}</b> {by} · {Carriers(world, r)}", _label);
                if (!r.Closing && GUI.Button(new Rect(w - 92, y, 92, 34), "Close", _button)) close = r;
                y += 22;
                GUI.Label(new Rect(0, y, w - 100, 20), Goods(r.ExportKind, r.ExportUnits, "sells") + " · " + Goods(r.ImportKind, r.ImportUnits, "buys")
                    + (r.Path != null ? $" · {r.Path.Days} days each way" : ""), _small); y += 20;
                string state = r.Closing ? "Closing when home"
                    : r.Phase == TripPhase.Outbound ? $"On the way there, {r.DaysLeft} days to go with {r.CargoOut} {Low(r.ExportKind)}"
                    : r.Phase == TripPhase.Inbound ? $"On the way back, {r.DaysLeft} days to go with {r.CargoBack} {Low(r.ImportKind)}"
                    : r.Waiting != null ? $"<color=#ffbb77>Waiting: {r.Waiting}</color>" : "Loading";
                GUI.Label(new Rect(0, y, w, 20), state, _small); y += 20;
                GUI.Label(new Rect(0, y, w, 20), r.Trips == 0 ? "No trips yet" : $"{r.Trips} trips · last: {r.LastTrip}", _small); y += 34;
            }
            if (close != null) Report(sim.Submit(new CloseTradeRouteCommand(close.Id)), "Route closed");
        }

        private static string Carriers(World world, TradeRoute r)
        {
            var names = new List<string>();
            foreach (int id in r.Carriers)
            {
                if (r.Mode == TradeMode.Land) { var f = world.Army?.Find(id); if (f != null) names.Add($"{f.Name} ({f.Strength})"); }
                else { var s = world.Trade.FindShip(id); if (s != null) names.Add(s.ToString()); }
            }
            return names.Count == 0 ? "no carriers" : string.Join(", ", names);
        }

        private static string Goods(ResourceKind k, int units, string verb) =>
            k == ResourceKind.None || units == 0 ? (verb == "sells" ? "sells nothing" : "buys nothing") : $"{verb} {units} {Low(k)}";

        // ---- New route ----

        private void DrawNewRoute(Simulation sim, float w)
        {
            var world = sim.World;
            var t = world.Trade;
            var p = world.Politics;
            float y = 0;

            // Partner: the one picked on the map, or one of the nearest.
            var partner = _partnerId >= 0 && _partnerId < p.Settlements.Count ? p.Settlements[_partnerId] : null;
            GUI.Label(new Rect(0, y, w, 24), "Partner", _title); y += 28;
            GUI.Label(new Rect(0, y, w, 22), partner == null ? "Pick a settlement (or tap one on the world map):" : $"<b>{partner.Name}</b>, {MapSettlement.KindName(partner.Kind).ToLowerInvariant()} of {partner.Size:N0} · {p.RealmName(p.RealmOf(partner))}"
                + (partner != null && t.PaysTariff(partner) ? $" · {TradeSystem.TariffPercent}% tariff" : partner != null ? " · no tariff" : ""), _label); y += 26;
            var home = p.PlayerHome;
            var near = p.Settlements.Where(s => !s.IsPlayerHome).OrderBy(s => WorldPolitics.Distance2(s, home.Cell.X, home.Cell.Y)).Take(8).ToList();
            for (int i = 0; i < near.Count; i++)
            {
                var s = near[i];
                GUI.color = s == partner ? new Color(1f, 0.85f, 0.4f) : Color.white;
                string port = Routing.IsPort(world.Map, s.Cell) ? " (port)" : "";
                if (GUI.Button(new Rect(i % 4 * (w / 4), y + i / 4 * 40, w / 4 - 6, 36), s.Name + port, _button)) { _partnerId = s.Id; _carriers.Clear(); }
            }
            GUI.color = Color.white;
            y += 84;
            if (partner == null) return;

            // By land or sea.
            GUI.Label(new Rect(0, y, w, 24), "How", _title); y += 28;
            for (int i = 0; i < 2; i++)
            {
                var m = (TradeMode)i;
                GUI.color = _mode == m ? new Color(1f, 0.85f, 0.4f) : Color.white;
                if (GUI.Button(new Rect(i * 170, y, 160, 36), m == TradeMode.Land ? "Caravan (land)" : "Ships (sea)", _button) && _mode != m) { _mode = m; _carriers.Clear(); }
            }
            GUI.color = Color.white;
            y += 44;

            // Carriers.
            bool any = false;
            if (_mode == TradeMode.Land)
            {
                foreach (var f in t.FreeCaravans())
                {
                    any = true;
                    bool on = _carriers.Contains(f.Id);
                    bool now = GUI.Toggle(new Rect(0, y, w, 34), on, $"  {f.Name}: {f.Strength} × {f.Type.Carry} = {f.Strength * f.Type.Carry} goods · {f.Type.MarchKm} km a day" + (f.Type.SureFooted ? " · crosses mountains" : ""), _button);
                    if (now != on) { if (now) _carriers.Add(f.Id); else _carriers.Remove(f.Id); }
                    y += 38;
                }
                if (!any) { GUI.Label(new Rect(0, y, w, 40), "No free caravans. Raise pack donkeys, mules, ox carts or horse wagons in the Army window.", _small); y += 42; }
            }
            else
            {
                foreach (var s in t.FreeShips())
                {
                    any = true;
                    bool on = _carriers.Contains(s.Id);
                    bool now = GUI.Toggle(new Rect(0, y, w, 34), on, $"  {s}: " + (s.Type.IsMerchant ? $"hold {s.Type.Hold}" : "escort, halves the pirate risk") + $" · {s.Type.Km} km a day", _button);
                    if (now != on) { if (now) _carriers.Add(s.Id); else _carriers.Remove(s.Id); }
                    y += 38;
                }
                if (!any) { GUI.Label(new Rect(0, y, w, 40), "No free ships. Build them at a shipyard (Fleet tab).", _small); y += 42; }
            }
            _carriers.RemoveWhere(id => _mode == TradeMode.Land ? world.Army?.Find(id) == null : t.FindShip(id) == null);

            // Goods.
            var market = t.MarketOf(partner);
            GUI.Label(new Rect(0, y, w, 24), "Goods each trip", _title); y += 28;
            y = GoodsRow(world, y, w, "Sell", ref _export, ref _exportUnits, k => $"they pay {TradeGoods.Gold(market.Bid(k))} gold each · you have {world.Stockpile.Amount(k)}");
            y = GoodsRow(world, y, w, "Buy", ref _import, ref _importUnits, k => $"they charge {TradeGoods.Gold(market.Ask(k))} gold each");

            // The estimate and the order.
            var carriers = _carriers.ToArray();
            int cap = t.CapacityOf(_mode, carriers);
            var path = carriers.Length > 0 ? t.PathTo(partner, _mode, carriers) : null;
            var ex = _export < 0 ? ResourceKind.None : TradeGoods.All[_export];
            var im = _import < 0 ? ResourceKind.None : TradeGoods.All[_import];
            string est = carriers.Length == 0 ? "Pick carriers to see the trip."
                : path == null ? "<color=#ffbb77>No way there with these carriers.</color>"
                : $"{path.Days} days each way ({path.Km} km, {path.WildKm} km outside your lands) · room for {cap} goods · "
                  + (_mode == TradeMode.Land ? $"bandits {TradeSystem.BanditPercent(path.WildKm)}% a leg"
                     : $"pirates {TradeSystem.PiracyPercent(path.WildKm, carriers.Count(id => t.FindShip(id) is Ship s && !s.Type.IsMerchant))}% a leg");
            if (path != null && ex != ResourceKind.None)
            {
                int load = Mathf.Min(_exportUnits, cap);
                long coin = (long)load * market.Bid(ex) * (t.PaysTariff(partner) ? 100 - TradeSystem.TariffPercent : 100) / 100;
                est += $"\nA full load of {load} {Low(ex)} fetches about {TradeGoods.Gold(coin)} gold after tariff.";
            }
            GUI.Label(new Rect(0, y, w, 44), est, _small); y += 48;
            var check = t.CanOpen(partner.Id, _mode, ex, _exportUnits, im, _importUnits, carriers);
            GUI.enabled = check.Accepted;
            if (GUI.Button(new Rect(0, y, 200, 40), "Open route", _button))
            {
                Report(sim.Submit(new OpenTradeRouteCommand(partner.Id, _mode, ex, _exportUnits, im, _importUnits, carriers)), $"Route to {partner.Name} opened");
                _carriers.Clear();
                _tab = Tab.Routes;
            }
            GUI.enabled = true;
            if (!check.Accepted) GUI.Label(new Rect(210, y, w - 210, 40), $"<color=#ffbb77>{check.Reason}</color>", _small);
        }

        /// <summary>A row: label, ‹ good › and − amount +.</summary>
        private float GoodsRow(World world, float y, float w, string label, ref int index, ref int units, System.Func<ResourceKind, string> note)
        {
            int n = TradeGoods.All.Count;
            GUI.Label(new Rect(0, y + 8, 50, 22), label, _bold);
            if (GUI.Button(new Rect(52, y, 40, 36), "‹", _button)) index = index <= -1 ? n - 1 : index - 1;
            string name = index < 0 ? "Nothing" : ResourceKinds.Name(TradeGoods.All[index]);
            GUI.Label(new Rect(98, y + 8, 120, 22), name, _label);
            if (GUI.Button(new Rect(222, y, 40, 36), "›", _button)) index = index >= n - 1 ? -1 : index + 1;
            if (GUI.Button(new Rect(280, y, 40, 36), "−", _button)) units = Mathf.Max(0, units - Step(units, false));
            GUI.Label(new Rect(326, y + 8, 60, 22), units.ToString(), _label);
            if (GUI.Button(new Rect(386, y, 40, 36), "+", _button)) units = Mathf.Min(100000, units + Step(units, true));
            if (index >= 0) GUI.Label(new Rect(436, y, w - 436, 40), note(TradeGoods.All[index]), _small);
            return y + 42;
        }

        private static int Step(int units, bool up) => units > 2000 || (units == 2000 && up) ? 1000 : units > 500 || (units == 500 && up) ? 250 : units > 100 || (units == 100 && up) ? 100 : 25;

        // ---- Markets ----

        private void DrawMarkets(Simulation sim, float w)
        {
            var world = sim.World;
            var t = world.Trade;
            var p = world.Politics;
            var partner = _partnerId >= 0 && _partnerId < p.Settlements.Count ? p.Settlements[_partnerId] : null;
            float y = 0;
            if (partner == null) { GUI.Label(new Rect(0, y, w, 40), "Pick a partner in New route, or tap a settlement on the world map, to see its prices.", _small); return; }
            var m = t.MarketOf(partner);
            var homeM = t.HomeMarket;
            GUI.Label(new Rect(0, y, w, 24), $"{partner.Name}'s market", _title); y += 28;
            GUI.Label(new Rect(0, y, w, 34), "Gold per unit. They pay you the bid and charge you the ask. Your own land's price is what the goods are worth at home. Selling much makes a market glutted; buying makes it short; both ease month by month.", _small); y += 38;
            float c1 = 150, c2 = 240, c3 = 330, c4 = 420, c5 = 520;
            GUI.Label(new Rect(0, y, 140, 20), "<b>Good</b>", _small);
            GUI.Label(new Rect(c1, y, 90, 20), "<b>They pay</b>", _small);
            GUI.Label(new Rect(c2, y, 90, 20), "<b>They charge</b>", _small);
            GUI.Label(new Rect(c3, y, 90, 20), "<b>At home</b>", _small);
            GUI.Label(new Rect(c4, y, 100, 20), "<b>Your stock</b>", _small);
            GUI.Label(new Rect(c5, y, w - c5, 20), "<b>Note</b>", _small);
            y += 22;
            foreach (var k in TradeGoods.All)
            {
                int pct = m.PricePercent(k);
                string tint = pct <= -25 ? "#9fe39f" : pct >= 25 ? "#ffbb77" : "#dddddd";
                GUI.Label(new Rect(0, y, 140, 22), $"<color={tint}>{ResourceKinds.Name(k)}</color>", _label);
                GUI.Label(new Rect(c1, y, 90, 22), TradeGoods.Gold(m.Bid(k)), _label);
                GUI.Label(new Rect(c2, y, 90, 22), TradeGoods.Gold(m.Ask(k)), _label);
                GUI.Label(new Rect(c3, y, 90, 22), homeM != null ? TradeGoods.Gold(homeM.MidPrice(k)) : "-", _label);
                GUI.Label(new Rect(c4, y, 90, 22), world.Stockpile.Amount(k).ToString("N0"), _label);
                string note = m.GlutPercent(k) > 0 ? $"glutted −{m.GlutPercent(k)}%" : m.ShortagePercent(k) > 0 ? $"short +{m.ShortagePercent(k)}%" : pct <= -25 ? "plentiful" : pct >= 25 ? "scarce" : "";
                GUI.Label(new Rect(c5, y + 3, w - c5, 20), note, _small);
                y += 24;
            }
        }

        // ---- Fleet ----

        private void DrawFleet(Simulation sim, float w)
        {
            var world = sim.World;
            var t = world.Trade;
            float y = 0;
            GUI.Label(new Rect(0, y, w, 24), "Ships", _title); y += 28;
            if (t.Ships.Count == 0) { GUI.Label(new Rect(0, y, w, 22), "None yet.", _small); y += 24; }
            int wages = 0;
            foreach (var s in t.Ships)
            {
                wages += s.Type.PayPerMonth;
                var r = s.RouteId != 0 ? t.FindRoute(s.RouteId) : null;
                string where = s.Away ? "at sea" : "in harbour";
                string route = r != null ? $"sails to {world.Politics.Settlements[r.PartnerId].Name}" : "idle";
                GUI.Label(new Rect(0, y, w, 24), $"<b>{s}</b> · {where} · {route} · crew {s.Type.Crew}", _label); y += 26;
            }
            if (wages > 0) { GUI.Label(new Rect(0, y, w, 20), $"Crews cost {wages} gold a month.", _small); y += 22; }

            y += 6;
            GUI.Label(new Rect(0, y, w, 24), "Shipyard", _title); y += 28;
            GUI.Label(new Rect(0, y, w, 20), t.Shipyards == 0 ? "<color=#ffbb77>Build a shipyard on the sea shore, with a road.</color>"
                : $"{t.Shipyards} shipyard{(t.Shipyards == 1 ? "" : "s")}: more yards build faster.", _small); y += 22;
            if (t.Keels.Count > 0)
            {
                var first = ShipTypes.Get(t.Keels[0]);
                GUI.Label(new Rect(0, y, w, 22), $"On the slip: {first.Name}, {t.KeelProgress}/{first.BuildDays} days" + (t.Keels.Count > 1 ? $" · {t.Keels.Count - 1} more ordered" : ""), _label);
                y += 26;
            }
            foreach (var st in ShipTypes.All)
            {
                var can = t.CanBuildShip(st.Kind);
                GUI.Label(new Rect(0, y, 170, 22), st.Name, _bold);
                GUI.Label(new Rect(170, y, w - 270, 22), (st.IsMerchant ? $"hold {st.Hold}" : "escort") + $" · {st.Km} km a day · crew {st.Crew}, {st.PayPerMonth} gold a month · {st.BuildDays} days", _small);
                GUI.Label(new Rect(0, y + 20, w - 100, 36), (can.Accepted ? st.Purpose : $"<color=#ffbb77>{can.Reason}</color>") + "\nCosts " + Cost(st), _small);
                GUI.enabled = can.Accepted;
                if (GUI.Button(new Rect(w - 92, y, 92, 38), "Build", _button)) Report(sim.Submit(new BuildShipCommand(st.Kind)), st.Name + " ordered");
                GUI.enabled = true;
                y += 60;
            }

            y += 6;
            GUI.Label(new Rect(0, y, w, 24), "Caravans", _title); y += 28;
            GUI.Label(new Rect(0, y, w, 34), "Caravans are the army's pack animals and carts: raise them in the Army window. Mules cross mountains; carts are slow in hills.", _small); y += 36;
            if (world.Army != null)
                foreach (var f in world.Army.Formations)
                {
                    if (!f.Type.IsBaggage) continue;
                    var r = t.RouteOfCarrier(TradeMode.Land, f.Id);
                    string what = r != null ? $"works the route to {world.Politics.Settlements[r.PartnerId].Name}" + (f.AwayOn != 0 ? " (on the road)" : " (home)")
                        : f.AwayOn != 0 ? "away with the army" : "free";
                    GUI.Label(new Rect(0, y, w, 22), $"{f.Name}: {f.Strength}/{f.Type.Size}, carries {f.Strength * f.Type.Carry} · {what}", _label);
                    y += 24;
                }
        }

        private static string Cost(ShipType t) => string.Join(", ", t.Cost.Select(c => $"{c.units} {ResourceKinds.Name(c.kind).ToLowerInvariant()}"));

        // ---- Ledger ----

        private void DrawLedger(Simulation sim, float w)
        {
            var t = sim.World.Trade;
            float y = 0;
            GUI.Label(new Rect(0, y, w, 24), "Ledger (gold)", _title); y += 28;
            float[] cols = { 0, 110, 200, 290, 380, 470, 560 };
            string[] heads = { "Month", "Sales", "Bought", "Tariffs", "Wages", "Lost", "Net" };
            for (int i = 0; i < heads.Length; i++) GUI.Label(new Rect(cols[i], y, 90, 20), $"<b>{heads[i]}</b>", _small);
            y += 22;
            Row(ref y, cols, "This month", t.ThisMonth);
            for (int i = t.History.Count - 1; i >= 0; i--) Row(ref y, cols, $"Month {t.History[i].Month % 12 + 1}", t.History[i]);
            y += 10;
            GUI.Label(new Rect(0, y, w, 24), "News", _title); y += 28;
            if (t.News.Count == 0) { GUI.Label(new Rect(0, y, w, 20), "Nothing yet.", _small); return; }
            for (int i = t.News.Count - 1; i >= 0; i--) { GUI.Label(new Rect(0, y, w, 20), t.News[i], _small); y += 20; }
        }

        private void Row(ref float y, float[] cols, string name, TradeMonth m)
        {
            GUI.Label(new Rect(cols[0], y, 110, 22), name, _label);
            GUI.Label(new Rect(cols[1], y, 90, 22), TradeGoods.Gold(m.Sales), _label);
            GUI.Label(new Rect(cols[2], y, 90, 22), TradeGoods.Gold(m.Purchases), _label);
            GUI.Label(new Rect(cols[3], y, 90, 22), TradeGoods.Gold(m.Tariffs), _label);
            GUI.Label(new Rect(cols[4], y, 90, 22), TradeGoods.Gold(m.Wages), _label);
            GUI.Label(new Rect(cols[5], y, 90, 22), TradeGoods.Gold(m.Lost), _label);
            GUI.Label(new Rect(cols[6], y, 90, 22), (m.Net >= 0 ? "<color=#9fe39f>" : "<color=#ff7766>") + TradeGoods.Gold(m.Net) + "</color>", _label);
            y += 26;
        }

        // ---- Helpers ----

        private static string Low(ResourceKind k) => ResourceKinds.Name(k).ToLowerInvariant();

        private void Report(CommandResult result, string ok)
        {
            _message = result.Accepted ? ok + (game.Clock.Speed == GameSpeed.Paused ? " (when the game is unpaused)" : "") : result.Reason;
            _messageUntil = Time.unscaledTime + 4f;
        }

        private static Rect ToScreen(Rect gui, Rect safe, float scale) =>
            new Rect(safe.x + gui.x * scale, safe.yMax - gui.yMax * scale, gui.width * scale, gui.height * scale);
    }
}
