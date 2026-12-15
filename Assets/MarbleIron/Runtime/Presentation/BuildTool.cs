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

        private const string ZoningTab = "zoning", RoadsTab = "roads", WallsTab = "walls";
        private static readonly (string label, string category)[] Tabs =
        {
            ("Roads", RoadsTab), ("Zoning", ZoningTab), ("Farms", "agriculture"), ("Industry", "industrial"),
            ("Civic", "civic"), ("Defence", "defence"), ("Walls", WallsTab),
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

        private const float BarHeight = 52f, ItemHeight = 46f, ItemWidth = 150f, Pad = 6f;

        private CameraController _controller;
        private int _tab = -1, _page;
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
        private GUIStyle _button, _label;
        private readonly List<BuildingCatalog.Entry> _items = new List<BuildingCatalog.Entry>();

        public BuildingType Selected => _selected;
        public bool Demolishing => _demolish;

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
            if (zoneTool != null) zoneTool.Reported = r => { if (!r.Accepted) Say(r.Reason, 2.5f); else if (game.Clock.Speed == GameSpeed.Paused) Say("Zoned: homes grow when the game is unpaused", 2.5f); else if (World.Roads.Count == 0 && zoneTool.Zone.Density() != HousingDensity.None) Say("Homes need a road beside the zone: draw one from the Roads tab", 3.5f); };
            if (roadTool == null) roadTool = FindAnyObjectByType<RoadTool>();
            if (roadTool != null) roadTool.Reported = r => { if (!r.Accepted) Say(r.Reason, 2.5f); else if (game.Clock.Speed == GameSpeed.Paused) Say("Ordered: the road appears when the game is unpaused", 2.5f); };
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
            var r = World.Buildings.CanPlace(_selected, _origin.X, _origin.Y);
            _spotOk = r.Accepted;
            _spotReason = r.Reason;
            RefreshPreview();
        }

        // ---- Preview ----

        private void LateUpdate()
        {
            // The world may change under a resting preview (a building lands at the tick boundary).
            if (_selected != null && _hasSpot && World != null)
            {
                bool ok = World.Buildings.CanPlace(_selected, _origin.X, _origin.Y).Accepted;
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

        // ---- Build bar ----

        private void OnGUI()
        {
            if (MainMenu.AnyOpen || (World != null && World.Battle != null)) { PointerBlock.Clear(this); if (World?.Battle != null) Cancel(); return; }   // no building during a battle (D37)
            if (World == null || World.BuildingTypes.Count == 0)
            {
                if (World != null && catalog == null)
                {
                    GUI.Label(new Rect(10, Screen.height - 30, 600, 24), "No building catalogue: run Marble & Iron > Setup > Rebuild Building Catalog");
                }
                return;
            }
            float scale = Mathf.Max(1f, Screen.dpi / 160f);
            if (_button == null)
            {
                _button = new GUIStyle(GUI.skin.button) { fontSize = 15, wordWrap = true };
                _smallButton = new GUIStyle(GUI.skin.button) { fontSize = 12, wordWrap = true };
                _label = new GUIStyle(GUI.skin.label) { fontSize = 15, alignment = TextAnchor.MiddleCenter };
                _label.normal.textColor = Color.white;
            }
            var safe = Screen.safeArea;
            float width = safe.width / scale;
            // GUI space: origin top left. Put the bar on the safe area's bottom edge.
            float bottomGui = (Screen.height - safe.yMin) / scale;
            GUI.matrix = Matrix4x4.TRS(new Vector3(safe.x, 0, 0), Quaternion.identity, Vector3.one * scale);

            bool open = _tab >= 0;
            float panel = !open ? 0f : Tabs[_tab].category == ZoningTab ? 3 * (ItemHeight + Pad) : ItemHeight + Pad;
            float total = BarHeight + panel + 30f;
            // Input coordinates: origin bottom left, pixels.
            PointerBlock.Set(this, new Rect(safe.x, safe.yMin, safe.width, (BarHeight + panel) * scale));

            float y = bottomGui - BarHeight;
            GUI.Box(new Rect(0, y, width, BarHeight), GUIContent.none);
            float bw = Mathf.Min(120f, (width - Pad * (Tabs.Length + 4)) / (Tabs.Length + 3));
            float x = Pad;
            for (int i = 0; i < Tabs.Length; i++)
            {
                if (Tabs[i].category == "defence" && !HasCategory("defence")) continue;
                bool lit = _tab == i || (Tabs[i].category == RoadsTab && Roading);
                GUI.color = lit ? new Color(1f, 0.85f, 0.4f) : Color.white;
                if (GUI.Button(new Rect(x, y + 4, bw, BarHeight - 8), Tabs[i].label, _button))
                {
                    Cancel();   // switching tabs puts the current tool away
                    _message = null;   // and its hint with it
                    _tab = _tab == i ? -1 : i;
                    _page = 0;
                    FillItems();
                    if (_tab == i && Tabs[i].category == RoadsTab && roadTool != null)
                    {
                        _tab = -1;   // no item row: the tab itself is the tool
                        roadTool.Begin();
                        Say(Input.touchSupported && !Input.mousePresent ? "Drag a finger to draw a road; two fingers move the map" : "Drag to draw a road; right-drag moves the map; Esc to stop", 3f);
                    }
                }
                x += bw + Pad;
            }
            GUI.color = _demolish ? new Color(1f, 0.5f, 0.4f) : Color.white;
            if (GUI.Button(new Rect(x, y + 4, bw, BarHeight - 8), "Demolish", _button))
            {
                if (_demolish) Cancel(); else { StartDemolish(); _tab = -1; }
            }
            x += bw + Pad;
            GUI.color = Color.white;
            if (_selected != null && GUI.Button(new Rect(x, y + 4, bw, BarHeight - 8), "Turn (R)", _button)) Rotate();
            x += bw + Pad;
            if ((_selected != null || _demolish || Zoning || Roading || Walling) && GUI.Button(new Rect(x, y + 4, bw, BarHeight - 8), "Done", _button)) { Cancel(); _tab = -1; }

            // A tab button above may have just closed the row (Roads sets _tab to -1), so check _tab again.
            open = _tab >= 0;
            if (open && Tabs[_tab].category == WallsTab) DrawWallRow(width, y);
            else if (open && Tabs[_tab].category == ZoningTab)
            {
                // Rows: houses (low density) and apartments (dense), each with levels 1–4; then farmland and
                // quarry ground; Unzone on the right.
                float iy = y - 3 * (ItemHeight + Pad);
                GUI.Box(new Rect(0, iy - 2, width, 3 * (ItemHeight + Pad)), GUIContent.none);
                float rowLabel = 104f, zw = Mathf.Min(ItemWidth * 0.62f, (width - rowLabel - 3 * Pad - 100f) / 4f - Pad);
                for (int row = 0; row < 2; row++)
                {
                    var zone = row == 0 ? ZoneKind.LowDensityHousing : ZoneKind.DenseHousing;
                    float ry = iy + row * (ItemHeight + Pad);
                    GUI.Label(new Rect(Pad, ry, rowLabel, ItemHeight), row == 0 ? "Houses" : "Apartments", _label);
                    float ix = Pad + rowLabel;
                    for (int level = 1; level <= Housing.MaxLevel; level++)
                    {
                        bool on = Zoning && zoneTool.Zone == zone && zoneTool.Level == level;
                        GUI.color = on ? new Color(1f, 0.85f, 0.4f) : (Color)ZoneTool.ColorFor(zone, level) * 0.5f + Color.white * 0.5f;
                        if (GUI.Button(new Rect(ix, ry, zw, ItemHeight), "Level " + level, _button))
                        {
                            if (on) Cancel();
                            else if (zoneTool != null) { Cancel(); zoneTool.Begin(zone, level); Say(DragHint, 3f); }
                        }
                        ix += zw + Pad;
                    }
                }
                {
                    float ry = iy + 2 * (ItemHeight + Pad);
                    GUI.Label(new Rect(Pad, ry, rowLabel, ItemHeight), "Work land", _label);
                    float ix = Pad + rowLabel;
                    float ww = (4 * (zw + Pad)) / 3f - Pad;   // three buttons in the four level columns
                    foreach (var (label, zone) in new[] { ("Farmland", ZoneKind.Farmland), ("Pasture", ZoneKind.Pasture), ("Quarry ground", ZoneKind.QuarryArea) })
                    {
                        bool on = Zoning && zoneTool.Zone == zone;
                        GUI.color = on ? new Color(1f, 0.85f, 0.4f) : (Color)ZoneTool.ColorFor(zone, 1) * 0.5f + Color.white * 0.5f;
                        if (GUI.Button(new Rect(ix, ry, ww, ItemHeight), label, _button))
                        {
                            if (on) Cancel();
                            else if (zoneTool != null)
                            {
                                Cancel(); zoneTool.Begin(zone, 1);
                                Say(zone == ZoneKind.Farmland ? "Farmland: pick a crop on the right; within 16×16 tiles of a farmhouse that has a road"
                                    : zone == ZoneKind.Pasture ? "Pasture: pick a herd on the right; within 16×16 tiles of a livestock farm that has a road"
                                    : "Quarry ground: within 16×16 tiles of a quarry that has a road", 3.5f);
                            }
                        }
                        ix += ww + Pad;
                    }
                }
                bool unzoning = Zoning && zoneTool.Zone == ZoneKind.None;
                GUI.color = unzoning ? new Color(1f, 0.85f, 0.4f) : Color.white;
                float ux = Pad + rowLabel + 4 * (zw + Pad);
                if (GUI.Button(new Rect(ux, iy, width - ux - Pad, ItemHeight), "Unzone", _button))
                {
                    if (unzoning) Cancel();
                    else if (zoneTool != null) { Cancel(); zoneTool.Begin(ZoneKind.None, 0); Say(DragHint, 3f); }
                }
                GUI.color = Color.white;
                GUI.Label(new Rect(ux, iy + ItemHeight + Pad, width - ux - Pad, ItemHeight), HomesSummary(), _label);
            }
            else if (open)
            {
                float iy = y - ItemHeight - Pad;
                GUI.Box(new Rect(0, iy - 2, width, ItemHeight + Pad), GUIContent.none);
                int perPage = Mathf.Max(1, (int)((width - 2 * 44f - 4 * Pad) / (ItemWidth + Pad)));
                int pages = Mathf.Max(1, (_items.Count + perPage - 1) / perPage);
                _page = Mathf.Clamp(_page, 0, pages - 1);
                GUI.enabled = _page > 0;
                if (GUI.Button(new Rect(Pad, iy, 44f, ItemHeight), "<", _button)) _page--;
                GUI.enabled = _page < pages - 1;
                if (GUI.Button(new Rect(width - 44f - Pad, iy, 44f, ItemHeight), ">", _button)) _page++;
                GUI.enabled = true;
                float ix = 44f + 2 * Pad;
                for (int k = _page * perPage; k < Mathf.Min(_items.Count, (_page + 1) * perPage); k++)
                {
                    var e = _items[k];
                    bool on = _selected != null && _selected.Id == e.id;
                    GUI.color = on ? new Color(1f, 0.85f, 0.4f) : Color.white;
                    if (GUI.Button(new Rect(ix, iy, ItemWidth, ItemHeight), $"{Pretty(e.id)} ({e.footprint}×{e.footprint})", _button))
                    {
                        if (on) Cancel(); else Select(e.id);
                    }
                    ix += ItemWidth + Pad;
                }
                GUI.color = Color.white;
            }

            if (_message != null && Time.unscaledTime < _messageUntil)
                GUI.Label(new Rect(0, bottomGui - total, width, 26), _message, _label);
        }

        /// <summary>The Walls tab's row: one button per piece (greyed with its technology until known), and Remove.</summary>
        private void DrawWallRow(float width, float y)
        {
            float iy = y - ItemHeight - Pad;
            GUI.Box(new Rect(0, iy - 2, width, ItemHeight + Pad), GUIContent.none);
            int n = WallPieces.Length + 1;
            float bw = Mathf.Min(ItemWidth, (width - Pad * (n + 1)) / n), ix = Pad;
            var research = World.Research;
            for (int i = 0; i < n; i++)
            {
                var kind = i < WallPieces.Length ? WallPieces[i] : WallKind.None;
                var tech = WallMap.RequiredTech(kind);
                bool known = research == null || research.Knows(tech);
                bool on = Walling && wallTool.Kind == kind;
                GUI.color = on ? new Color(1f, 0.85f, 0.4f) : known ? (Color)WallTool.ColorFor(kind) * 0.45f + Color.white * 0.55f : new Color(0.6f, 0.6f, 0.6f);
                string label = kind == WallKind.None ? "Remove" : known ? WallMap.Name(kind) : WallMap.Name(kind) + "\n(" + MarbleIron.Sim.Tech.TechTree.Get(tech).Name + ")";
                // Locked pieces carry their technology on a second line, so they use the smaller type to fit.
                if (GUI.Button(new Rect(ix, iy, bw, ItemHeight), label, known && bw >= 110f ? _button : _smallButton))
                {
                    if (on) Cancel();
                    else if (!known) Say($"{WallMap.Name(kind)} needs {MarbleIron.Sim.Tech.TechTree.Get(tech).Name}: research it in the Army window", 3f);
                    else if (wallTool != null)
                    {
                        Cancel();
                        wallTool.Begin(kind);
                        Say(kind == WallKind.None ? "Drag over walls to remove them" : WallMap.IsGate(kind) ? "Gates go where a wall crosses a road" : DragHint, 3f);
                    }
                }
                ix += bw + Pad;
            }
            GUI.color = Color.white;
        }

        private void FillItems()
        {
            _items.Clear();
            if (_tab < 0 || catalog == null) return;
            string cat = Tabs[_tab].category;
            foreach (var e in catalog.Entries)
                if (BuildingCatalog.IsPlaceable(e) && e.category == cat && World.BuildingTypes.TryGet(e.id, out _)
                    && (cat != "defence" || ShowDefencePiece(e.id))
                    && !e.id.StartsWith("agr_field_")   // fields grow on farmland; they aren't placed
                    && !e.id.StartsWith("agr_pasture_") && !e.id.StartsWith("agr_herd_")   // D28: pasture and herds grow on pasture,
                    && !e.id.StartsWith("agr_vineyard_") && !e.id.StartsWith("agr_olivegrove_"))   // vineyards and groves on farmland
                    _items.Add(e);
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
