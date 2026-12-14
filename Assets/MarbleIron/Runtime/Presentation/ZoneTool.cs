using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Terrain;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// The zoning brush (D23): drag a rectangle to zone it for houses (low density) or apartments (dense) at
    /// a level from 1 to 4, or to unzone it. Desktop: left-drag paints (right or middle drag, the wheel and the keys still move the
    /// camera), a click zones one tile, right-click or Esc stops. Touch: one finger paints; two fingers pan and
    /// pinch as usual. Sends a <see cref="ZoneCommand"/> when the drag ends. Started from the build bar.
    /// </summary>
    public sealed class ZoneTool : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;
        [SerializeField] private Camera viewCamera;
        [SerializeField] private Material outlineMaterial;

        private CameraController _controller;
        private ZoneKind _zone;
        private int _level = 1;
        private bool _active, _painting;
        private int _fingerId = -1;
        private TileCoord _start, _end;
        private bool _hasHover;
        private Vector2 _rightPress;
        private GameObject _outline;
        private Mesh _outlineMesh;

        public bool Active => _active;
        public ZoneKind Zone => _zone;
        public int Level => _level;
        /// <summary>The crop (farmland) or herd (pasture) to zone, as its enum value (D28). Kept between strokes; set by <see cref="FarmZonePicker"/>.</summary>
        public byte Choice
        {
            get => _zone == ZoneKind.Farmland ? _crop : _zone == ZoneKind.Pasture ? _herd : (byte)0;
            set { if (_zone == ZoneKind.Farmland) _crop = value; else if (_zone == ZoneKind.Pasture) _herd = value; }
        }
        private byte _crop = (byte)MarbleIron.Sim.Food.Crop.Wheat, _herd = (byte)MarbleIron.Sim.Food.Livestock.Chickens;

        /// <summary>The tile under the pointer while the brush is out (mouse hover or the start of a touch stroke).</summary>
        public bool TryHover(out TileCoord tile)
        {
            tile = _end;
            return _active && (_hasHover || _painting);
        }
        /// <summary>Set by the build bar to show the result of the last stroke.</summary>
        public System.Action<CommandResult> Reported;

        private World World => game != null && game.Simulation != null ? game.Simulation.World : null;
        private TerrainMap Map => World?.Terrain;

        private static readonly Color32[] LowColors =
            { new Color32(178, 232, 150, 255), new Color32(132, 206, 106, 255), new Color32(92, 172, 72, 255), new Color32(54, 132, 46, 255) };
        private static readonly Color32[] DenseColors =
            { new Color32(246, 200, 136, 255), new Color32(232, 160, 88, 255), new Color32(208, 120, 52, 255), new Color32(170, 84, 30, 255) };

        /// <summary>Green for houses, orange for apartments (darker for higher levels), wheat for farmland, grey for quarry ground; red for unzoning.</summary>
        public static Color32 ColorFor(ZoneKind zone, int level)
        {
            int i = Mathf.Clamp(level, 1, 4) - 1;
            return zone == ZoneKind.LowDensityHousing ? LowColors[i]
                : zone == ZoneKind.DenseHousing ? DenseColors[i]
                : zone == ZoneKind.Farmland ? new Color32(226, 204, 96, 255)
                : zone == ZoneKind.QuarryArea ? new Color32(150, 146, 140, 255)
                : zone == ZoneKind.Pasture ? FarmZonePicker.PastureColor
                : new Color32(235, 80, 60, 255);
        }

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

        public void Begin(ZoneKind zone, int level)
        {
            _zone = zone;
            _level = level;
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
            if (_outline != null) _outline.SetActive(false);
        }

        private void SetCameraDrag(bool pans)
        {
            if (_controller == null && viewCamera != null) _controller = viewCamera.GetComponent<CameraController>();
            if (_controller != null) _controller.LeftDragPans = pans;
        }

        private void OnDisable() => Stop();

        private void OnDestroy()
        {
            if (_outlineMesh != null) Destroy(_outlineMesh);
        }

        private void Update()
        {
            if (!_active || Map == null) return;
            SetCameraDrag(false);   // the camera may have been added after Begin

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
            bool overUi = PointerBlock.Contains(pos);
            TileCoord tile = default;
            bool onMap = !overUi && GroundPick.ScreenToTile(viewCamera, Map, pos, out tile);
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
            if (Input.touchCount > 1)
            {
                // A second finger turns the stroke into a camera gesture.
                _painting = false;
                _fingerId = -1;
                return;
            }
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
            var command = _zone == ZoneKind.Farmland ? ZoneCommand.Crops(_start, _end, (MarbleIron.Sim.Food.Crop)_crop)
                : _zone == ZoneKind.Pasture ? ZoneCommand.Pasture(_start, _end, (MarbleIron.Sim.Food.Livestock)_herd)
                : new ZoneCommand(_start, _end, _zone, _level);
            var result = game.Simulation.Submit(command);
            Reported?.Invoke(result);
        }

        private void Draw()
        {
            bool show = _painting || _hasHover;
            if (_outline == null)
            {
                if (!show || outlineMaterial == null) return;
                _outline = new GameObject("Zone brush");
                _outline.transform.SetParent(transform, false);
                _outlineMesh = new Mesh { name = "Zone brush" };
                _outline.AddComponent<MeshFilter>().sharedMesh = _outlineMesh;
                var mr = _outline.AddComponent<MeshRenderer>();
                mr.sharedMaterial = outlineMaterial;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            _outline.SetActive(show);
            if (!show) return;
            var origin = new TileCoord(Mathf.Min(_start.X, _end.X), Mathf.Min(_start.Y, _end.Y));
            int w = Mathf.Abs(_start.X - _end.X) + 1, h = Mathf.Abs(_start.Y - _end.Y) + 1;
            var colour = _zone == ZoneKind.Farmland || _zone == ZoneKind.Pasture ? FarmZonePicker.ColorFor(_zone, Choice) : ColorFor(_zone, _level);
            OutlineMesh.Build(_outlineMesh, Map, origin, w, h, colour);
        }
    }
}
