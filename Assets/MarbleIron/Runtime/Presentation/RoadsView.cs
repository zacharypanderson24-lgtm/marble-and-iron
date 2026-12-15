using System.Collections.Generic;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Terrain;
using UnityEngine;
using UnityEngine.Rendering;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Draws the roads (1.3, D24) with the MarbleIron/Road shader: one quad per road tile lying on the ground (the
    /// same corners and diagonal as the terrain mesh, so it never sinks into or floats over a slope), carrying the
    /// tile's neighbour mask and whether it is a ford. The shader draws the packed-earth road itself, with curved
    /// corners, rounded junctions, ruts and a ragged verge, so the pieces join up by themselves. Read-only: it never
    /// changes the simulation.
    /// </summary>
    public sealed class RoadsView : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;
        [Tooltip("Road material (MarbleIron/Road shader, Art/Materials/Roads.mat).")]
        [SerializeField] private Material material;

        public const string ShaderName = "MarbleIron/Road";
        /// <summary>Above the ground, in world units; the shader's depth offset does the rest.</summary>
        private const float Lift = 0.02f;

        private Mesh _mesh;
        private int _revision = -1;
        private MarbleIron.Sim.World _world;
        private readonly List<Vector3> _v = new List<Vector3>();
        private readonly List<Color32> _c = new List<Color32>();
        private readonly List<Vector2> _local = new List<Vector2>();
        private readonly List<Vector2> _road = new List<Vector2>();
        private readonly List<int> _t = new List<int>();
        private readonly float[] _h = new float[4];

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
            if (material == null)
            {
                var shader = Shader.Find(ShaderName);
                if (shader != null) material = new Material(shader) { name = "Roads (no textures)" };
                Debug.LogWarning("RoadsView has no road material; assign Art/Materials/Roads.mat.");
            }
            _mesh = new Mesh { name = "Roads", indexFormat = IndexFormat.UInt32 };
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var mr = gameObject.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;
        }

        private void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
        }

        private void LateUpdate()
        {
            var world = game != null && game.Simulation != null ? game.Simulation.World : null;
            if (world?.Roads == null) return;
            if (world != _world) { _world = world; _revision = -1; }
            if (world.Roads.Revision == _revision) return;
            _revision = world.Roads.Revision;
            Rebuild(world.Terrain, world.Roads);
        }

        private void Rebuild(TerrainMap map, RoadMap roads)
        {
            _v.Clear(); _c.Clear(); _local.Clear(); _road.Clear(); _t.Clear();
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                {
                    if (!roads.Has(x, y)) continue;
                    var road = new Vector2(roads.Mask(x, y), map.Water(x, y) == WaterKind.Ford ? 1f : 0f);
                    int i = _v.Count;
                    for (int k = 0; k < 4; k++)
                    {
                        int a = x + (k & 1), b = y + (k >> 1);
                        _h[k] = GroundPick.HeightAt(map, a, b);
                        _v.Add(new Vector3(a, _h[k] + Lift, b));
                        _c.Add(TerrainMeshBuilder.CornerShade(map, a, b));
                        _local.Add(new Vector2(k & 1, k >> 1));
                        _road.Add(road);
                    }
                    // The terrain's diagonal (TerrainMeshBuilder), so the quad lies exactly on the drawn ground.
                    if (Mathf.Abs(_h[0] - _h[3]) <= Mathf.Abs(_h[1] - _h[2]))
                    { _t.Add(i); _t.Add(i + 3); _t.Add(i + 1); _t.Add(i); _t.Add(i + 2); _t.Add(i + 3); }
                    else
                    { _t.Add(i); _t.Add(i + 2); _t.Add(i + 1); _t.Add(i + 1); _t.Add(i + 2); _t.Add(i + 3); }
                }
            _mesh.Clear();
            _mesh.SetVertices(_v);
            _mesh.SetColors(_c);
            _mesh.SetUVs(0, _local);
            _mesh.SetUVs(1, _road);
            _mesh.SetTriangles(_t, 0);
            _mesh.RecalculateBounds();
        }
    }
}
