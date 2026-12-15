using System.Collections.Generic;
using MarbleIron.Core;
using MarbleIron.Sim.Terrain;
using UnityEngine;
using UnityEngine.Rendering;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Draws the map's forest with the imported tree models: up to <see cref="TerrainMap.MaxTrees"/> trees per
    /// tile, one per quarter of the tile, from the tile's tree count. GPU-instanced per 16×16 chunk, culled per
    /// chunk, rebuilt when a chunk's stamp moves (a building clears its trees). Species, spot, turn and size
    /// come from a stable hash of the tile, so the forest looks the same every run.
    /// Read-only: it never changes the simulation.
    /// </summary>
    public sealed class TreesView : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;
        [SerializeField] private BuildingCatalog catalog;
        [SerializeField] private Camera viewCamera;
        [Tooltip("Above this orthographic size the simpler LOD1 models are drawn.")]
        [SerializeField] private float lod1AboveSize = 14f;
        [Tooltip("Above this orthographic size no trees are drawn; the terrain tints forest tiles instead. PROVISIONAL until the phone benchmark.")]
        [SerializeField] private float hideAboveSize = 40f;

        private sealed class Species { public Mesh Lod0, Lod1; }

        private sealed class Chunk
        {
            public int Stamp = int.MinValue;
            public Bounds Bounds;
            public List<Matrix4x4>[] PerSpecies;
        }

        private readonly List<Species> _species = new List<Species>();
        private TerrainMap _map;
        private Chunk[] _chunks;
        private Material _material;
        private readonly Plane[] _planes = new Plane[6];

        public int SpeciesCount => _species.Count;
        public int TreeCount
        {
            get
            {
                int n = 0;
                if (_chunks != null)
                    foreach (var c in _chunks)
                        if (c?.PerSpecies != null) foreach (var l in c.PerSpecies) n += l.Count;
                return n;
            }
        }

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
            if (catalog == null) catalog = BuildingCatalog.Load();
            if (viewCamera == null) viewCamera = Camera.main;
        }

        private void Start()
        {
            if (game != null && game.Simulation != null) Show(game.Simulation.World.Terrain);
        }

        /// <summary>Starts drawing the trees of <paramref name="map"/>.</summary>
        public void Show(TerrainMap map)
        {
            _map = map;
            _chunks = map != null ? new Chunk[map.ChunksX * map.ChunksY] : null;
            LoadSpecies();
        }

        private void LoadSpecies()
        {
            _species.Clear();
            if (catalog == null) return;
            foreach (var e in catalog.Entries)
            {
                if (!IsTreeSpecies(e)) continue;
                var lod0 = e.Mesh;
                if (lod0 == null) continue;
                var lod1Entry = catalog.Find(e.id.Substring(0, e.id.Length - 5) + "_LOD1");
                var lod1 = lod1Entry != null ? lod1Entry.Mesh : null;
                _species.Add(new Species { Lod0 = lod0, Lod1 = lod1 != null ? lod1 : lod0 });
            }
            if (catalog.Material != null && _material == null)
            {
                _material = new Material(catalog.Material) { name = "Trees (instanced)", enableInstancing = true };
            }
        }

        /// <summary>A standing tree's LOD0 model (not a stump, branch or shrub): one forest species.</summary>
        public static bool IsTreeSpecies(BuildingCatalog.Entry e) =>
            e != null && e.category == BuildingCatalog.Vegetation && e.id.EndsWith("_LOD0")
            && !e.id.Contains("Stump") && !e.id.Contains("FallenBranch") && !e.id.Contains("Shrub");

        private static readonly int ForestTintId = Shader.PropertyToID("_MI_ForestTint");

        private void OnDisable() => Shader.SetGlobalFloat(ForestTintId, 0f);

        private void OnDestroy()
        {
            if (_material != null) Destroy(_material);
        }

        private void LateUpdate()
        {
            var current = game != null ? game.Shown?.Terrain : null;
            if (current != null && _map != null && current != _map) Show(current);   // an expedition's battlefield, and back (D39)
            if (_map == null || _species.Count == 0 || _material == null || viewCamera == null) return;
            float size = viewCamera.orthographicSize;
            // The terrain tints forest tiles only while the trees themselves are hidden.
            Shader.SetGlobalFloat(ForestTintId, size > hideAboveSize ? 1f : 0f);
            if (size > hideAboveSize) return;
            bool lod1 = size > lod1AboveSize;
            GeometryUtility.CalculateFrustumPlanes(viewCamera, _planes);
            var rp = new RenderParams(_material)
            {
                shadowCastingMode = ShadowCastingMode.On,
                receiveShadows = true,
                layer = gameObject.layer,
            };
            for (int cy = 0; cy < _map.ChunksY; cy++)
                for (int cx = 0; cx < _map.ChunksX; cx++)
                {
                    int i = cy * _map.ChunksX + cx;
                    var chunk = _chunks[i] ??= new Chunk();
                    int stamp = _map.ChunkStamp(cx, cy);
                    if (chunk.Stamp != stamp)
                    {
                        // D29: a chunk's trees are laid out only once it comes into view.
                        var space = TerrainView.ChunkBounds(cx, cy);
                        space.Expand(new Vector3(2f, 8f, 2f));
                        if (!GeometryUtility.TestPlanesAABB(_planes, space)) continue;
                        Build(chunk, cx, cy);
                        chunk.Stamp = stamp;
                    }
                    if (!GeometryUtility.TestPlanesAABB(_planes, chunk.Bounds)) continue;
                    rp.worldBounds = chunk.Bounds;
                    for (int s = 0; s < _species.Count; s++)
                    {
                        var list = chunk.PerSpecies[s];
                        if (list.Count == 0) continue;
                        Graphics.RenderMeshInstanced(rp, lod1 ? _species[s].Lod1 : _species[s].Lod0, 0, list);
                    }
                }
        }

        private void Build(Chunk chunk, int cx, int cy)
        {
            int n = TerrainMap.ChunkSize;
            if (chunk.PerSpecies == null || chunk.PerSpecies.Length != _species.Count)
            {
                chunk.PerSpecies = new List<Matrix4x4>[_species.Count];
                for (int s = 0; s < _species.Count; s++) chunk.PerSpecies[s] = new List<Matrix4x4>();
            }
            foreach (var l in chunk.PerSpecies) l.Clear();
            float lo = float.MaxValue, hi = float.MinValue;
            var buildings = game != null ? game.Shown?.Buildings : null;
            for (int y = cy * n; y < (cy + 1) * n; y++)
                for (int x = cx * n; x < (cx + 1) * n; x++)
                {
                    int count = _map.Trees(x, y);
                    if (count == 0 || (buildings != null && buildings.At(x, y) != null)) continue;
                    for (int k = 0; k < count; k++)
                    {
                        var m = TreeMatrix(_map, x, y, k, _species.Count, out int s);
                        chunk.PerSpecies[s].Add(m);
                        float py = m.m13;
                        lo = Mathf.Min(lo, py); hi = Mathf.Max(hi, py);
                    }
                }
            if (lo > hi) { lo = 0f; hi = 0f; }
            chunk.Bounds = new Bounds(
                new Vector3(cx * n + n * 0.5f, (lo + hi) * 0.5f + 1f, cy * n + n * 0.5f),
                new Vector3(n + 2f, hi - lo + 4f, n + 2f));
        }

        /// <summary>
        /// Where tree <paramref name="k"/> of tile (x, y) stands, and its species: one per quarter of the tile,
        /// jittered, turned and sized from a stable hash. Shared with editor previews.
        /// </summary>
        public static Matrix4x4 TreeMatrix(TerrainMap map, int x, int y, int k, int speciesCount, out int species)
        {
            ulong tileHash = StableHash.Combine((ulong)x, (ulong)y);
            // A tile's trees are mostly one species, so stands read as groves.
            int tileSpecies = (int)(tileHash % (ulong)speciesCount);
            ulong h = StableHash.Combine(tileHash, (ulong)k + 1);
            species = (h & 0xF) < 3 ? (int)((h >> 4) % (ulong)speciesCount) : tileSpecies;
            float jx = ((h >> 12) & 0xFF) / 255f - 0.5f, jz = ((h >> 20) & 0xFF) / 255f - 0.5f;
            float px = x + 0.25f + 0.5f * (k & 1) + jx * 0.22f;
            float pz = y + 0.25f + 0.5f * (k >> 1) + jz * 0.22f;
            float py = GroundPick.HeightAt(map, px, pz);
            float yaw = ((h >> 28) & 0x3FF) / 1023f * 360f;
            float scale = 0.8f + ((h >> 40) & 0xFF) / 255f * 0.35f;
            return Matrix4x4.TRS(new Vector3(px, py, pz), Quaternion.Euler(0f, yaw, 0f), Vector3.one * scale);
        }

        /// <summary>For editor tools and tests that build a view without a scene.</summary>
        public void Configure(BuildingCatalog cat, Camera cam) { catalog = cat; viewCamera = cam; }
    }
}
