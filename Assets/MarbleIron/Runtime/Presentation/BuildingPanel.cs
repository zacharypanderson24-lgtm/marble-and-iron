using System.Collections.Generic;
using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Terrain;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Tap (or click) a building with nothing in hand to see what it is and how it is doing (D47, D48, D53): whether it
    /// has a road, who works there (with Normal, High priority and Close buttons), what a home has and still wants, how many homes a well or temple reaches, why a workshop is
    /// idle. A service building shows its reach as a gold frame. Buildings that need a road and have none carry a
    /// red "No road" tag on the map, so a cut-off building is never a mystery.
    /// </summary>
    public sealed class BuildingPanel : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;
        [SerializeField] private Camera viewCamera;
        [SerializeField] private BuildTool buildTool;
        [SerializeField] private Material outlineMaterial;

        private CameraController _controller;
        private int _selectedId;
        private bool _confirmDemolish;
        private GUIStyle _title, _line, _bad, _button, _tag;
        private GameObject _frame, _reach;
        private Mesh _frameMesh, _reachMesh;
        private int _frameFor = -1, _frameRev = -1;

        // Buildings with no road, refreshed when buildings or roads change.
        private readonly List<Building> _cutOff = new List<Building>();
        private int _buildingRev = -1, _roadRev = -1;
        private World _cutOffWorld;

        /// <summary>At most this many "No road" tags are drawn, nearest the middle of the screen first.</summary>
        private const int MaxTags = 40;

        private World World => game != null && game.Simulation != null ? game.Simulation.World : null;

        /// <summary>The building shown, or null.</summary>
        public Building Selected => World?.Buildings?.Get(_selectedId);

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
            if (viewCamera == null) viewCamera = Camera.main;
            if (buildTool == null) buildTool = FindAnyObjectByType<BuildTool>();
            if (outlineMaterial == null)
            {
                var terrain = FindAnyObjectByType<TerrainView>();
                if (terrain != null) outlineMaterial = terrain.Material;
            }
        }

        private void OnDisable()
        {
            PointerBlock.Clear(this);
            if (_controller != null) _controller.Tapped -= OnTapped;
            _controller = null;
        }

        private void OnDestroy()
        {
            if (_frameMesh != null) Destroy(_frameMesh);
            if (_reachMesh != null) Destroy(_reachMesh);
        }

        private bool Blocked =>
            World == null || MainMenu.AnyOpen || World.Battle != null || (game != null && game.Visiting != null)
            || (buildTool != null && buildTool.Busy);

        private void Update()
        {
            if (_controller == null && viewCamera != null)
            {
                _controller = viewCamera.GetComponent<CameraController>();
                if (_controller != null) _controller.Tapped += OnTapped;
            }
            if (Blocked || Hud.Open != HudPanel.None) Deselect();
            if (_selectedId != 0 && Input.GetKeyDown(KeyCode.Escape)) Deselect();
            UpdateFrame();
        }

        private void OnTapped(Vector2 screen, int button)
        {
            if (button != 0 || Blocked || Hud.Open != HudPanel.None || PointerBlock.Contains(screen)) return;
            var map = World.Terrain;
            if (map == null || !GroundPick.ScreenToGround(viewCamera, map, screen, out var ground)) return;
            var b = World.Buildings.At(Mathf.FloorToInt(ground.x), Mathf.FloorToInt(ground.z));
            if (b == null || b.Id == _selectedId) { Deselect(); return; }
            _selectedId = b.Id;
            _confirmDemolish = false;
        }

        private void Deselect()
        {
            _selectedId = 0;
            _confirmDemolish = false;
        }

        // ---- Highlight and reach on the map ----

        private void UpdateFrame()
        {
            var b = Selected;
            if (b == null || outlineMaterial == null)
            {
                if (_frame != null) _frame.SetActive(false);
                if (_reach != null) _reach.SetActive(false);
                _frameFor = -1;
                return;
            }
            if (_frame == null) _frame = MakeFrame("Selected building", out _frameMesh);
            if (_reach == null) _reach = MakeFrame("Selected reach", out _reachMesh);
            _frame.SetActive(true);
            int rev = World.Roads.Revision * 31 + (World.Jobs?.Revision ?? 0);   // the reach shrinks with the staff (D53)
            if (_frameFor == b.Id && _frameRev == rev) return;
            _frameFor = b.Id;
            _frameRev = rev;
            var map = World.Terrain;
            bool ok = !BuildingInfo.NeedsRoad(b.Type) || World.Roads.Touches(b);
            OutlineMesh.Build(_frameMesh, map, b.Origin, b.Footprint, ok ? new Color32(250, 240, 200, 255) : new Color32(235, 80, 60, 255));
            var service = Services.TypeOf(b.Type);
            _reach.SetActive(service != null);
            if (service != null)
            {
                int reach = World.Services != null ? World.Services.ReachOf(b) : service.Reach;
                int x0 = Mathf.Max(0, b.Origin.X - reach), y0 = Mathf.Max(0, b.Origin.Y - reach);
                int x1 = Mathf.Min(map.Width, b.Origin.X + b.Footprint + reach), y1 = Mathf.Min(map.Height, b.Origin.Y + b.Footprint + reach);
                OutlineMesh.Build(_reachMesh, map, new TileCoord(x0, y0), x1 - x0, y1 - y0, new Color32(240, 200, 90, 255));
            }
        }

        private GameObject MakeFrame(string name, out Mesh mesh)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            mesh = new Mesh { name = name };
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = outlineMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        // ---- GUI ----

        private void OnGUI()
        {
            var world = World;
            if (world == null || world.Buildings == null || MainMenu.AnyOpen || world.Battle != null || (game != null && game.Visiting != null)) { PointerBlock.Clear(this); return; }
            if (_title == null)
            {
                _title = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold };
                _title.normal.textColor = new Color(0.96f, 0.9f, 0.76f);
                _line = new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true };
                _line.normal.textColor = Color.white;
                _bad = new GUIStyle(_line);
                _bad.normal.textColor = new Color(1f, 0.62f, 0.5f);
                _button = new GUIStyle(GUI.skin.button) { fontSize = 15 };
                _tag = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                _tag.normal.textColor = Color.white;
            }
            float scale = Hud.Scale;
            var size = Hud.Begin(scale);
            DrawNoRoadTags(world, scale);
            var b = Selected;
            if (b == null) { PointerBlock.Clear(this); return; }

            var lines = BuildingInfo.Status(world, b);
            float pw = Mathf.Min(320f, size.x - 16f), iw = pw - 24f;
            float h = 46f;
            foreach (var l in lines) h += _line.CalcHeight(new GUIContent(l.TrimStart('!')), iw) + 2f;
            h += 50f;
            bool workplace = world.Jobs != null && Jobs.SpecOf(b.Type).Any;
            if (workplace) h += 44f;
            var panel = new Rect(Hud.Margin, Hud.TopRow + 4f, pw, h);
            PointerBlock.Set(this, Hud.ToScreen(panel, scale));
            Hud.Panel(panel);
            float x = panel.x + 12f, y = panel.y + 8f;
            GUI.Label(new Rect(x, y, iw - 46f, 28f), BuildingInfo.Name(b.Type), _title);
            if (GUI.Button(new Rect(panel.xMax - 48f, y - 2f, 40f, 32f), "X", _button)) { Deselect(); return; }
            y += 38f;
            foreach (var l in lines)
            {
                bool bad = l.StartsWith("!");
                string text = bad ? l.Substring(1) : l;
                float lh = _line.CalcHeight(new GUIContent(text), iw);
                GUI.Label(new Rect(x, y, iw, lh), text, bad ? _bad : _line);
                y += lh + 2f;
            }
            y += 6f;
            // D53: who gets workers first when they are short. High fills first; Closed sends its people elsewhere.
            if (workplace)
            {
                var now = world.Jobs.PriorityOf(b);
                float bw = (iw - 12f) / 3f;
                if (PriorityButton(new Rect(x, y, bw, 34f), "Normal", now == WorkPriority.Normal)) SetPriority(b, WorkPriority.Normal);
                if (PriorityButton(new Rect(x + bw + 6f, y, bw, 34f), "High priority", now == WorkPriority.High)) SetPriority(b, WorkPriority.High);
                if (PriorityButton(new Rect(x + 2f * (bw + 6f), y, bw, 34f), "Close", now == WorkPriority.Closed)) SetPriority(b, WorkPriority.Closed);
                y += 44f;
            }
            // Homes, fields and pastures come and go with their zones; everything placed can be demolished here.
            if (BuildingInfo.NeedsRoad(b.Type))
            {
                if (!_confirmDemolish) { if (GUI.Button(new Rect(x, y, 130f, 36f), "Demolish", _button)) _confirmDemolish = true; }
                else
                {
                    GUI.color = new Color(1f, 0.6f, 0.5f);
                    if (GUI.Button(new Rect(x, y, 130f, 36f), "Yes, demolish", _button))
                    {
                        game.Simulation.Submit(new DemolishCommand(b.Origin));
                        Deselect();
                    }
                    GUI.color = Color.white;
                    if (GUI.Button(new Rect(x + 138f, y, 90f, 36f), "Keep", _button)) _confirmDemolish = false;
                }
            }
            else GUI.Label(new Rect(x, y, iw, 36f), "Grows on zoned land: unzone it to clear", _line);
        }

        private bool PriorityButton(Rect r, string text, bool on)
        {
            if (on) GUI.color = new Color(0.95f, 0.8f, 0.45f);
            bool pressed = GUI.Button(r, text, _button);
            GUI.color = Color.white;
            return pressed && !on;
        }

        private void SetPriority(Building b, WorkPriority p)
        {
            var r = game.Simulation.Submit(new SetWorkPriorityCommand(b.Id, p));
            if (!r.Accepted) Debug.Log("Work priority: " + r.Reason);
        }

        /// <summary>A red "No road" tag over every placed building that has lost (or never had) its road.</summary>
        private void DrawNoRoadTags(World world, float scale)
        {
            if (viewCamera == null || Hud.Open == HudPanel.Map) return;
            if (_cutOffWorld != world || _buildingRev != world.Buildings.Revision || _roadRev != world.Roads.Revision)
            {
                _cutOffWorld = world;
                _buildingRev = world.Buildings.Revision;
                _roadRev = world.Roads.Revision;
                _cutOff.Clear();
                foreach (var b in world.Buildings.All)
                    if (BuildingInfo.NeedsRoad(b.Type) && !world.Roads.Touches(b)) _cutOff.Add(b);
            }
            if (_cutOff.Count == 0) return;
            var safe = Screen.safeArea;
            int drawn = 0;
            foreach (var b in _cutOff)
            {
                if (drawn >= MaxTags) break;
                float half = b.Footprint * 0.5f;
                var top = new Vector3(b.Origin.X + half, b.BaseHeight * TerrainMeshBuilder.LevelHeight + 0.4f + b.Footprint * 0.35f, b.Origin.Y + half);
                var p = viewCamera.WorldToScreenPoint(top);
                if (p.z <= 0 || p.x < 0 || p.y < 0 || p.x > Screen.width || p.y > Screen.height) continue;
                var r = new Rect((p.x - safe.x) / scale - 34f, (safe.yMax - p.y) / scale - 12f, 68f, 22f);
                GUI.color = new Color(0.75f, 0.15f, 0.1f, 0.9f);
                GUI.DrawTexture(r, Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(r, "No road", _tag);
                drawn++;
            }
        }
    }
}
