using System.Collections.Generic;
using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Terrain;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Shows the aqueducts (D50): each aqueduct tile as the arched piece that joins its neighbours (the 16 mask
    /// models civ_1x1_Aqueduct_00–15), and water in the channel on the stretches where it flows from a working
    /// spring house. A channel cut by the besiegers or with no spring shows empty, so a dry aqueduct is plain to
    /// see. Read-only.
    /// </summary>
    public sealed class AqueductsView : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;
        [SerializeField] private BuildingCatalog catalog;
        [Tooltip("A material that draws vertex colours (the terrain material does for meshes without its splat data).")]
        [SerializeField] private Material waterMaterial;

        /// <summary>Height of the water in the channel above the pier's foot, in tile widths (the models' channel floor is 0.86).</summary>
        public const float WaterHeight = 0.92f;
        private const float WaterWidth = 0.15f;
        private static readonly Color32 Water = new Color32(72, 140, 170, 255);

        private sealed class Shown { public GameObject Go; public string Id; }

        private readonly Dictionary<int, Shown> _shown = new Dictionary<int, Shown>();
        private readonly List<int> _gone = new List<int>();
        private readonly List<int> _tiles = new List<int>();
        private World _world;
        private int _aqRevision = -1, _waterRevision = -1;
        private Mesh _waterMesh;
        private GameObject _waterGo;
        private readonly List<Vector3> _v = new List<Vector3>();
        private readonly List<Color32> _c = new List<Color32>();
        private readonly List<int> _t = new List<int>();

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
            if (catalog == null) catalog = BuildingCatalog.Load();
        }

        private void OnDestroy()
        {
            if (_waterMesh != null) Destroy(_waterMesh);
        }

        private void LateUpdate()
        {
            var world = game != null ? game.Shown : null;
            if (world != _world)
            {
                foreach (var s in _shown.Values) if (s.Go != null) Destroy(s.Go);
                _shown.Clear();
                _world = world;
                _aqRevision = _waterRevision = -1;
            }
            if (world?.Aqueducts == null || world.Water == null) { if (_waterGo != null) _waterGo.SetActive(false); return; }
            if (world.Aqueducts.Revision != _aqRevision)
            {
                Scan(world);
                Sync(world);
            }
            if (world.Aqueducts.Revision != _aqRevision || world.Water.Revision != _waterRevision) DrawWater(world);
            _aqRevision = world.Aqueducts.Revision;
            _waterRevision = world.Water.Revision;
        }

        /// <summary>The model's mask: the wall set's bits (1 = −y, 2 = −x, 4 = +y, 8 = +x), from the road-style bits of <see cref="AqueductMap.Mask"/>.</summary>
        public static int ModelMask(int roadMask) =>
            ((roadMask & RoadMap.South) != 0 ? 1 : 0) | ((roadMask & RoadMap.West) != 0 ? 2 : 0)
            | ((roadMask & RoadMap.North) != 0 ? 4 : 0) | ((roadMask & RoadMap.East) != 0 ? 8 : 0);

        public static string ModelId(AqueductMap aq, int x, int y) => $"civ_1x1_Aqueduct_{ModelMask(aq.Mask(x, y)):00}";

        private void Scan(World world)
        {
            _tiles.Clear();
            var map = world.Terrain;
            if (world.Aqueducts.Count == 0) return;
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                    if (world.Aqueducts.Has(x, y)) _tiles.Add(y * map.Width + x);
        }

        private void Sync(World world)
        {
            var map = world.Terrain;
            var alive = new HashSet<int>();
            foreach (int key in _tiles)
            {
                int x = key % map.Width, y = key / map.Width;
                alive.Add(key);
                string id = ModelId(world.Aqueducts, x, y);
                if (_shown.TryGetValue(key, out var s) && s.Id == id) continue;
                if (s != null && s.Go != null) Destroy(s.Go);
                _shown[key] = new Shown { Go = Create(map, x, y, id), Id = id };
            }
            _gone.Clear();
            foreach (var k in _shown.Keys) if (!alive.Contains(k)) _gone.Add(k);
            foreach (var k in _gone)
            {
                if (_shown[k].Go != null) Destroy(_shown[k].Go);
                _shown.Remove(k);
            }
        }

        private static int Foot(TerrainMap map, int x, int y) =>
            Mathf.Min(Mathf.Min(map.VertexHeight(x, y), map.VertexHeight(x + 1, y)), Mathf.Min(map.VertexHeight(x, y + 1), map.VertexHeight(x + 1, y + 1)));

        private GameObject Create(TerrainMap map, int x, int y, string id)
        {
            var entry = catalog != null ? catalog.Find(id) : null;
            GameObject go;
            if (entry != null && entry.prefab != null) go = Instantiate(entry.prefab, transform);
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.transform.SetParent(transform, false);
                go.transform.localScale = new Vector3(0.3f, 1f, 0.3f);
                var col = go.GetComponent<Collider>();
                if (col != null) Destroy(col);
            }
            go.name = $"{id} ({x},{y})";
            go.transform.SetPositionAndRotation(BuildingsView.Placement(1, new TileCoord(x, y), Foot(map, x, y), 0, out var r), r);
            return go;
        }

        /// <summary>A strip of water along the channel of every tile where water flows.</summary>
        private void DrawWater(World world)
        {
            if (_waterGo == null)
            {
                if (waterMaterial == null)
                {
                    var terrain = FindAnyObjectByType<TerrainView>();
                    if (terrain != null) waterMaterial = terrain.Material;
                }
                if (waterMaterial == null) return;
                _waterGo = new GameObject("Aqueduct water");
                _waterGo.transform.SetParent(transform, false);
                _waterMesh = new Mesh { name = "Aqueduct water", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                _waterGo.AddComponent<MeshFilter>().sharedMesh = _waterMesh;
                var mr = _waterGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = waterMaterial;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            _v.Clear(); _c.Clear(); _t.Clear();
            var map = world.Terrain;
            var aq = world.Aqueducts;
            foreach (int key in _tiles)
            {
                int x = key % map.Width, y = key / map.Width;
                if (!world.Water.Flowing(x, y)) continue;
                var p = BuildingsView.Placement(1, new TileCoord(x, y), Foot(map, x, y), 0, out _);
                p.y += WaterHeight;
                int m = aq.Mask(x, y);
                Quad(p, 0f, 0f, WaterWidth * 0.5f, WaterWidth * 0.5f);
                if ((m & RoadMap.East) != 0) Quad(p, WaterWidth * 0.5f, -WaterWidth * 0.5f, 0.5f, WaterWidth * 0.5f, true);
                if ((m & RoadMap.West) != 0) Quad(p, -0.5f, -WaterWidth * 0.5f, -WaterWidth * 0.5f, WaterWidth * 0.5f, true);
                if ((m & RoadMap.North) != 0) Quad(p, -WaterWidth * 0.5f, WaterWidth * 0.5f, WaterWidth * 0.5f, 0.5f, true);
                if ((m & RoadMap.South) != 0) Quad(p, -WaterWidth * 0.5f, -0.5f, WaterWidth * 0.5f, -WaterWidth * 0.5f, true);
            }
            _waterMesh.Clear();
            _waterMesh.SetVertices(_v);
            _waterMesh.SetColors(_c);
            _waterMesh.SetTriangles(_t, 0);
            _waterMesh.RecalculateBounds();
            _waterGo.SetActive(_v.Count > 0);
        }

        /// <summary>A flat quad from (x0, z0) to (x1, z1) about the tile centre <paramref name="p"/> (or centred on it when <paramref name="span"/> is false).</summary>
        private void Quad(Vector3 p, float x0, float z0, float x1, float z1, bool span = false)
        {
            if (!span) { float hx = x1, hz = z1; x0 = -hx; z0 = -hz; x1 = hx; z1 = hz; }
            int i = _v.Count;
            _v.Add(p + new Vector3(x0, 0f, z0)); _v.Add(p + new Vector3(x1, 0f, z0));
            _v.Add(p + new Vector3(x0, 0f, z1)); _v.Add(p + new Vector3(x1, 0f, z1));
            for (int k = 0; k < 4; k++) _c.Add(Water);
            _t.Add(i); _t.Add(i + 2); _t.Add(i + 1);
            _t.Add(i + 1); _t.Add(i + 2); _t.Add(i + 3);
        }
    }
}
