using MarbleIron.Sim;
using MarbleIron.Sim.Geography;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// The world map (D32), opened from the Map button at the top right: the greater Mediterranean-style world the
    /// settlement belongs to, with its regions and their cities and the player's settlement marked in gold.
    /// Drag to pan, mouse wheel, pinch or the + and − buttons to zoom; click or tap a region to read about it.
    /// Three layers: terrain, regions and fertility. The game keeps running while it is open.
    /// A dev-quality IMGUI window until the real UI (1.10); sized for touch.
    /// </summary>
    public sealed class WorldMapWindow : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;

        /// <summary>Pixels per cell in the texture.</summary>
        public const int TextureScale = 4;
        private const float TopBar = 60f, DragThreshold = 10f, MaxZoom = 8f;

        private bool _open;
        private Texture2D _texture;
        private WorldMap _paintedFor;
        private WorldMapLayer _paintedLayer, _layer = WorldMapLayer.Terrain;
        private float _zoom = 1f;          // 1 = the whole map fits
        private Vector2 _centre;           // cells
        private Vector2 _pressAt, _lastDrag;
        private bool _pressed, _dragging;
        private float _pinchDistance;
        private MapRegion _selected;
        private GUIStyle _title, _button, _label, _small, _city, _playerCity;
        private Rect _mapArea;             // GUI units, set each OnGUI
        private float _guiScale = 1f;

        public bool IsOpen => _open;

        /// <summary>True while the map covers the screen, so other on-screen controls can stand aside.</summary>
        public static bool AnyOpen { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => AnyOpen = false;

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

        private void OnDisable()
        {
            PointerBlock.Clear(this);
            if (_open) AnyOpen = false;
        }

        private void OnWorldReplaced(Simulation sim)
        {
            _selected = null;
            _paintedFor = null;
            ResetView();
        }

        public void Toggle()
        {
            _open = !_open;
            AnyOpen = _open;
            if (_open)
            {
                ResetView();
                var tool = FindAnyObjectByType<BuildTool>();
                if (tool != null) tool.Cancel();
            }
        }

        private WorldMap Map => game != null && game.Simulation != null ? game.Simulation.World.Map : null;

        private void ResetView()
        {
            var map = Map;
            _zoom = 1f;
            _centre = map != null ? new Vector2(map.Width / 2f, map.Height / 2f) : Vector2.zero;
        }

        private void EnsureTexture(WorldMap map)
        {
            if (_texture != null && _paintedFor == map && _paintedLayer == _layer) return;
            int w = map.Width * TextureScale, h = map.Height * TextureScale;
            if (_texture == null || _texture.width != w || _texture.height != h)
            {
                if (_texture != null) Destroy(_texture);
                _texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "World map" };
            }
            _texture.SetPixels32(WorldMapPainter.Paint(map, _layer, TextureScale));
            _texture.Apply(false);
            _paintedFor = map;
            _paintedLayer = _layer;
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

            // The button, left of the Population button.
            var br = new Rect(w - 110 - 150 - 100, 8, 92, 44);
            GUI.color = _open ? new Color(1f, 0.85f, 0.4f) : Color.white;
            if (GUI.Button(br, "Map", _button)) Toggle();
            GUI.color = Color.white;
            if (!_open)
            {
                PointerBlock.Set(this, ToScreen(br, safe));
                return;
            }

            // Everything below the top bar belongs to the map.
            var panel = new Rect(4, TopBar, w - 8, h - TopBar - 4);
            PointerBlock.Set(this, new Rect(0, 0, Screen.width, Screen.height));
            GUI.Box(panel, GUIContent.none);
            GUI.Box(panel, GUIContent.none);

            // Header: title, layers, zoom, close.
            float x = panel.x + 10, y = panel.y + 6;
            GUI.Label(new Rect(x, y, 260, 34), "The known world", _title);
            float bx = x + 230;
            bx = LayerButton(bx, y, "Terrain", WorldMapLayer.Terrain);
            bx = LayerButton(bx, y, "Regions", WorldMapLayer.Regions);
            bx = LayerButton(bx, y, "Fertility", WorldMapLayer.Fertility);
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
            DrawCities(map, local, ppc);
            GUI.EndGroup();

            HandleInput(map, ppc, origin);
            DrawInfo(map);
            if (_layer == WorldMapLayer.Terrain) DrawLegend();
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
                if (!_dragging)
                {
                    Vector2 cell = (e.mousePosition - origin) / ppc;
                    int cx = Mathf.FloorToInt(cell.x), cy = Mathf.FloorToInt(cell.y);
                    var r = map.InBounds(cx, cy) ? map.RegionAt(cx, cy) : null;
                    if (r != null) _selected = r;
                }
                e.Use();
            }
            // Clicks anywhere on the map panel stop here, so controls underneath don't react.
            else if ((e.type == EventType.MouseDown || e.type == EventType.MouseUp) && e.mousePosition.y > TopBar) e.Use();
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
            _city = new GUIStyle(GUI.skin.label) { fontSize = 12 };
            _city.normal.textColor = new Color(0.1f, 0.07f, 0.05f);
            _playerCity = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold };
            _playerCity.normal.textColor = WorldMapPainter.PlayerColor;
        }
    }
}
