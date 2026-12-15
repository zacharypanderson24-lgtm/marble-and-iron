using System.Collections.Generic;
using System.Linq;
using MarbleIron.Sim;
using MarbleIron.Sim.Geography;
using MarbleIron.Sim.Trade;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Military;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// The world map (D32), opened from the Map button at the top right: the greater Mediterranean-style world the
    /// settlement belongs to, with its regions and their cities and the player's settlement marked in gold.
    /// Drag to pan, mouse wheel, pinch or the + and − buttons to zoom; click or tap a region to read about it.
    /// Four layers: realms (who rules where, lines from each settlement to the one it pays tribute to), terrain,
    /// regions and fertility. Settlements (D35) are marked by size; yours in gold. Tap one to see its realm and
    /// tribute, and conquer it; the Found button then a tap on land founds a village of your realm.
    /// The game keeps running while it is open.
    /// A dev-quality IMGUI window until the real UI (1.10); sized for touch.
    /// </summary>
    public sealed class WorldMapWindow : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;

        /// <summary>Pixels per cell in the texture.</summary>
        public const int TextureScale = 4;
        private const float DragThreshold = 10f, MaxZoom = 8f;

        private bool _open { get => Hud.IsOpen(HudPanel.Map); set { if (value) Hud.Show(HudPanel.Map); else if (Hud.IsOpen(HudPanel.Map)) Hud.Close(); } }
        private bool _wasOpen;
        private Texture2D _texture;
        private WorldMap _paintedFor;
        private WorldMapLayer _paintedLayer, _layer = WorldMapLayer.Realms;
        private int _paintedRevision = -1;
        private MapSettlement _selectedSettlement;
        private bool _founding;
        private string _message;
        private float _zoom = 1f;          // 1 = the whole map fits
        private Vector2 _centre;           // cells
        private Vector2 _pressAt, _lastDrag;
        private bool _pressed, _dragging;
        private float _pinchDistance;
        private MapRegion _selected;
        private GUIStyle _title, _button, _label, _small, _city, _playerCity, _messageStyle;
        private Rect _panel;               // GUI units, the whole window (not the dock below it)
        private Rect _mapArea;             // GUI units, set each OnGUI
        private float _guiScale = 1f;

        public bool IsOpen => _open;

        /// <summary>True while the map covers the screen, so other on-screen controls can stand aside.</summary>
        public static bool AnyOpen => Hud.IsOpen(HudPanel.Map);

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
        }

        private void Start()
        {
            if (game != null) game.WorldReplaced += OnWorldReplaced;
        }

        private void OnDestroy()
        {
            if (game != null) game.WorldReplaced -= OnWorldReplaced;
            if (_texture != null) Destroy(_texture);
        }

        private void OnEnable() => Hud.Provide(HudPanel.Map);

        private void OnDisable()
        {
            Hud.Withdraw(HudPanel.Map);
            PointerBlock.Clear(this);
        }

        private void OnWorldReplaced(Simulation sim)
        {
            _selected = null;
            _selectedSettlement = null;
            _founding = false;
            _message = null;
            _paintedFor = null;
            ResetView();
        }

        public void Toggle() => _open = !_open;   // the view resets when it opens; BuildTool puts its tool away

        private WorldMap Map => game != null && game.Simulation != null ? game.Simulation.World.Map : null;
        private WorldPolitics Politics => game != null && game.Simulation != null ? game.Simulation.World.Politics : null;

        private void ResetView()
        {
            var map = Map;
            _zoom = 1f;
            _centre = map != null ? new Vector2(map.Width / 2f, map.Height / 2f) : Vector2.zero;
        }

        private void EnsureTexture(WorldMap map)
        {
            var politics = Politics;
            int revision = _layer == WorldMapLayer.Realms && politics != null ? politics.Revision : 0;
            if (_texture != null && _paintedFor == map && _paintedLayer == _layer && _paintedRevision == revision) return;
            int w = map.Width * TextureScale, h = map.Height * TextureScale;
            if (_texture == null || _texture.width != w || _texture.height != h)
            {
                if (_texture != null) Destroy(_texture);
                _texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "World map" };
            }
            _texture.SetPixels32(WorldMapPainter.Paint(map, _layer, TextureScale, politics));
            _texture.Apply(false);
            _paintedFor = map;
            _paintedLayer = _layer;
            _paintedRevision = revision;
        }

        // ---- Pinch zoom (touch) -----------------------------------------------------------------

        private void Update()
        {
            if (!_open || Input.touchCount < 2) { _pinchDistance = 0; return; }
            var a = Input.GetTouch(0); var b = Input.GetTouch(1);
            float d = Vector2.Distance(a.position, b.position);
            if (_pinchDistance > 0 && d > 0)
            {
                Vector2 mid = (a.position + b.position) / 2f;
                var gui = new Vector2(mid.x, Screen.height - mid.y);           // to GUI space (top-left origin)
                var safe = Screen.safeArea;
                gui = new Vector2((gui.x - safe.x) / _guiScale, (gui.y - (Screen.height - safe.yMax)) / _guiScale);
                ZoomAbout(gui, d / _pinchDistance);
            }
            _pinchDistance = d;
            _pressed = false; // a pinch is not a tap
        }

        // ---- Drawing ----------------------------------------------------------------------------

        private void OnGUI()
        {
            var map = Map;
            if (map == null || MainMenu.AnyOpen)
            {
                PointerBlock.Clear(this);
                return;
            }
            EnsureStyles();
            GUI.depth = -5; // above the other windows, below the main menu
            _guiScale = Mathf.Max(1f, Screen.dpi / 160f);
            var safe = Screen.safeArea;
            GUI.matrix = Matrix4x4.TRS(new Vector3(safe.x, Screen.height - safe.yMax, 0), Quaternion.identity, Vector3.one * _guiScale);
            float w = safe.width / _guiScale, h = safe.height / _guiScale;

            // Opened from the dock (D43); a fresh view each time it opens.
            if (!_open) { _wasOpen = false; PointerBlock.Clear(this); return; }
            if (!_wasOpen) { _wasOpen = true; ResetView(); }

            // Everything between the top row and the dock belongs to the map.
            var panel = Hud.Full(new Vector2(w, h));
            _panel = panel;
            PointerBlock.Set(this, ToScreen(panel, safe));
            GUI.Box(panel, GUIContent.none);
            GUI.Box(panel, GUIContent.none);

            // Header: title, layers, zoom, close.
            float x = panel.x + 10, y = panel.y + 6;
            GUI.Label(new Rect(x, y, 120, 34), "World", _title);
            float bx = x + 90;
            bx = LayerButton(bx, y, "Realms", WorldMapLayer.Realms);
            bx = LayerButton(bx, y, "Terrain", WorldMapLayer.Terrain);
            bx = LayerButton(bx, y, "Regions", WorldMapLayer.Regions);
            bx = LayerButton(bx, y, "Fertility", WorldMapLayer.Fertility);
            if (Politics != null)
            {
                GUI.color = _founding ? new Color(1f, 0.85f, 0.4f) : Color.white;
                if (GUI.Button(new Rect(bx + 10, y, 150, 38), _founding ? "Tap land to found" : "Found settlement", _button))
                {
                    _founding = !_founding;
                    _message = _founding ? $"Tap free land within {WorldPolitics.FoundRange * WorldMap.CellKm} km of your settlements. Settlers need {WorldPolitics.FoundFood} grain and {WorldPolitics.FoundStone} stone." : null;
                }
                GUI.color = Color.white;
            }
            if (GUI.Button(new Rect(panel.xMax - 52, y, 44, 38), "X", _button)) { Toggle(); return; }
            if (GUI.Button(new Rect(panel.xMax - 104, y, 44, 38), "+", _button)) ZoomAbout(_mapArea.center, 1.5f);
            if (GUI.Button(new Rect(panel.xMax - 156, y, 44, 38), "−", _button)) ZoomAbout(_mapArea.center, 1f / 1.5f);

            _mapArea = new Rect(panel.x + 6, panel.y + 50, panel.width - 12, panel.height - 56);
            EnsureTexture(map);
            float ppc = PixelsPerCell(map);
            Vector2 origin = _mapArea.center - _centre * ppc; // GUI position of cell (0, 0)

            GUI.BeginGroup(_mapArea);
            var local = origin - _mapArea.position;
            GUI.DrawTexture(new Rect(local.x, local.y, map.Width * ppc, map.Height * ppc), _texture, ScaleMode.StretchToFill, false);
            if (Politics != null) { DrawTradeRoutes(local, ppc); DrawThreatLines(local, ppc); DrawSettlements(Politics, local, ppc); } else DrawCities(map, local, ppc);
            GUI.EndGroup();

            HandleInput(map, ppc, origin);
            _infoRect = _pickerRect = _rivalsRect = Rect.zero;
            DrawRivalsPanel();
            if (_selectedSettlement != null && Politics != null) DrawSettlementInfo(map, Politics);
            else DrawInfo(map);
            if (_layer == WorldMapLayer.Terrain) DrawLegend();
            if (!string.IsNullOrEmpty(_message))
                GUI.Label(new Rect(_mapArea.x + 10, _mapArea.y + 6, Mathf.Min(560f, _mapArea.width - 180), 44), _message, _messageStyle);
        }

        private float LayerButton(float x, float y, string text, WorldMapLayer layer)
        {
            GUI.color = _layer == layer ? new Color(1f, 0.85f, 0.4f) : Color.white;
            if (GUI.Button(new Rect(x, y, 96, 38), text, _button)) _layer = layer;
            GUI.color = Color.white;
            return x + 102;
        }

        private float PixelsPerCell(WorldMap map) =>
            Mathf.Min(_mapArea.width / map.Width, _mapArea.height / map.Height) * _zoom;

        private void DrawCities(WorldMap map, Vector2 origin, float ppc)
        {
            bool names = ppc >= 7f;
            foreach (var r in map.Regions)
            {
                Vector2 p = origin + new Vector2((r.Seat.X + 0.5f) * ppc, (r.Seat.Y + 0.5f) * ppc);
                if (r.IsPlayer) continue;
                float s = Mathf.Clamp(ppc * 0.8f, 3f, 8f);
                GUI.color = new Color(0.12f, 0.08f, 0.06f);
                GUI.DrawTexture(new Rect(p.x - s / 2, p.y - s / 2, s, s), Texture2D.whiteTexture);
                GUI.color = Color.white;
                if (names || r == _selected) GUI.Label(new Rect(p.x + s / 2 + 2, p.y - 10, 140, 20), r.CityName, _city);
            }
            // The player's settlement last, on top: a gold marker with its name.
            var pr = map.PlayerRegion;
            Vector2 pp = origin + new Vector2((map.PlayerSite.X + 0.5f) * ppc, (map.PlayerSite.Y + 0.5f) * ppc);
            float ps = Mathf.Clamp(ppc * 1.6f, 10f, 18f);
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(pp.x - ps / 2 - 2, pp.y - ps / 2 - 2, ps + 4, ps + 4), Texture2D.whiteTexture);
            GUI.color = WorldMapPainter.PlayerColor;
            GUI.DrawTexture(new Rect(pp.x - ps / 2, pp.y - ps / 2, ps, ps), Texture2D.whiteTexture);
            GUI.color = Color.white;
            if (pr != null) GUI.Label(new Rect(pp.x + ps / 2 + 4, pp.y - 12, 220, 24), pr.CityName + " (you)", _playerCity);
        }

        private void DrawSettlements(WorldPolitics p, Vector2 origin, float ppc)
        {
            foreach (var s in p.Settlements)
            {
                if (s.IsPlayerHome) continue;
                Vector2 c = origin + new Vector2((s.Cell.X + 0.5f) * ppc, (s.Cell.Y + 0.5f) * ppc);
                float size = s.Kind == SettlementKind.City ? 9f : s.Kind == SettlementKind.Town ? 6f : 4f;
                size = Mathf.Clamp(size * ppc / 5f, size * 0.7f, size * 1.6f);
                bool mine = p.InPlayerRealm(s);
                GUI.color = s == _selectedSettlement ? Color.white : Color.black;
                GUI.DrawTexture(new Rect(c.x - size / 2 - 1, c.y - size / 2 - 1, size + 2, size + 2), Texture2D.whiteTexture);
                GUI.color = mine ? (Color)WorldMapPainter.PlayerColor : s.IsIndependent ? new Color(0.85f, 0.82f, 0.75f) : new Color(0.18f, 0.12f, 0.1f);
                GUI.DrawTexture(new Rect(c.x - size / 2, c.y - size / 2, size, size), Texture2D.whiteTexture);
                GUI.color = Color.white;
                bool name = s == _selectedSettlement || (s.Kind == SettlementKind.City && ppc >= 5f) || (s.Kind == SettlementKind.Town && ppc >= 9f) || ppc >= 14f;
                if (name) GUI.Label(new Rect(c.x + size / 2 + 2, c.y - 10, 140, 20), s.Name, mine ? _playerCity : _city);
            }
            var home = p.PlayerHome;
            Vector2 pp = origin + new Vector2((home.Cell.X + 0.5f) * ppc, (home.Cell.Y + 0.5f) * ppc);
            float ps = Mathf.Clamp(ppc * 1.6f, 10f, 18f);
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(pp.x - ps / 2 - 2, pp.y - ps / 2 - 2, ps + 4, ps + 4), Texture2D.whiteTexture);
            GUI.color = WorldMapPainter.PlayerColor;
            GUI.DrawTexture(new Rect(pp.x - ps / 2, pp.y - ps / 2, ps, ps), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(pp.x + ps / 2 + 4, pp.y - 12, 220, 24), home.Name + " (you)", _playerCity);
        }

        private void DrawSettlementInfo(WorldMap map, WorldPolitics p)
        {
            var s = _selectedSettlement;
            var realm = p.RealmOf(s);
            bool mine = p.InPlayerRealm(s);
            var rivals = game.Simulation.World.Rivals;
            bool diplomacy = !mine && rivals != null;
            float boxH = diplomacy ? 290 : 198;
            var box = new Rect(_mapArea.x + 8, _mapArea.yMax - boxH - 8, Mathf.Min(440f, _mapArea.width - 16), boxH);
            GUI.Box(box, GUIContent.none);
            GUI.Box(box, GUIContent.none);
            _infoRect = box;
            float x = box.x + 10, y = box.y + 6, iw = box.width - 20;
            GUI.Label(new Rect(x, y, iw, 24), $"{s.Name}, {MapSettlement.KindName(s.Kind).ToLowerInvariant()} of {s.Size:N0}" + (s.IsPlayerHome ? " (your home)" : ""), _label); y += 24;
            var region = map.RegionAt(s.Cell.X, s.Cell.Y);
            GUI.Label(new Rect(x, y, iw, 20), (region != null ? region.Name + " · " : "") + WorldMap.TerrainName(map.Terrain(s.Cell.X, s.Cell.Y)), _small); y += 18;
            string rule = s.IsIndependent
                ? (realm == s && p.TributariesOf(s).Any() ? "Capital of " + p.RealmName(s) : "Free, pays tribute to no one")
                : $"Pays {s.TributePaid:N0} grain a month to {p.Settlements[s.OverlordId].Name} · {p.RealmName(realm)}";
            GUI.Label(new Rect(x, y, iw, 20), rule, _small); y += 18;
            int tribs = p.TributariesOf(s).Count();
            GUI.Label(new Rect(x, y, iw, 20), tribs == 0 ? "No tributaries" : $"{tribs} tributar{(tribs == 1 ? "y" : "ies")} paying {s.TributeReceived:N0} grain a month", _small); y += 22;
            if (diplomacy) y = DrawDiplomacy(rivals, realm, x, y, iw);
            if (mine && !s.IsPlayerHome && game.Simulation.World.Court != null)
            {
                var gov = game.Simulation.World.Court.GovernorOf(s.Id);
                var prov = game.Simulation.World.Provinces?.Of(s.Id);   // D52
                string orders = prov != null ? $"{Provinces.OrderName(prov.Order)}, contentment {prov.Contentment}. " : "";
                GUI.Label(new Rect(x, y, iw, 20), orders + (gov != null
                    ? $"Governor: {gov.Name}, {MarbleIron.Sim.People.Temperaments.Name(gov.Temperament).ToLowerInvariant()}, loyalty {gov.Loyalty}"
                    : "No governor: appoint one in the Court window"), _small);
            }
            if (!s.IsPlayerHome && GUI.Button(new Rect(box.xMax - 150, box.y + 6, 140, 36), "View town", _button))
            {
                game.Visit(s);   // its street plan, in place of the city, until Back to your city
                Toggle();
                return;
            }
            if (!mine)
            {
                var world = game.Simulation.World;
                if (world.Expeditions == null) return;
                if (GUI.Button(new Rect(x, y, 170, 40), _picking ? "Cancel" : "Send an army", _button)) { _picking = !_picking; _pick.Clear(); }
                GUI.Label(new Rect(x + 180, y, iw - 180, 40), "Take its forum to conquer it and carry off its stores (D39).", _small);
                if (_picking) DrawArmyPicker(world, s, new Rect(box.x, box.y - 8 - PickerHeight(world), box.width, PickerHeight(world)));
            }
            else
            {
                var held = game.Simulation.World.Expeditions?.HoldingAt(s.Id);
                if (held != null) GUI.Label(new Rect(x, y, iw, 20), "Held by your army: " + held.Report, _small);
            }
            if (!s.IsPlayerHome) DrawTradeInfo(s, x, box.yMax - 48, iw);
        }

        // ---- Trade (D40, D41) --------------------------------------------------------------------

        /// <summary>What the settlement's market is known for, and a button to open a route to it.</summary>
        private void DrawTradeInfo(MapSettlement s, float x, float y, float iw)
        {
            var trade = game.Simulation.World.Trade;
            if (trade == null) return;
            var m = trade.MarketOf(s);
            string cheap = "", dear = "";
            foreach (var k in TradeGoods.All.OrderBy(k => m.PricePercent(k)).Take(3)) cheap += (cheap.Length > 0 ? ", " : "") + ResourceKinds.Name(k).ToLowerInvariant();
            foreach (var k in TradeGoods.All.OrderByDescending(k => m.PricePercent(k)).Take(3)) dear += (dear.Length > 0 ? ", " : "") + ResourceKinds.Name(k).ToLowerInvariant();
            if (GUI.Button(new Rect(x, y, 150, 40), "Trade", _button))
            {
                var window = FindAnyObjectByType<TradeWindow>();
                if (window != null) window.OpenFor(s);
            }
            string port = Routing.IsPort(game.Simulation.World.Map, s.Cell) ? "Port. " : "Inland. ";
            GUI.Label(new Rect(x + 160, y, iw - 160, 44), $"{port}Cheap here: {cheap}. Wanted: {dear}.", _small);
        }

        /// <summary>Your trade routes as dotted lines (brown by land, blue by sea), with the caravan or fleet on its way.</summary>
        private void DrawTradeRoutes(Vector2 origin, float ppc)
        {
            var trade = game.Simulation.World.Trade;
            if (trade == null) return;
            float dot = Mathf.Clamp(ppc * 0.35f, 2f, 5f);
            foreach (var r in trade.Routes)
            {
                if (r.Path == null) continue;
                var colour = r.Mode == TradeMode.Land ? new Color(0.55f, 0.32f, 0.12f) : new Color(0.12f, 0.3f, 0.75f);
                GUI.color = colour;
                var cells = r.Path.Cells;
                int every = ppc >= 6f ? 1 : 2;
                for (int i = 0; i < cells.Count; i += every)
                {
                    Vector2 c = origin + new Vector2((cells[i].X + 0.5f) * ppc, (cells[i].Y + 0.5f) * ppc);
                    GUI.DrawTexture(new Rect(c.x - dot / 2, c.y - dot / 2, dot, dot), Texture2D.whiteTexture);
                }
                if (r.Phase != TripPhase.Home)
                {
                    var at = r.Position;
                    Vector2 c = origin + new Vector2((at.X + 0.5f) * ppc, (at.Y + 0.5f) * ppc);
                    float s = Mathf.Clamp(ppc * 1.2f, 8f, 14f);
                    GUI.color = Color.white;
                    GUI.DrawTexture(new Rect(c.x - s / 2 - 1, c.y - s / 2 - 1, s + 2, s + 2), Texture2D.whiteTexture);
                    GUI.color = colour;
                    GUI.DrawTexture(new Rect(c.x - s / 2, c.y - s / 2, s, s), Texture2D.whiteTexture);
                }
            }
            GUI.color = Color.white;
        }

        // ---- Rival realms (D51) ----------------------------------------------------------------

        private Rect _rivalsRect;
        private GUIStyle _rich;
        private string _diplomacyRefusal;
        private float _diplomacyRefusalUntil;

        private static string StanceText(Stance s) => s == Stance.War ? "<color=#ff7766>at war with you</color>" : s == Stance.Alliance ? "<color=#99dd88>your ally</color>" : "at peace with you";

        private static string AttitudeText(int a) =>
            a >= 50 ? "friendly" : a >= 15 ? "warm" : a > -15 ? "wary" : a > -50 ? "unfriendly" : "hostile";

        /// <summary>The realm's personality, how it stands with you, and what you can do about it: a gift, peace, an alliance.</summary>
        private float DrawDiplomacy(RivalRealms rivals, MapSettlement realm, float x, float y, float iw)
        {
            var rel = rivals.RelationWith(realm);
            if (rel == null) return y;
            GUI.Label(new Rect(x, y, iw, 20), $"<b>{Personalities.Name(realm.Personality)}</b> · {AttitudeText(rel.Attitude)} ({rel.Attitude}) · {StanceText(rel.Stance)}", _rich); y += 18;
            GUI.Label(new Rect(x, y, iw, 34), Personalities.Blurb(realm.Personality), _rich); y += 34;
            float bx = x;
            bx = DiplomacyButton(bx, y, $"Gift {RivalRealms.GiftGold} gold", new SendGiftCommand(realm.Id));
            if (rel.Stance == Stance.War) bx = DiplomacyButton(bx, y, $"Peace: {rivals.PeacePrice(realm)} gold", new MakePeaceCommand(realm.Id));
            else if (rel.Stance == Stance.Peace) bx = DiplomacyButton(bx, y, "Propose alliance", new ProposeAllianceCommand(realm.Id));
            y += 40;
            if (_diplomacyRefusal != null && Time.unscaledTime < _diplomacyRefusalUntil)
                GUI.Label(new Rect(x, y - 2, iw, 20), $"<color=#ffbb66>{_diplomacyRefusal}</color>", _rich);
            return y + 16;
        }

        private float DiplomacyButton(float x, float y, string text, MarbleIron.Sim.ICommand command)
        {
            if (GUI.Button(new Rect(x, y, 140, 36), text, _button))
            {
                var result = game.Simulation.Submit(command);
                _diplomacyRefusal = result.Accepted ? null : result.Reason;
                _diplomacyRefusalUntil = Time.unscaledTime + 4f;
            }
            return x + 146;
        }

        /// <summary>Rival armies on the march: a red line from where they left to the town they mean to reach.</summary>
        private void DrawThreatLines(Vector2 origin, float ppc)
        {
            var rivals = game.Simulation.World.Rivals;
            if (rivals == null) return;
            var p = Politics;
            float dot = Mathf.Clamp(ppc * 0.4f, 2f, 6f);
            GUI.color = new Color(0.85f, 0.12f, 0.08f);
            foreach (var t in rivals.Threats)
            {
                var a = p.Settlements[t.FromId].Cell; var b = p.Settlements[t.TargetId].Cell;
                int steps = Mathf.Max(2, Mathf.CeilToInt(Vector2.Distance(new Vector2(a.X, a.Y), new Vector2(b.X, b.Y)) * 1.5f));
                for (int i = 0; i <= steps; i += 2)
                {
                    float f = i / (float)steps;
                    Vector2 c = origin + new Vector2((Mathf.Lerp(a.X, b.X, f) + 0.5f) * ppc, (Mathf.Lerp(a.Y, b.Y, f) + 0.5f) * ppc);
                    GUI.DrawTexture(new Rect(c.x - dot / 2, c.y - dot / 2, dot, dot), Texture2D.whiteTexture);
                }
            }
            GUI.color = Color.white;
        }

        /// <summary>Top right of the map: armies marching on you (with a price to turn them back) and the latest news of the realms.</summary>
        private void DrawRivalsPanel()
        {
            var world = game.Simulation.World;
            var rivals = world.Rivals;
            if (rivals == null || (rivals.Threats.Count == 0 && rivals.News.Count == 0)) return;
            int news = Mathf.Min(3, rivals.News.Count);
            float h = 30 + rivals.Threats.Count * 44 + news * 36;
            var box = new Rect(_mapArea.xMax - Mathf.Min(420f, _mapArea.width * 0.45f) - 8, _mapArea.y + 8, Mathf.Min(420f, _mapArea.width * 0.45f), h);
            _rivalsRect = box;
            GUI.Box(box, GUIContent.none);
            GUI.Box(box, GUIContent.none);
            float x = box.x + 8, y = box.y + 4, iw = box.width - 16;
            GUI.Label(new Rect(x, y, iw, 22), rivals.Threats.Count > 0 ? "<color=#ff7766><b>Armies marching on you</b></color>" : "<b>News of the realms</b>", _rich); y += 26;
            foreach (var t in rivals.Threats)
            {
                var target = Politics.Settlements[t.TargetId];
                int days = Mathf.Max(0, t.ArriveDay - world.Date.Day);
                string what = t.Kind == ThreatKind.Siege ? "besiege" : t.Kind == ThreatKind.Conquest ? "take" : t.Kind == ThreatKind.Plunder ? "plunder" : "raid";
                GUI.Label(new Rect(x, y, iw - 130, 40), $"{t.Leader}, {t.Men:N0} men, to {what} {target.Name} in {days} days", _rich);
                if (GUI.Button(new Rect(box.xMax - 132, y + 2, 124, 36), $"Pay {rivals.BuyOffPrice(t)} gold", _button))
                {
                    var result = game.Simulation.Submit(new BuyOffArmyCommand(t.Id));
                    _message = result.Accepted ? $"{t.Leader} will turn back." : result.Reason;
                }
                y += 44;
            }
            for (int i = 0; i < news; i++) { GUI.Label(new Rect(x, y, iw, 36), rivals.News[i], _rich); y += 36; }
        }

        // ---- Sending an army (D39) ----

        private bool _picking;
        private Rect _infoRect, _pickerRect;
        private readonly List<int> _pick = new List<int>();

        private static float PickerHeight(MarbleIron.Sim.World world)
        {
            int n = 0;
            foreach (var f in world.Army.Formations) if (f.AtHome && f.Strength > 0) n++;
            return 92 + Mathf.Max(1, n) * 30;
        }

        private void DrawArmyPicker(MarbleIron.Sim.World world, MapSettlement target, Rect r)
        {
            GUI.Box(r, GUIContent.none);
            GUI.Box(r, GUIContent.none);
            _pickerRect = r;
            float x = r.x + 10, y = r.y + 6, w = r.width - 20;
            GUI.Label(new Rect(x, y, w, 22), $"Send against {target.Name}:", _label); y += 26;
            bool any = false;
            foreach (var f in world.Army.Formations)
            {
                if (!f.AtHome || f.Strength == 0) continue;
                any = true;
                bool on = _pick.Contains(f.Id);
                string what = f.Type.IsBaggage ? $"{f.Name}: {f.Strength} × {f.Type.Carry} = {f.Strength * f.Type.Carry} goods" : $"{f.Name}: {f.Strength} men";
                bool now = GUI.Toggle(new Rect(x, y, w, 28), on, " " + what);
                if (now != on) { if (now) _pick.Add(f.Id); else _pick.Remove(f.Id); }
                y += 30;
            }
            if (!any) { GUI.Label(new Rect(x, y, w, 28), "Every formation is away or empty. Raise troops in the Army window.", _small); y += 30; }
            var ex = world.Expeditions;
            string plan = _pick.Count == 0 ? "Pick formations (pack animals and carts carry the plunder)."
                : $"Carries {ex.Capacity(_pick):N0} goods · {ex.MarchDays(target, _pick)} days' march" + (HasEngines(world) ? " (with the siege train)" : "");
            GUI.Label(new Rect(x, y, w, 22), plan, _small); y += 24;
            var check = ex.CanLaunch(target.Id, _pick);
            GUI.enabled = check.Accepted;
            if (GUI.Button(new Rect(x, y, 150, 36), "March", _button))
            {
                var res = game.Simulation.Submit(new LaunchExpeditionCommand(target.Id, new List<int>(_pick)));
                _message = res.Accepted ? $"The army marches on {target.Name}." : res.Reason;
                if (res.Accepted) { _picking = false; _pick.Clear(); }
            }
            GUI.enabled = true;
            if (!check.Accepted && _pick.Count > 0) GUI.Label(new Rect(x + 160, y, w - 160, 36), check.Reason, _small);
        }

        private static bool HasEngines(MarbleIron.Sim.World world)
        {
            foreach (var e in SiegeEngines.All) if (world.Army.SiegeTrain(e.Engine) > 0) return true;
            return false;
        }

        private void DrawInfo(WorldMap map)
        {
            var r = _selected ?? map.PlayerRegion;
            if (r == null) return;
            var box = new Rect(_mapArea.x + 8, _mapArea.yMax - 112, Mathf.Min(420f, _mapArea.width - 16), 104);
            GUI.Box(box, GUIContent.none);
            GUI.Box(box, GUIContent.none);
            float x = box.x + 10, y = box.y + 6, iw = box.width - 20;
            string head = r.IsPlayer ? $"{r.Name}, your land" : r.Name;
            GUI.Label(new Rect(x, y, iw, 24), head, _label); y += 24;
            GUI.Label(new Rect(x, y, iw, 20), (r.IsPlayer ? "Your city: " : "City: ") + r.CityName, _small); y += 18;
            GUI.Label(new Rect(x, y, iw, 20), r.Describe(), _small); y += 18;
            string size = $"About {r.Cells * WorldMap.CellKm * WorldMap.CellKm:N0} km² · fertility {r.Fertility} · {r.Highlands}% hills and mountains";
            if (!r.IsPlayer)
            {
                float km = Vector2.Distance(new Vector2(r.Seat.X, r.Seat.Y), new Vector2(map.PlayerSite.X, map.PlayerSite.Y)) * WorldMap.CellKm;
                size += $" · {Mathf.RoundToInt(km / 10f) * 10:N0} km from you";
            }
            GUI.Label(new Rect(x, y, iw, 20), size, _small);
        }

        private void DrawLegend()
        {
            MapTerrain[] shown = { MapTerrain.Plains, MapTerrain.Grassland, MapTerrain.Scrub, MapTerrain.Forest, MapTerrain.Hills, MapTerrain.Mountains, MapTerrain.Desert, MapTerrain.Wetland };
            var box = new Rect(_mapArea.xMax - 150, _mapArea.y + 8, 142, 20 * shown.Length + 12);
            GUI.Box(box, GUIContent.none);
            float y = box.y + 6;
            foreach (var t in shown)
            {
                GUI.color = WorldMapPainter.TerrainColor(t);
                GUI.DrawTexture(new Rect(box.x + 8, y + 4, 14, 12), Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(new Rect(box.x + 28, y, 112, 20), WorldMap.TerrainName(t), _small);
                y += 20;
            }
        }

        // ---- Input -----------------------------------------------------------------------------

        private void HandleInput(WorldMap map, float ppc, Vector2 origin)
        {
            var e = Event.current;
            // Panels drawn over the map (settlement info, the army picker) take their own clicks.
            // That includes the release: HandleInput runs before their buttons are drawn, so using a MouseUp here
            // would swallow the click on View town, Trade or Send an army.
            bool overPanel = _infoRect.Contains(e.mousePosition) || _pickerRect.Contains(e.mousePosition) || _rivalsRect.Contains(e.mousePosition);
            if (overPanel && (e.type == EventType.MouseDown || e.type == EventType.ScrollWheel || (e.type == EventType.MouseUp && !_pressed))) return;
            if (e.type == EventType.ScrollWheel && _mapArea.Contains(e.mousePosition))
            {
                ZoomAbout(e.mousePosition, e.delta.y < 0 ? 1.2f : 1f / 1.2f);
                e.Use();
                return;
            }
            if (e.type == EventType.MouseDown && e.button == 0 && _mapArea.Contains(e.mousePosition))
            {
                _pressed = true; _dragging = false;
                _pressAt = _lastDrag = e.mousePosition;
                e.Use();
            }
            else if (e.type == EventType.MouseDrag && _pressed)
            {
                if (!_dragging && Vector2.Distance(e.mousePosition, _pressAt) > DragThreshold) _dragging = true;
                if (_dragging)
                {
                    _centre -= (e.mousePosition - _lastDrag) / ppc;
                    ClampCentre(map);
                }
                _lastDrag = e.mousePosition;
                e.Use();
            }
            else if (e.type == EventType.MouseUp && _pressed)
            {
                _pressed = false;
                if (!_dragging) Tap(map, (e.mousePosition - origin) / ppc, ppc);
                e.Use();
            }
            // Clicks anywhere on the map panel stop here, so controls underneath don't react.
            else if ((e.type == EventType.MouseDown || e.type == EventType.MouseUp) && _panel.Contains(e.mousePosition)) e.Use();
        }

        /// <summary>A tap on the map: found a village there, or pick the settlement or region under the finger.</summary>
        private void Tap(WorldMap map, Vector2 cell, float ppc)
        {
            int cx = Mathf.FloorToInt(cell.x), cy = Mathf.FloorToInt(cell.y);
            if (!map.InBounds(cx, cy)) return;
            var p = Politics;
            if (_founding && p != null)
            {
                var r = game.Simulation.Submit(new FoundSettlementCommand(cx, cy));
                _message = r.Accepted ? "Settlers are on their way. The new village will pay tribute to your home." : r.Reason;
                if (r.Accepted) _founding = false;
                return;
            }
            _message = null;
            if (p != null)
            {
                int radius = Mathf.Max(1, Mathf.CeilToInt(12f / ppc));
                var s = p.Nearest(cx, cy, radius);
                if (s != _selectedSettlement) { _picking = false; _pick.Clear(); }
                _selectedSettlement = s;
                if (s != null) return;
            }
            var region = map.RegionAt(cx, cy);
            if (region != null) _selected = region;
        }

        private void ZoomAbout(Vector2 guiPoint, float factor)
        {
            var map = Map;
            if (map == null) return;
            float before = PixelsPerCell(map);
            Vector2 cellAt = _centre + (guiPoint - _mapArea.center) / before;
            _zoom = Mathf.Clamp(_zoom * factor, 1f, MaxZoom);
            float after = PixelsPerCell(map);
            _centre = cellAt - (guiPoint - _mapArea.center) / after;
            ClampCentre(map);
        }

        /// <summary>Keeps the map on screen: the centre can't move further than the view allows.</summary>
        private void ClampCentre(WorldMap map)
        {
            float ppc = PixelsPerCell(map);
            float halfW = _mapArea.width / 2f / ppc, halfH = _mapArea.height / 2f / ppc;
            _centre.x = map.Width <= halfW * 2 ? map.Width / 2f : Mathf.Clamp(_centre.x, halfW, map.Width - halfW);
            _centre.y = map.Height <= halfH * 2 ? map.Height / 2f : Mathf.Clamp(_centre.y, halfH, map.Height - halfH);
        }

        private Rect ToScreen(Rect gui, Rect safe) =>
            new Rect(safe.x + gui.x * _guiScale, safe.yMax - gui.yMax * _guiScale, gui.width * _guiScale, gui.height * _guiScale);

        private void EnsureStyles()
        {
            if (_button != null) return;
            _title = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold };
            _title.normal.textColor = new Color(0.96f, 0.9f, 0.76f);
            _button = new GUIStyle(GUI.skin.button) { fontSize = 16 };
            _label = new GUIStyle(GUI.skin.label) { fontSize = 17, fontStyle = FontStyle.Bold };
            _label.normal.textColor = Color.white;
            _small = new GUIStyle(GUI.skin.label) { fontSize = 13 };
            _small.normal.textColor = new Color(0.86f, 0.86f, 0.86f);
            _rich = new GUIStyle(_small) { richText = true, wordWrap = true };
            _city = new GUIStyle(GUI.skin.label) { fontSize = 12 };
            _city.normal.textColor = new Color(0.1f, 0.07f, 0.05f);
            _playerCity = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold };
            _playerCity.normal.textColor = WorldMapPainter.PlayerColor;
            _messageStyle = new GUIStyle(GUI.skin.box) { fontSize = 14, wordWrap = true, alignment = TextAnchor.MiddleLeft };
            _messageStyle.normal.textColor = Color.white;
        }
    }
}
