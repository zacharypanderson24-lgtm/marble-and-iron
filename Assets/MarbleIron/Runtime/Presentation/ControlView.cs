using System.Collections.Generic;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Terrain;
using UnityEngine;
using UnityEngine.Rendering;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Shows the ground a besieging army holds (D44): a dark red diamond on every tile they hold, and along the
    /// front a bright red band on their side with a gold band on yours, so it is plain where your control ends.
    /// Drawn only for your own town while a siege is on. Rebuilt when the held ground changes.
    /// Read-only: it never changes the simulation.
    /// </summary>
    public sealed class ControlView : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;
        [Tooltip("Vertex-coloured material (the terrain material).")]
        [SerializeField] private Material material;

        private const float Lift = 0.1f, Diamond = 0.3f, Band = 0.16f;
        private static readonly Color32 Held = new Color32(120, 24, 20, 255);
        private static readonly Color32 TheirFront = new Color32(214, 40, 32, 255);
        private static readonly Color32 YourFront = new Color32(236, 196, 72, 255);

        private Mesh _mesh;
        private MeshRenderer _renderer;
        private int _revision = -1;
        private ControlMap _control;
        private readonly List<Vector3> _v = new List<Vector3>();
        private readonly List<Color32> _c = new List<Color32>();
        private readonly List<int> _t = new List<int>();

        /// <summary>Tiles drawn as held by the enemy, for tests and the dev overlay.</summary>
        public int MarkedTiles { get; private set; }

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
            if (material == null)
            {
                var terrain = FindAnyObjectByType<TerrainView>();
                if (terrain != null) material = terrain.Material;
            }
            _mesh = new Mesh { name = "Control", indexFormat = IndexFormat.UInt32 };
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = gameObject.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = material;
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.enabled = false;
        }

        private void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
        }

        private void LateUpdate()
        {
            var home = game != null && game.Simulation != null ? game.Simulation.World : null;
            // Only over your own town: the battle site and visited towns are other maps.
            var control = home != null && game.Shown == home ? home.Control : null;
            bool show = control != null && control.EnemyCount > 0;
            _renderer.enabled = show;
            if (!show) return;
            if (control == _control && control.Revision == _revision) return;
            _control = control;
            _revision = control.Revision;
            Rebuild(home.Terrain, control);
        }

        private void Rebuild(TerrainMap map, ControlMap control)
        {
            _v.Clear(); _c.Clear(); _t.Clear();
            int marked = 0;
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                {
                    if (!control.EnemyHeld(x, y)) continue;
                    marked++;
                    float cx = x + 0.5f, cz = y + 0.5f;
                    Quad(map, new Vector2(cx, cz - Diamond), new Vector2(cx + Diamond, cz), new Vector2(cx - Diamond, cz), new Vector2(cx, cz + Diamond), Held);
                    // The front: each side of this tile that faces ground still yours.
                    if (Yours(map, control, x, y - 1)) Edge(map, x, y, x + 1, y, 0, 1);
                    if (Yours(map, control, x, y + 1)) Edge(map, x, y + 1, x + 1, y + 1, 0, -1);
                    if (Yours(map, control, x - 1, y)) Edge(map, x, y, x, y + 1, 1, 0);
                    if (Yours(map, control, x + 1, y)) Edge(map, x + 1, y, x + 1, y + 1, -1, 0);
                }
            MarkedTiles = marked;
            _mesh.Clear();
            _mesh.SetVertices(_v);
            _mesh.SetColors(_c);
            _mesh.SetTriangles(_t, 0);
            _mesh.RecalculateBounds();
        }

        private static bool Yours(TerrainMap map, ControlMap control, int x, int y) =>
            x >= 0 && y >= 0 && x < map.Width && y < map.Height && !control.EnemyHeld(x, y);

        /// <summary>A red band inside the held tile and a gold band just across the line, along one tile edge.</summary>
        private void Edge(TerrainMap map, float x0, float z0, float x1, float z1, float inX, float inZ)
        {
            var a = new Vector2(x0, z0);
            var b = new Vector2(x1, z1);
            var inward = new Vector2(inX, inZ) * Band;
            Quad(map, a, b, a + inward, b + inward, TheirFront);
            Quad(map, a - inward, b - inward, a, b, YourFront);
        }

        private void Quad(TerrainMap map, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 color)
        {
            int i = _v.Count;
            _v.Add(P(map, a)); _v.Add(P(map, b)); _v.Add(P(map, c)); _v.Add(P(map, d));
            _c.Add(color); _c.Add(color); _c.Add(color); _c.Add(color);
            // Both windings, so the band shows whichever way round its corners came.
            _t.Add(i); _t.Add(i + 2); _t.Add(i + 1);
            _t.Add(i + 1); _t.Add(i + 2); _t.Add(i + 3);
            _t.Add(i); _t.Add(i + 1); _t.Add(i + 2);
            _t.Add(i + 1); _t.Add(i + 3); _t.Add(i + 2);
        }

        private static Vector3 P(TerrainMap map, Vector2 p) => new Vector3(p.x, GroundPick.HeightAt(map, p.x, p.y) + Lift, p.y);
    }
}
