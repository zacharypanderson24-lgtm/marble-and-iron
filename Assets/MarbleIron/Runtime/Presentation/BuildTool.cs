using System.Collections.Generic;
using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Terrain;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Work package 1.4 (first slice): pick a model from the build bar and put it on the map. Homes aren't
    /// placed: the Zoning tab zones land for houses or apartments at levels 1–4 (D23) through <see cref="ZoneTool"/>,
    /// and the Roads tab draws roads (1.3) through <see cref="RoadTool"/>.
    /// Desktop: the preview follows the cursor; click to build, R to turn it, right-click or Esc to stop.
    /// Touch: tap a spot to move the preview there, tap the preview again to build. Demolish removes
    /// whatever is tapped. Everything goes through <see cref="PlaceBuildingCommand"/> and
    /// <see cref="DemolishCommand"/>, so the simulation stays the only owner of the town.
    /// A dev-quality bar until the mobile HUD (1.10) replaces it; buttons are sized for touch.
    /// </summary>
    public sealed class BuildTool : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;
        [SerializeField] private BuildingCatalog catalog;
        [SerializeField] private Camera viewCamera;
        [SerializeField] private Material outlineMaterial;
        [SerializeField] private ZoneTool zoneTool;
        [SerializeField] private RoadTool roadTool;
        [SerializeField] private WallTool wallTool;

        private enum GroupKind { Roads, Housing, Buildings, Walls }

        /// <summary>A group in the Build window: a catalogue category, or one of the drawing tools.</summary>
        private sealed class Group
        {
            public string Label, Category;
            public GroupKind Kind;
            public (string label, ZoneKind zone)[] Zones;   // work land zoned from this group, before its buildings
            public string[] Extra;                          // buildings of another category shown here too
            public System.Func<BuildingType, bool> Filter;  // which of the category's buildings it shows (null: all)
            public string Hint;                             // one line under the group's name
            public bool Aqueduct;                           // D50: an Aqueduct drawing button first
        }

        /// <summary>The Build window's groups, in order (D43). Trade shows once the catalogue has trade buildings.</summary>
        private static readonly Group[] Groups =
        {
            new Group { Label = "Roads", Kind = GroupKind.Roads, Hint = "Every building needs one" },
            new Group { Label = "Housing", Kind = GroupKind.Housing, Hint = "Zone land; homes grow" },
            new Group { Label = "Farms & food", Category = "agriculture", Kind = GroupKind.Buildings, Hint = "Farms, herds, fishing",
                        Zones = new[] { ("Farmland", ZoneKind.Farmland), ("Pasture", ZoneKind.Pasture) } },
            new Group { Label = "Town services", Category = "civic", Kind = GroupKind.Buildings, Extra = new[] { MarbleIron.Sim.Trade.TradeSystem.MarketId },
                        Hint = "Water, market, temple, taxes", Aqueduct = true },   // D47, D50
            new Group { Label = "Industry", Category = "industrial", Kind = GroupKind.Buildings, Hint = "Quarries, mines, timber",
                        Filter = t => !MarbleIron.Sim.Economy.Workshops.IsWorkshop(t) && !MarbleIron.Sim.Economy.Storage.IsStorage(t) && !t.Id.Contains("Warehouse"),
                        Zones = new[] { ("Quarry ground", ZoneKind.QuarryArea) } },
            new Group { Label = "Workshops", Category = "industrial", Kind = GroupKind.Buildings, Hint = "Planks, metal, goods",
                        Filter = t => MarbleIron.Sim.Economy.Workshops.IsWorkshop(t) },
            new Group { Label = "Storage", Category = "industrial", Kind = GroupKind.Buildings, Hint = "Room for what you make",
                        Filter = t => MarbleIron.Sim.Economy.Storage.IsStorage(t) || t.Id.Contains("Warehouse") },
            new Group { Label = "Defence", Category = "defence", Kind = GroupKind.Buildings, Hint = "Towers, barracks, arms" },
            new Group { Label = "Walls", Kind = GroupKind.Walls, Hint = "Draw walls and gates" },
            new Group { Label = "Trade", Category = "commerce", Kind = GroupKind.Buildings, Hint = "Market, caravans, ships" },
        };

        /// <summary>The wall brush's pieces (D36), in the order the Walls tab shows them.</summary>
        private static readonly WallKind[] WallPieces =
        {
            WallKind.Palisade, WallKind.TimberGate, WallKind.TimberTower, WallKind.Ditch, WallKind.Rampart,
            WallKind.StoneWall, WallKind.StoneGate, WallKind.StoneTower,
        };

        /// <summary>
        /// Which defence pieces go on the Defence tab. Walls, palisades, ditches, ramparts and wall towers (the 16
        /// neighbour-mask pieces, _00–_15) and the gatehouses are drawn with the Walls tab (D36), so they stay off;
        /// the rest (watchtower, armory, principia, ballista, harbour tower...) are placed one at a time.
        /// </summary>
        public static bool ShowDefencePiece(string id)
        {
            int u = id.LastIndexOf('_');
            bool masked = u > 0 && id.Length - u == 3 && char.IsDigit(id[u + 1]) && char.IsDigit(id[u + 2]);
            return !masked && !id.EndsWith("Gatehouse");
        }

        private const float ItemHeight = 52f, ItemWidth = 176f, Pad = 6f;

        private CameraController _controller;
        private int _group = -1, _page;
        private bool _demolish;
        private BuildingType _selected;
        private int _rotation;
        private TileCoord _origin;
        private bool _hasSpot, _spotOk;
        private string _spotReason;
        private string _message;
        private GUIStyle _smallButton;
        private float _messageUntil;
        private Vector2 _rightPress;

        private GameObject _ghost;
        private string _ghostId;
        private GameObject _outline;
        private Mesh _outlineMesh;
        private GUIStyle _button, _label, _left, _title, _groupButton, _itemButton;
        private readonly List<BuildingCatalog.Entry> _items = new List<BuildingCatalog.Entry>();

        public BuildingType Selected => _selected;
        public bool Demolishing => _demolish;

        /// <summary>A tool is in hand: placing, demolishing, zoning, drawing roads or walls.</summary>
        public bool Busy => _selected != null || _demolish || Zoning || Roading || Walling;

        private bool _busyLastFrame;

        private World World => game != null && game.Simulation != null ? game.Simulation.World : null;
        private TerrainMap Map => World?.Terrain;

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
            if (catalog == null) catalog = BuildingCatalog.Load();
            if (viewCamera == null) viewCamera = Camera.main;
            if (outlineMaterial == null)
            {
                var terrain = FindAnyObjectByType<TerrainView>();
                if (terrain != null) outlineMaterial = terrain.Material;   // vertex-coloured, so it can draw the outline
            }
            HookZoneTool();
        }

        private void HookZoneTool()
        {
            if (zoneTool == null) zoneTool = FindAnyObjectByType<ZoneTool>();
            if (zoneTool != null) zoneTool.Reported = r => { if (!r.Accepted) Say(r.Reason, 2.5f); else if (game.Clock.Speed == GameSpeed.Paused) Say("Zoned: homes grow when the game is unpaused", 2.5f); else if (World.Roads.Count == 0 && zoneTool.Zone.Density() != HousingDensity.None) Say("Homes need a road beside the zone: draw one from Build, Roads", 3.5f); };
            if (roadTool == null) roadTool = FindAnyObjectByType<RoadTool>();
            if (roadTool != null) roadTool.Reported = r => { if (!r.Accepted) Say(r.Reason, 2.5f); else if (game.Clock.Speed == GameSpeed.Paused) Say(roadTool.Aqueduct ? "Ordered: the aqueduct appears when the game is unpaused" : "Ordered: the road appears when the game is unpaused", 2.5f); };
            if (wallTool == null) wallTool = FindAnyObjectByType<WallTool>();
            if (wallTool != null) wallTool.Reported = r => { if (!r.Accepted) Say(r.Reason, 2.5f); else if (game.Clock.Speed == GameSpeed.Paused) Say("Ordered: it is built when the game is unpaused", 2.5f); };
        }

        private bool Zoning => zoneTool != null && zoneTool.Active;
        private bool Roading => roadTool != null && roadTool.Active;
        private bool Walling => wallTool != null && wallTool.Active;

        private void StopZoning()
        {
            if (zoneTool != null && zoneTool.Active) zoneTool.Stop();
            if (roadTool != null && roadTool.Active) roadTool.Stop();
            if (wallTool != null && wallTool.Active) wallTool.Stop();
        }

        private void OnDisable()
        {
            PointerBlock.Clear(this);
            if (_controller != null) _controller.Tapped -= OnTapped;
            _controller = null;
        }

        private void OnDestroy()
        {
            if (_outlineMesh != null) Destroy(_outlineMesh);
            if (_reachMesh != null) Destroy(_reachMesh);
        }

        // ---- Selection ----

        public void Select(string typeId)
        {
            StopZoning();
            _demolish = false;
            _selected = null;
            if (World != null) World.BuildingTypes.TryGet(typeId, out _selected);
            _hasSpot = false;
            if (_selected != null && Input.touchCount == 0 && Input.mousePresent) UpdateHover(Input.mousePosition);
            RefreshPreview();
        }

        /// <summary>
        /// Opens the Build window at the group with this label ("Roads", "Housing", "Farms & food"...); Roads
        /// takes up the road tool straight away, as pressing it does. Used by the tutorial's Show me (D46).
        /// Returns false if the group isn't shown (nothing in the catalogue for it).
        /// </summary>
        public bool ShowGroup(string label)
        {
            Cancel();
            Hud.Show(HudPanel.Build);
            foreach (int gi in VisibleGroups())
                if (Groups[gi].Label == label) { OpenGroup(gi); return true; }
            _group = -1;
            return false;
        }

        public void StartDemolish()
        {
            StopZoning();
            _selected = null;
            _demolish = true;
            _hasSpot = false;
            RefreshPreview();
        }

        public void Cancel()
        {
            StopZoning();
            _selected = null;
            _demolish = false;
            _hasSpot = false;
            RefreshPreview();
        }

        public void Rotate(int steps = 1)
        {
            _rotation = (((_rotation + steps) % 4) + 4) % 4;
            RefreshPreview();
        }

        // ---- Input ----

        private void Update()
        {
            if (zoneTool == null || roadTool == null) HookZoneTool();
            if (_controller == null && viewCamera != null)
            {
                _controller = viewCamera.GetComponent<CameraController>();
                if (_controller != null) _controller.Tapped += OnTapped;
            }
            // Opening another window puts the tool away (Demolish closes the windows and keeps its own state).
            if (Busy && !_demolish && Hud.Open != HudPanel.Build) Cancel();
            if (_demolish && Hud.Open != HudPanel.None) Cancel();
            // Esc with a tool in hand puts it away and returns to the Build window (zone, road and wall tools
            // stop themselves); Esc with the window empty-handed closes it.
            if (Input.GetKeyDown(KeyCode.Escape) && !_busyLastFrame && !Busy && Hud.IsOpen(HudPanel.Build) && !MainMenu.AnyOpen) Hud.Close();

            bool active = _selected != null || _demolish;
            if (!active) return;

            if (Input.GetKeyDown(KeyCode.Escape)) { Cancel(); return; }
            if (Input.GetKeyDown(KeyCode.R)) Rotate(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? -1 : 1);
            // A right click that doesn't move (a right drag pans the camera) puts the tool away.
            if (Input.GetMouseButtonDown(1)) _rightPress = Input.mousePosition;
            if (Input.GetMouseButtonUp(1) && ((Vector2)Input.mousePosition - _rightPress).magnitude < 6f) { Cancel(); return; }

            // Desktop: the preview follows the cursor.
            if (Input.touchCount == 0 && Input.mousePresent && _selected != null)
            {
                Vector2 pos = Input.mousePosition;
                if (!PointerBlock.Contains(pos)) UpdateHover(pos);
            }
        }

        private void OnTapped(Vector2 screen, int button)
        {
            if (button != 0 || PointerBlock.Contains(screen) || Map == null) return;
            if (!GroundPick.ScreenToGround(viewCamera, Map, screen, out var ground)) return;
            bool touch = Input.touchCount > 0;

            if (_demolish)
            {
                var tile = new TileCoord(Mathf.FloorToInt(ground.x), Mathf.FloorToInt(ground.z));
                Report(game.Simulation.Submit(new DemolishCommand(tile)), "Demolished");
                return;
            }
            if (_selected == null) return;

            var origin = OriginFor(ground, _selected.Footprint);
            // Touch has no hover, so the first tap shows where it would go and a tap on the preview builds.
            if (touch && !(_hasSpot && Covers(ground)))
            {
                SetSpot(origin);
                Say(_spotOk ? "Tap the outline again to build" : _spotReason, 2.5f);
                return;
            }
            if (!touch) SetSpot(origin);
            Report(game.Simulation.Submit(new PlaceBuildingCommand(_selected.Id, _origin, _rotation)), null);
        }

        private bool Covers(Vector3 ground)
        {
            int f = _selected.Footprint;
            float x = ground.x, z = ground.z;
            return x >= _origin.X && z >= _origin.Y && x < _origin.X + f && z < _origin.Y + f;
        }

        private void Report(CommandResult result, string okMessage)
        {
            if (!result.Accepted) { Say(result.Reason, 2.5f); return; }
            if (game.Clock.Speed == GameSpeed.Paused) Say("Ordered: it happens when the game is unpaused", 2.5f);
            else if (okMessage != null) Say(okMessage, 1.2f);
            if (_selected != null) RefreshSpot();
        }

        private void Say(string text, float seconds)
        {
            _message = text;
            _messageUntil = Time.unscaledTime + seconds;
        }

        /// <summary>The footprint's lowest tile when its centre is as close as possible to <paramref name="ground"/>.</summary>
        public static TileCoord OriginFor(Vector3 ground, int footprint) =>
            new TileCoord(Mathf.RoundToInt(ground.x - footprint * 0.5f), Mathf.RoundToInt(ground.z - footprint * 0.5f));

        private void UpdateHover(Vector2 screen)
        {
            if (Map == null || !GroundPick.ScreenToGround(viewCamera, Map, screen, out var ground)) return;
            var origin = OriginFor(ground, _selected.Footprint);
            if (_hasSpot && origin.Equals(_origin)) return;
            SetSpot(origin);
        }

        private void SetSpot(TileCoord origin)
        {
            _origin = origin;
            _hasSpot = true;
            RefreshSpot();
        }

        private void RefreshSpot()
        {
            var r = PlaceBuildingCommand.Check(World, _selected, _origin.X, _origin.Y);   // ground and a road beside it (D48)
            _spotOk = r.Accepted;
            _spotReason = r.Reason;
            RefreshPreview();
        }

        // ---- Preview ----

        private void LateUpdate()
        {
            _busyLastFrame = Busy;
            // The world may change under a resting preview (a building lands at the tick boundary).
            if (_selected != null && _hasSpot && World != null)
            {
                bool ok = PlaceBuildingCommand.Check(World, _selected, _origin.X, _origin.Y).Accepted;
                if (ok != _spotOk) RefreshSpot();
            }
        }

        private void RefreshPreview()
        {
            bool show = _selected != null && _hasSpot && Map != null;
            if (!show || _ghostId != _selected.Id)
            {
                if (_ghost != null) Destroy(_ghost);
                _ghost = null;
                _ghostId = null;
            }
            if (!show)
            {
                if (_outline != null) _outline.SetActive(false);
                if (_reach != null) _reach.SetActive(false);
                return;
            }
            if (_ghost == null)
            {
                var entry = catalog != null ? catalog.Find(_selected.Id) : null;
                if (entry != null && entry.prefab != null)
                {
                    _ghost = Instantiate(entry.prefab, transform);
                    _ghost.name = "Preview " + _selected.Id;
                    foreach (var r in _ghost.GetComponentsInChildren<Renderer>())
                        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                _ghostId = _selected.Id;
            }
            int f = _selected.Footprint;
            int baseHeight = int.MaxValue;
            for (int b = _origin.Y; b <= _origin.Y + f; b++)
                for (int a = _origin.X; a <= _origin.X + f; a++)
                    baseHeight = Mathf.Min(baseHeight, Map.VertexHeight(a, b));
            if (_ghost != null)
            {
                _ghost.transform.SetPositionAndRotation(BuildingsView.Placement(f, _origin, baseHeight, _rotation, out var rot), rot);
                _ghost.SetActive(_spotOk);   // a red outline alone reads better than a model sunk into a hill or a river
            }
            DrawOutline(f, _spotOk ? new Color32(120, 230, 110, 255) : new Color32(235, 80, 60, 255));
            DrawReach(f);
        }

        private GameObject _reach;
        private Mesh _reachMesh;

        /// <summary>A service building's reach (D47): a gold frame round the homes it would serve.</summary>
        private void DrawReach(int f)
        {
            var service = _selected != null && _hasSpot ? Services.TypeOf(_selected) : null;
            if (service == null || outlineMaterial == null) { if (_reach != null) _reach.SetActive(false); return; }
            if (_reach == null)
            {
                _reach = new GameObject("Service reach");
                _reach.transform.SetParent(transform, false);
                _reachMesh = new Mesh { name = "Service reach" };
                _reach.AddComponent<MeshFilter>().sharedMesh = _reachMesh;
                var mr = _reach.AddComponent<MeshRenderer>();
                mr.sharedMaterial = outlineMaterial;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            _reach.SetActive(true);
            int x0 = Mathf.Max(0, _origin.X - service.Reach), y0 = Mathf.Max(0, _origin.Y - service.Reach);
            int x1 = Mathf.Min(Map.Width, _origin.X + f + service.Reach), y1 = Mathf.Min(Map.Height, _origin.Y + f + service.Reach);
            OutlineMesh.Build(_reachMesh, Map, new TileCoord(x0, y0), x1 - x0, y1 - y0, new Color32(240, 200, 90, 255));
        }

        private void DrawOutline(int f, Color32 color)
        {
            if (_outline == null)
            {
                _outline = new GameObject("Footprint outline");
                _outline.transform.SetParent(transform, false);
                _outlineMesh = new Mesh { name = "Footprint outline" };
                _outline.AddComponent<MeshFilter>().sharedMesh = _outlineMesh;
                var mr = _outline.AddComponent<MeshRenderer>();
                mr.sharedMaterial = outlineMaterial;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            _outline.SetActive(outlineMaterial != null);
            OutlineMesh.Build(_outlineMesh, Map, _origin, f, color);
        }

        // ---- Build menu (D43) ----
        // The dock's Build button opens a grid of groups; a group shows its buildings (or zones, roads, walls);
        // picking one shrinks the window to a one-line strip (what, Turn, Back, Done) so the map stays clear.

        private void OnGUI()
        {
            if (MainMenu.AnyOpen || (World != null && World.Battle != null) || (game != null && game.Visiting != null)) { PointerBlock.Clear(this); if (World?.Battle != null || game?.Visiting != null) Cancel(); return; }   // no building during a battle (D37) or while looking at another town   // no building during a battle (D37)
            if (World == null || World.BuildingTypes.Count == 0)
            {
                if (World != null && catalog == null)
                {
                    GUI.Label(new Rect(10, Screen.height - 120, 600, 24), "No building catalogue: run Marble & Iron > Setup > Rebuild Building Catalog");
                }
                return;
            }
            if (_button == null)
            {
                _button = new GUIStyle(GUI.skin.button) { fontSize = 15, wordWrap = true };
                _smallButton = new GUIStyle(GUI.skin.button) { fontSize = 12, wordWrap = true };
                _itemButton = new GUIStyle(GUI.skin.button) { fontSize = 14, wordWrap = true, richText = true };
                _groupButton = new GUIStyle(GUI.skin.button) { fontSize = 17, fontStyle = FontStyle.Bold, wordWrap = true, richText = true };
                _label = new GUIStyle(GUI.skin.label) { fontSize = 15, alignment = TextAnchor.MiddleCenter };
                _label.normal.textColor = Color.white;
                _left = new GUIStyle(_label) { alignment = TextAnchor.MiddleLeft, richText = true };
                _title = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold };
                _title.normal.textColor = new Color(0.96f, 0.9f, 0.76f);
            }
            float scale = Hud.Scale;
            var size = Hud.Begin(scale);
            float bottom = size.y - Hud.DockSpace;   // the dock's top edge
            float top;

            if (Busy) top = DrawStrip(size, bottom, scale);
            else if (Hud.IsOpen(HudPanel.Build)) top = DrawMenu(size, bottom, scale);
            else { PointerBlock.Clear(this); top = bottom; }

            if (_message != null && Time.unscaledTime < _messageUntil)
            {
                GUI.color = new Color(0, 0, 0, 0.55f);
                var m = new Rect(size.x * 0.5f - 300f, top - 34f, 600f, 28f);
                GUI.DrawTexture(m, Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(m, _message, _label);
            }
        }

        /// <summary>The one-line strip while a tool is in hand. Returns its top edge.</summary>
        private float DrawStrip(Vector2 size, float bottom, float scale)
        {
            string what;
            if (_demolish) what = "Demolish: " + (TouchOnly ? "tap" : "click") + " a building to remove it";
            else if (_selected != null)
            {
                what = $"Placing <b>{BuildingInfo.Name(_selected)}</b>";
                // Why it can't go here (D48: most often the road), so a red outline is never a mystery.
                what += _hasSpot && !_spotOk && !string.IsNullOrEmpty(_spotReason) ? $"\n<color=#ff9c80><size=13>{_spotReason}</size></color>"
                    : "\n<size=13>" + (TouchOnly ? "Tap a spot beside a road" : "Click a spot beside a road") + (Services.IsService(_selected) ? "; the gold frame shows its reach" : "") + "</size>";
            }
            else if (Roading && roadTool.Aqueduct) what = "Drawing an <b>aqueduct</b>: " + (TouchOnly ? "drag a finger" : "drag") + "\n<size=13>Start at a spring house; water shows in the channel where it flows</size>";
            else if (Roading) what = "Drawing <b>roads</b>: " + (TouchOnly ? "drag a finger" : "drag");
            else if (Walling) what = wallTool.Kind == WallKind.None ? "Removing <b>walls</b>: drag over them" : $"Drawing <b>{WallMap.Name(wallTool.Kind)}</b>: drag";
            else if (Zoning) what = ZoneName(zoneTool.Zone, zoneTool.Level) + ": " + (TouchOnly ? "drag a finger" : "drag");
            else what = "";
            int buttons = (_selected != null ? 1 : 0) + (_demolish ? 0 : 1) + 1;
            float bw = 96f, sw = Mathf.Min(size.x - 16f, 380f + buttons * (bw + Pad));
            var strip = new Rect((size.x - sw) * 0.5f, bottom - ItemHeight - 2 * Pad - 4f, sw, ItemHeight + 2 * Pad);
            PointerBlock.Set(this, Hud.ToScreen(strip, scale));
            Hud.Panel(strip);
            float x = strip.xMax - Pad - bw, y = strip.y + Pad;
            if (GUI.Button(new Rect(x, y, bw, ItemHeight), "Done", _button)) { Cancel(); Hud.Close(); }
            x -= bw + Pad;
            if (!_demolish)
            {
                if (GUI.Button(new Rect(x, y, bw, ItemHeight), "Back", _button)) { Cancel(); Hud.Show(HudPanel.Build); }
                x -= bw + Pad;
            }
            if (_selected != null)
            {
                if (GUI.Button(new Rect(x, y, bw, ItemHeight), TouchOnly ? "Turn" : "Turn (R)", _button)) Rotate();
                x -= bw + Pad;
            }
            GUI.Label(new Rect(strip.x + 10f, y, x - strip.x - 4f, ItemHeight), what, _left);
            return strip.y;
        }

        /// <summary>The Build window: the groups, or the open group's contents. Returns its top edge.</summary>
        private float DrawMenu(Vector2 size, float bottom, float scale)
        {
            var groups = VisibleGroups();
            if (_group >= Groups.Length) _group = -1;
            var g = _group >= 0 ? Groups[_group] : null;
            const float Columns = 4, CellW = 150f, CellH = 64f, Head = 40f;
            float pw = Mathf.Min(size.x - 16f, Columns * (CellW + Pad) + Pad + 8f);
            float bodyH;
            if (g == null) bodyH = Mathf.Ceil(groups.Count / Columns) * (CellH + Pad);
            else if (g.Kind == GroupKind.Housing) bodyH = 3 * (ItemHeight + Pad) + 24f;
            else if (g.Kind == GroupKind.Walls) bodyH = Mathf.Ceil((WallPieces.Length + 1) / Columns) * (ItemHeight + Pad);
            else
            {
                int count = _items.Count + (g.Zones?.Length ?? 0), perPage = ItemColumns(pw) * ItemRows(pw);
                _pages = Mathf.Max(1, (count + perPage - 1) / perPage);
                bodyH = ItemRows(pw) * (ItemHeight + Pad) + (_pages > 1 ? ItemHeight + Pad : 0f);
            }
            float ph = Head + bodyH + Pad + 4f;
            var panel = new Rect((size.x - pw) * 0.5f, bottom - ph - 4f, pw, ph);
            PointerBlock.Set(this, Hud.ToScreen(panel, scale));
            Hud.Panel(panel);

            float x = panel.x + Pad + 4f, y = panel.y + Pad, iw = pw - 2 * Pad - 8f;
            if (g == null) GUI.Label(new Rect(x + 4f, y, iw, 30f), "Build", _title);
            else
            {
                if (GUI.Button(new Rect(x, y, 84f, 32f), "‹ Back", _button)) { _group = -1; _message = null; }
                GUI.Label(new Rect(x + 96f, y, iw - 150f, 30f), g.Label, _title);
            }
            if (GUI.Button(new Rect(panel.xMax - Pad - 44f, y, 40f, 32f), "X", _button)) { Hud.Close(); return bottom; }
            y += Head;

            if (g == null)
            {
                float cw = (iw - (Columns - 1) * Pad) / Columns;
                for (int i = 0; i < groups.Count; i++)
                {
                    int gi = groups[i];
                    var r = new Rect(x + (i % (int)Columns) * (cw + Pad), y + (i / (int)Columns) * (CellH + Pad), cw, CellH);
                    var grp = Groups[gi];
                    if (GUI.Button(r, grp.Hint != null ? $"{grp.Label}\n<size=11>{grp.Hint}</size>" : grp.Label, _groupButton)) OpenGroup(gi);
                }
            }
            else if (g.Kind == GroupKind.Housing) DrawHousing(x, y, iw);
            else if (g.Kind == GroupKind.Walls) DrawWalls(x, y, iw);
            else DrawItems(g, x, y, iw, pw);
            GUI.color = Color.white;
            return panel.y;
        }

        private void OpenGroup(int gi)
        {
            var g = Groups[gi];
            _message = null;
            if (g.Kind == GroupKind.Roads)
            {
                if (roadTool == null) return;
                Cancel();
                roadTool.Begin();
                Say(TouchOnly ? "Drag a finger to draw a road; two fingers move the map" : "Drag to draw a road; right-drag moves the map; Esc to stop", 3f);
                return;
            }
            _group = gi;
            _page = 0;
            FillItems();
        }

        /// <summary>Takes up the road brush as the aqueduct brush (D50).</summary>
        private void StartAqueduct()
        {
            if (roadTool == null) return;
            Cancel();
            roadTool.Begin(aqueduct: true);
            Say(TouchOnly ? "Drag a finger from a spring house to draw the aqueduct" : "Drag from a spring house to draw the aqueduct; Esc to stop", 3f);
        }

        private void DrawHousing(float x, float y, float iw)
        {
            // Rows: houses (low density) and apartments (dense), each with levels 1–4; Unzone and the demand below.
            float rowLabel = 104f, zw = (iw - rowLabel - 4 * Pad) / 4f;
            for (int row = 0; row < 2; row++)
            {
                var zone = row == 0 ? ZoneKind.LowDensityHousing : ZoneKind.DenseHousing;
                float ry = y + row * (ItemHeight + Pad);
                GUI.Label(new Rect(x, ry, rowLabel, ItemHeight), row == 0 ? "Houses" : "Apartments", _left);
                float ix = x + rowLabel;
                for (int level = 1; level <= Housing.MaxLevel; level++)
                {
                    GUI.color = (Color)ZoneTool.ColorFor(zone, level) * 0.5f + Color.white * 0.5f;
                    if (GUI.Button(new Rect(ix, ry, zw, ItemHeight), "Level " + level, _button)) StartZone(zone, level);
                    ix += zw + Pad;
                }
            }
            GUI.color = Color.white;
            float uy = y + 2 * (ItemHeight + Pad);
            GUI.Label(new Rect(x, uy, rowLabel, ItemHeight), "Clear", _left);
            if (GUI.Button(new Rect(x + rowLabel, uy, zw, ItemHeight), "Unzone", _button)) StartZone(ZoneKind.None, 0);
            GUI.Label(new Rect(x + rowLabel + zw + 2 * Pad, uy - 4f, iw - rowLabel - zw - 2 * Pad, ItemHeight + 28f), HomesSummary(), _left);
        }

        private void StartZone(ZoneKind zone, int level)
        {
            if (zoneTool == null) return;
            Cancel();
            zoneTool.Begin(zone, level);
            Say(zone == ZoneKind.Farmland ? "Farmland: pick a crop on the right; within 16×16 tiles of a farmhouse that has a road"
                : zone == ZoneKind.Pasture ? "Pasture: pick a herd on the right; within 16×16 tiles of a livestock farm that has a road"
                : zone == ZoneKind.QuarryArea ? "Quarry ground: within 16×16 tiles of a quarry that has a road"
                : DragHint, 3.5f);
        }

        /// <summary>The Walls group: one button per piece (greyed with its technology until known), and Remove.</summary>
        private void DrawWalls(float x, float y, float iw)
        {
            const int Columns = 4;
            float bw = (iw - (Columns - 1) * Pad) / Columns;
            var research = World.Research;
            int n = WallPieces.Length + 1;
            for (int i = 0; i < n; i++)
            {
                var kind = i < WallPieces.Length ? WallPieces[i] : WallKind.None;
                var tech = WallMap.RequiredTech(kind);
                bool known = research == null || research.Knows(tech);
                GUI.color = known ? (Color)WallTool.ColorFor(kind) * 0.45f + Color.white * 0.55f : new Color(0.6f, 0.6f, 0.6f);
                string label = kind == WallKind.None ? "Remove walls" : known ? WallMap.Name(kind) : WallMap.Name(kind) + "\n(" + MarbleIron.Sim.Tech.TechTree.Get(tech).Name + ")";
                var r = new Rect(x + (i % Columns) * (bw + Pad), y + (i / Columns) * (ItemHeight + Pad), bw, ItemHeight);
                // Locked pieces carry their technology on a second line, so they use the smaller type to fit.
                if (GUI.Button(r, label, known ? _button : _smallButton))
                {
                    if (!known) Say($"{WallMap.Name(kind)} needs {MarbleIron.Sim.Tech.TechTree.Get(tech).Name}: research it in the Army window", 3f);
                    else if (wallTool != null)
                    {
                        Cancel();
                        wallTool.Begin(kind);
                        Say(kind == WallKind.None ? "Drag over walls to remove them" : WallMap.IsGate(kind) ? "Gates go where a wall crosses a road" : DragHint, 3f);
                    }
                }
            }
            GUI.color = Color.white;
        }

        private int _pages = 1;

        private int ItemColumns(float pw) => Mathf.Max(1, (int)((pw - 2 * Pad - 8f + Pad) / (ItemWidth + Pad)));

        /// <summary>Rows of buildings the open group shows on a page: as many as it needs, at most three.</summary>
        private int ItemRows(float pw)
        {
            var g = _group >= 0 ? Groups[_group] : null;
            int count = _items.Count + (g?.Zones?.Length ?? 0);
            return Mathf.Clamp((count + ItemColumns(pw) - 1) / ItemColumns(pw), 1, 3);
        }

        /// <summary>A building group: its zones first (farmland, pasture, quarry ground), then its buildings, in pages.</summary>
        private void DrawItems(Group g, float x, float y, float iw, float pw)
        {
            int columns = ItemColumns(pw), perPage = columns * ItemRows(pw);
            float cw = (iw - (columns - 1) * Pad) / columns;
            int draws = g.Aqueduct && roadTool != null ? 1 : 0;
            int zones = draws + (g.Zones?.Length ?? 0), count = zones + _items.Count;
            _pages = Mathf.Max(1, (count + perPage - 1) / perPage);
            _page = Mathf.Clamp(_page, 0, _pages - 1);
            if (count == 0) GUI.Label(new Rect(x, y, iw, ItemHeight), "Nothing to build here yet.", _left);
            for (int k = _page * perPage, slot = 0; k < Mathf.Min(count, (_page + 1) * perPage); k++, slot++)
            {
                var r = new Rect(x + (slot % columns) * (cw + Pad), y + (slot / columns) * (ItemHeight + Pad), cw, ItemHeight);
                if (k < draws)
                {
                    GUI.color = new Color(0.7f, 0.85f, 1f);
                    if (GUI.Button(r, "<b>Aqueduct</b> (draw)\n<size=11>Carries water from a spring house</size>", _itemButton)) StartAqueduct();
                    GUI.color = Color.white;
                    continue;
                }
                if (k < zones)
                {
                    var (label, zone) = g.Zones[k - draws];
                    GUI.color = (Color)ZoneTool.ColorFor(zone, 1) * 0.5f + Color.white * 0.5f;
                    if (GUI.Button(r, label, _button)) StartZone(zone, 1);
                    GUI.color = Color.white;
                    continue;
                }
                var e = _items[k - zones];
                World.BuildingTypes.TryGet(e.id, out var bt);
                string purpose = BuildingInfo.Purpose(bt);
                string text = bt != null ? $"<b>{BuildingInfo.Name(bt)}</b> {e.footprint}×{e.footprint}" + (purpose.Length > 0 ? $"\n<size=11>{purpose}</size>" : "") : Pretty(e.id);
                if (GUI.Button(r, text, _itemButton)) Select(e.id);
            }
            if (_pages > 1)
            {
                float py = y + ItemRows(pw) * (ItemHeight + Pad);
                GUI.enabled = _page > 0;
                if (GUI.Button(new Rect(x, py, 84f, ItemHeight), "‹", _button)) _page--;
                GUI.enabled = _page < _pages - 1;
                if (GUI.Button(new Rect(x + iw - 84f, py, 84f, ItemHeight), "›", _button)) _page++;
                GUI.enabled = true;
                GUI.Label(new Rect(x + 90f, py, iw - 180f, ItemHeight), $"Page {_page + 1} of {_pages}", _label);
            }
        }

        private static string ZoneName(ZoneKind zone, int level) =>
            zone == ZoneKind.None ? "<b>Unzoning</b>"
            : zone == ZoneKind.LowDensityHousing ? $"Zoning <b>houses, level {level}</b>"
            : zone == ZoneKind.DenseHousing ? $"Zoning <b>apartments, level {level}</b>"
            : zone == ZoneKind.Farmland ? "Zoning <b>farmland</b>"
            : zone == ZoneKind.Pasture ? "Zoning <b>pasture</b>"
            : zone == ZoneKind.QuarryArea ? "Zoning <b>quarry ground</b>"
            : "Zoning";

        private static bool TouchOnly => Input.touchSupported && !Input.mousePresent;

        /// <summary>The groups the Build window shows: building groups only when the catalogue has something in them.</summary>
        private List<int> VisibleGroups()
        {
            _visible.Clear();
            for (int i = 0; i < Groups.Length; i++)
            {
                var g = Groups[i];
                bool show = g.Kind == GroupKind.Roads ? roadTool != null
                    : g.Kind == GroupKind.Housing ? zoneTool != null
                    : g.Kind == GroupKind.Walls ? wallTool != null
                    : g.Filter != null ? HasMatching(g) : HasCategory(g.Category) || (g.Zones != null && zoneTool != null);
                if (show) _visible.Add(i);
            }
            return _visible;
        }

        private readonly List<int> _visible = new List<int>();

        private void FillItems()
        {
            _items.Clear();
            if (_group < 0 || catalog == null || Groups[_group].Kind != GroupKind.Buildings) return;
            string cat = Groups[_group].Category;
            foreach (var e in catalog.Entries)
                if (BuildingCatalog.IsPlaceable(e) && e.category == cat && World.BuildingTypes.TryGet(e.id, out var bt)
                    && (Groups[_group].Filter == null || Groups[_group].Filter(bt))
                    && (cat != "defence" || ShowDefencePiece(e.id))
                    && !e.id.StartsWith("agr_field_")   // fields grow on farmland; they aren't placed
                    && !e.id.StartsWith("civ_1x1_Aqueduct_") && e.id != "civ_1x1_Well"   // D50: aqueducts are drawn; wells are gone
                    && !e.id.StartsWith("agr_pasture_") && !e.id.StartsWith("agr_herd_")   // D28: pasture and herds grow on pasture,
                    && !e.id.StartsWith("agr_vineyard_") && !e.id.StartsWith("agr_olivegrove_"))   // vineyards and groves on farmland
                    _items.Add(e);
            if (Groups[_group].Extra != null)
                foreach (var id in Groups[_group].Extra)
                {
                    var e = catalog.Find(id);
                    if (e != null && World.BuildingTypes.TryGet(id, out _) && !_items.Contains(e)) _items.Add(e);
                }
        }

        private bool HasMatching(Group g)
        {
            if (catalog == null || World == null) return false;
            foreach (var e in catalog.Entries)
                if (e != null && e.category == g.Category && World.BuildingTypes.TryGet(e.id, out var t) && g.Filter(t)) return true;
            return g.Zones != null && zoneTool != null;
        }

        private bool HasCategory(string category)
        {
            if (catalog == null) return false;
            foreach (var e in catalog.Entries) if (e != null && e.category == category) return true;
            return false;
        }

        private static string DragHint =>
            Input.touchSupported && !Input.mousePresent ? "Drag a finger to zone; two fingers move the map"
            : "Drag to zone; right-drag moves the map; Esc to stop";

        private string _summary;
        private float _summaryAt = -1f;

        /// <summary>"Homes 42 · L1 10 · L2 20 · L3 8 · L4 4", refreshed twice a second.</summary>
        private string HomesSummary()
        {
            if (_summary != null && Time.unscaledTime < _summaryAt) return _summary;
            var levels = new int[Housing.MaxLevel + 1];
            int homes = 0;
            foreach (var b in World.Buildings.All)
                if (b.Type.IsHousing) { homes++; levels[Mathf.Clamp(b.Level, 0, Housing.MaxLevel)]++; }
            var pop = World.Population;
            string demand = "";
            if (pop != null)
            {
                demand = "\nWant homes:";
                for (int c = 0; c < Population.ClassCount; c++)
                {
                    int d = pop.Demand((SocialClass)c);
                    if (d > 0) demand += $" L{c + 1}{(pop.NeedsZoning((SocialClass)c) ? "!" : "")}";
                }
                if (demand.EndsWith(":")) demand += " none";
            }
            _summary = $"Homes {homes} (L1 {levels[1]} · L2 {levels[2]} · L3 {levels[3]} · L4 {levels[4]}){demand}";
            _summaryAt = Time.unscaledTime + 0.5f;
            return _summary;
        }

        /// <summary>"res_2x2_L3_B_LCourt" → "L3 LCourt"; "agr_field_ripe_04" → "Field ripe 04".</summary>
        public static string Pretty(string id)
        {
            var p = id.Split('_');
            if (p.Length >= 3 && p[0] == "agr" && p[1] == "field") return "Field " + string.Join(" ", p, 2, p.Length - 2);
            if (p.Length >= 5) return p[2] + " " + p[p.Length - 1];
            return p[p.Length - 1];
        }
    }

    /// <summary>A thin frame round a footprint, lying on the ground. Vertex-coloured, for the terrain shader.</summary>
    public static class OutlineMesh
    {
        private const float Width = 0.09f, Lift = 0.04f;

        public static void Build(Mesh mesh, TerrainMap map, TileCoord origin, int f, Color32 color) =>
            Build(mesh, map, origin, f, f, color);

        /// <summary>A frame round the <paramref name="w"/>×<paramref name="h"/> tiles from <paramref name="origin"/>.</summary>
        public static void Build(Mesh mesh, TerrainMap map, TileCoord origin, int w, int h, Color32 color)
        {
            var v = new List<Vector3>();
            var t = new List<int>();
            float x0 = origin.X, z0 = origin.Y, x1 = origin.X + w, z1 = origin.Y + h;
            for (int i = 0; i < w; i++)
            {
                Strip(v, t, map, new Vector2(x0 + i, z0), new Vector2(x0 + i + 1, z0), new Vector2(0, Width));
                Strip(v, t, map, new Vector2(x0 + i, z1), new Vector2(x0 + i + 1, z1), new Vector2(0, -Width));
            }
            for (int i = 0; i < h; i++)
            {
                Strip(v, t, map, new Vector2(x0, z0 + i), new Vector2(x0, z0 + i + 1), new Vector2(Width, 0));
                Strip(v, t, map, new Vector2(x1, z0 + i), new Vector2(x1, z0 + i + 1), new Vector2(-Width, 0));
            }
            var c = new List<Color32>(v.Count);
            for (int i = 0; i < v.Count; i++) c.Add(color);
            mesh.Clear();
            mesh.SetVertices(v);
            mesh.SetColors(c);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
        }

        private static void Strip(List<Vector3> v, List<int> t, TerrainMap map, Vector2 a, Vector2 b, Vector2 inward)
        {
            int i = v.Count;
            v.Add(P(map, a));
            v.Add(P(map, b));
            v.Add(P(map, a + inward));
            v.Add(P(map, b + inward));
            t.Add(i); t.Add(i + 2); t.Add(i + 1);
            t.Add(i + 1); t.Add(i + 2); t.Add(i + 3);
        }

        private static Vector3 P(TerrainMap map, Vector2 p) => new Vector3(p.x, GroundPick.HeightAt(map, p.x, p.y) + Lift, p.y);
    }
}
