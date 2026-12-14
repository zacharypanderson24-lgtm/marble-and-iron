using System.Collections.Generic;
using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Terrain;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// The wall brush (D36): drag from one tile to another to lay a straight line of palisade, stone wall,
    /// rampart, ditch, gate or towers, or an L with one corner (like roads); <see cref="WallKind.None"/> clears.
    /// The preview shows each tile in the piece's colour, or red where it can't go (water, mountain, a building,
    /// a road without a gate).
    /// Desktop: left-drag draws (right or middle drag, the wheel and the keys still move the camera), a click
    /// lays one tile, right-click or Esc stops. Touch: one finger draws; two fingers pan and pinch.
    /// </summary>
    public sealed class WallTool : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;
        [SerializeField] private Camera viewCamera;
        [SerializeField] private Material outlineMaterial;

        private static readonly Color32 Clear = new Color32(200, 200, 200, 255);

        /// <summary>Preview colour for each kind of piece.</summary>
        public static Color32 ColorFor(WallKind k) => k switch
        {
            WallKind.Palisade => new Color32(150, 105, 60, 255),
            WallKind.TimberGate => new Color32(190, 140, 80, 255),
            WallKind.TimberTower => new Color32(120, 80, 45, 255),
            WallKind.StoneWall => new Color32(200, 200, 190, 255),
            WallKind.StoneGate => new Color32(230, 225, 205, 255),
            WallKind.StoneTower => new Color32(170, 170, 165, 255),
            WallKind.Rampart => new Color32(140, 120, 80, 255),
            WallKind.Ditch => new Color32(90, 70, 50, 255),
            _ => new Color32(200, 200, 200, 255),
        };
        private static readonly Color32 Blocked = new Color32(235, 80, 60, 255);
        private const float Inset = 0.2f, Lift = 0.09f;

        private CameraController _controller;
        private bool _active, _painting, _hasHover;
        private int _fingerId = -1;
        private TileCoord _start, _end;
        private Vector2 _rightPress;
        private GameObject _preview;
        private Mesh _previewMesh;
        private readonly List<Vector3> _v = new List<Vector3>();
        private readonly List<Color32> _c = new List<Color32>();
        private readonly List<int> _t = new List<int>();

        public bool Active => _active;
        public WallKind Kind { get; private set; } = WallKind.Palisade;
        /// <summary>Set by the build bar to show the result of the last stroke.</summary>
        public System.Action<CommandResult> Reported;

        private World World => game != null && game.Simulation != null ? game.Simulation.World : null;
        private TerrainMap Map => World?.Terrain;

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
            if (viewCamera == null) viewCamera = Camera.main;
            if (outlineMaterial == null)
            {
                var terrain = FindAnyObjectByType<TerrainView>();
                if (terrain != null) outlineMaterial = terrain.Material;
            }
        }

        public void Begin(WallKind kind)
        {
            Kind = kind;
            _active = true;
            _painting = false;
            _hasHover = false;
            SetCameraDrag(false);
        }

        public void Stop()
        {
            _active = false;
            _painting = false;
            _fingerId = -1;
            SetCameraDrag(true);
            if (_preview != null) _preview.SetActive(false);
        }

        private void SetCameraDrag(bool pans)
        {
            if (_controller == null && viewCamera != null) _controller = viewCamera.GetComponent<CameraController>();
            if (_controller != null) _controller.LeftDragPans = pans;
        }

        private void OnDisable() => Stop();

        private void OnDestroy()
        {
            if (_previewMesh != null) Destroy(_previewMesh);
        }

        private void Update()
        {
            if (!_active || Map == null) return;
            SetCameraDrag(false);

            if (Input.GetKeyDown(KeyCode.Escape)) { Stop(); return; }
            if (Input.GetMouseButtonDown(1)) _rightPress = Input.mousePosition;
            if (Input.GetMouseButtonUp(1) && ((Vector2)Input.mousePosition - _rightPress).magnitude < 6f) { Stop(); return; }

            if (Input.touchCount > 0) HandleTouch();
            else if (Input.mousePresent) HandleMouse();
            Draw();
        }

        private void HandleMouse()
        {
            Vector2 pos = Input.mousePosition;
            TileCoord tile = default;
            bool onMap = !PointerBlock.Contains(pos) && GroundPick.ScreenToTile(viewCamera, Map, pos, out tile);
            if (Input.GetMouseButtonDown(0) && onMap) { _painting = true; _start = _end = tile; }
            if (_painting)
            {
                if (onMap) _end = tile;
                if (!Input.GetMouseButton(0)) { _painting = false; Submit(); }
                return;
            }
            _hasHover = onMap;
            if (onMap) _start = _end = tile;
        }

        private void HandleTouch()
        {
            _hasHover = false;
            if (Input.touchCount > 1) { _painting = false; _fingerId = -1; return; }
            var t = Input.GetTouch(0);
            if (t.phase == TouchPhase.Began)
            {
                if (PointerBlock.Contains(t.position) || !GroundPick.ScreenToTile(viewCamera, Map, t.position, out var s)) return;
                _painting = true;
                _fingerId = t.fingerId;
                _start = _end = s;
                return;
            }
            if (!_painting || t.fingerId != _fingerId) return;
            if (GroundPick.ScreenToTile(viewCamera, Map, t.position, out var tile)) _end = tile;
            if (t.phase == TouchPhase.Ended) { _painting = false; _fingerId = -1; Submit(); }
            else if (t.phase == TouchPhase.Canceled) { _painting = false; _fingerId = -1; }
        }

        private void Submit()
        {
            var result = game.Simulation.Submit(new BuildWallCommand(RoadMap.Path(_start, _end), Kind));
            Reported?.Invoke(result);
        }

        private void Draw()
        {
            bool show = _painting || _hasHover;
            if (_preview == null)
            {
                if (!show || outlineMaterial == null) return;
                _preview = new GameObject("Wall preview");
                _preview.transform.SetParent(transform, false);
                _previewMesh = new Mesh { name = "Wall preview" };
                _preview.AddComponent<MeshFilter>().sharedMesh = _previewMesh;
                var mr = _preview.AddComponent<MeshRenderer>();
                mr.sharedMaterial = outlineMaterial;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            _preview.SetActive(show);
            if (!show) return;
            _v.Clear(); _c.Clear(); _t.Clear();
            foreach (var p in RoadMap.Path(_start, _end))
            {
                if (!Map.InBounds(p.X, p.Y)) continue;
                var color = Kind == WallKind.None ? (World.Walls.Has(p.X, p.Y) ? Blocked : Clear)
                    : World.Walls.At(p.X, p.Y) == Kind || World.Walls.Blocker(World, p.X, p.Y, Kind) == null ? ColorFor(Kind) : Blocked;
                int i = _v.Count;
                _v.Add(P(p.X + Inset, p.Y + Inset));
                _v.Add(P(p.X + 1 - Inset, p.Y + Inset));
                _v.Add(P(p.X + Inset, p.Y + 1 - Inset));
                _v.Add(P(p.X + 1 - Inset, p.Y + 1 - Inset));
                _c.Add(color); _c.Add(color); _c.Add(color); _c.Add(color);
                _t.Add(i); _t.Add(i + 2); _t.Add(i + 1);
                _t.Add(i + 1); _t.Add(i + 2); _t.Add(i + 3);
            }
            _previewMesh.Clear();
            _previewMesh.SetVertices(_v);
            _previewMesh.SetColors(_c);
            _previewMesh.SetTriangles(_t, 0);
            _previewMesh.RecalculateBounds();
        }

        private Vector3 P(float x, float z) => new Vector3(x, GroundPick.HeightAt(Map, x, z) + Lift, z);
    }
}
