using System.Collections.Generic;
using MarbleIron.Core;
using MarbleIron.Sim.Terrain;
using UnityEngine;
using UnityEngine.Rendering;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Craggy limestone outcrops on mountain tiles, so mountains read as mountains. The crags are a handful of
    /// low-poly models made here in code (clusters of faceted rock shards) and drawn with the building material and
    /// atlas (D21), textured with the atlas's pale rough stone, so they match the building art. Placement, size and
    /// turn come from a stable hash of the tile, like the trees. GPU-instanced per 16×16 chunk, culled per chunk,
    /// rebuilt when a chunk's stamp moves or the world is replaced. Read-only: it never changes the simulation.
    /// Added at scene load next to the TerrainView if the scene doesn't have one.
    /// </summary>
    public sealed class MountainsView : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;
        [SerializeField] private BuildingCatalog catalog;
        [SerializeField] private Camera viewCamera;
        [Tooltip("Above this orthographic size no crags are drawn.")]
        [SerializeField] private float hideAboveSize = 1000f;

        public const int Variants = 8;
        public const int MaxPerTile = 1;
        /// <summary>The atlas slot of the pale rough stone (x, y, width, height; 0-1, origin bottom left).</summary>
        public static readonly Vector4 StoneSlot = new Vector4(472f / 1024f, 1f - (408f + 48f) / 1024f, 48f / 1024f, 48f / 1024f);
        /// <summary>Texture repeats per world unit, as the building models (about 120 texels per unit).</summary>
        public const float UvScale = 2.5f;

        private sealed class Chunk
        {
            public int Stamp = int.MinValue;
            public Bounds Bounds;
            public List<Matrix4x4>[] PerVariant;
        }

        private static Mesh[] _meshes;
        private TerrainMap _map;
        private Chunk[] _chunks;
        private Material _material;
        private readonly Plane[] _planes = new Plane[6];

        public int InstanceCount
        {
            get
            {
                int n = 0;
                if (_chunks != null)
                    foreach (var c in _chunks)
                        if (c?.PerVariant != null) foreach (var l in c.PerVariant) n += l.Count;
                return n;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AddToScene()
        {
            if (FindAnyObjectByType<MountainsView>() != null || FindAnyObjectByType<TerrainView>() == null) return;
            new GameObject("Mountains").AddComponent<MountainsView>();
        }

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
            if (catalog == null) catalog = BuildingCatalog.Load();
            if (viewCamera == null) viewCamera = Camera.main;
            if (catalog != null && catalog.Material != null)
                _material = new Material(catalog.Material) { name = "Crags (instanced)", enableInstancing = true };
        }

        private void OnDestroy()
        {
            if (_material != null) Destroy(_material);
        }

        /// <summary>Starts drawing the crags of <paramref name="map"/>.</summary>
        public void Show(TerrainMap map)
        {
            _map = map;
            _chunks = map != null ? new Chunk[map.ChunksX * map.ChunksY] : null;
        }

        private void LateUpdate()
        {
            var current = game != null ? game.Simulation?.World.Terrain : null;
            if (current != null && current != _map) Show(current);   // first frame, and after a new world
            if (_map == null || _material == null || viewCamera == null) return;
            if (viewCamera.orthographicSize > hideAboveSize) return;
            var meshes = Meshes();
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
                        // D29: a chunk's crags are laid out only once it comes into view.
                        var space = TerrainView.ChunkBounds(cx, cy);
                        space.Expand(new Vector3(2f, 8f, 2f));
                        if (!GeometryUtility.TestPlanesAABB(_planes, space)) continue;
                        Build(chunk, cx, cy);
                        chunk.Stamp = stamp;
                    }
                    if (!GeometryUtility.TestPlanesAABB(_planes, chunk.Bounds)) continue;
                    rp.worldBounds = chunk.Bounds;
                    for (int v = 0; v < Variants; v++)
                        if (chunk.PerVariant[v].Count > 0)
                            Graphics.RenderMeshInstanced(rp, meshes[v], 0, chunk.PerVariant[v]);
                }
        }

        private void Build(Chunk chunk, int cx, int cy)
        {
            int n = TerrainMap.ChunkSize;
            if (chunk.PerVariant == null)
            {
                chunk.PerVariant = new List<Matrix4x4>[Variants];
                for (int v = 0; v < Variants; v++) chunk.PerVariant[v] = new List<Matrix4x4>();
            }
            foreach (var l in chunk.PerVariant) l.Clear();
            float lo = float.MaxValue, hi = float.MinValue;
            var buildings = game != null ? game.Simulation?.World.Buildings : null;
            for (int y = cy * n; y < (cy + 1) * n; y++)
                for (int x = cx * n; x < (cx + 1) * n; x++)
                {
                    if (buildings != null && buildings.At(x, y) != null) continue;
                    int count = CragCount(_map, x, y);
                    for (int k = 0; k < count; k++)
                    {
                        var m = CragMatrix(_map, x, y, k, out int variant);
                        chunk.PerVariant[variant].Add(m);
                        lo = Mathf.Min(lo, m.m13); hi = Mathf.Max(hi, m.m13);
                    }
                }
            if (lo > hi) { lo = 0f; hi = 0f; }
            chunk.Bounds = new Bounds(
                new Vector3(cx * n + n * 0.5f, (lo + hi) * 0.5f + 1f, cy * n + n * 0.5f),
                new Vector3(n + 2f, hi - lo + 5f, n + 2f));
        }

        // ---- Placement ---------------------------------------------------------------------------------------

        /// <summary>How many crags stand on tile (x, y): often one inside a mountain, now and then one on its edge.</summary>
        public static int CragCount(TerrainMap map, int x, int y)
        {
            if (!map.IsMountain(x, y)) return 0;
            bool interior = Mountain(map, x - 1, y) && Mountain(map, x + 1, y) && Mountain(map, x, y - 1) && Mountain(map, x, y + 1);
            ulong h = StableHash.Combine(StableHash.Combine((ulong)x, (ulong)y), 0xC4A6UL);
            if (interior) return (h >> 1) % 5 < 2 ? 1 : 0;
            return (h >> 1) % 6 == 0 ? 1 : 0;
        }

        private static bool Mountain(TerrainMap map, int x, int y) => map.InBounds(x, y) && map.IsMountain(x, y);

        /// <summary>Where crag <paramref name="k"/> of tile (x, y) stands, and which model it uses. Higher ground gets bigger crags.</summary>
        public static Matrix4x4 CragMatrix(TerrainMap map, int x, int y, int k, out int variant)
        {
            ulong h = StableHash.Combine(StableHash.Combine((ulong)x, (ulong)y), 0xC4A6UL + (ulong)k + 1);
            variant = (int)((h >> 3) % Variants);
            float jx = ((h >> 12) & 0xFF) / 255f - 0.5f, jz = ((h >> 20) & 0xFF) / 255f - 0.5f;
            float px = x + 0.5f + (k == 0 ? 0.3f * jx : 0.5f * Mathf.Sign(jx) * 0.6f);
            float pz = y + 0.5f + (k == 0 ? 0.3f * jz : 0.5f * Mathf.Sign(jz) * 0.6f);
            float py = GroundPick.HeightAt(map, px, pz);
            float yaw = ((h >> 28) & 0x3FF) / 1023f * 360f;
            float high = Mathf.Clamp01((map.Level4(x, y) - TerrainMap.MountainLevel * 4) / 12f);
            float scale = 0.9f + 0.5f * high + ((h >> 40) & 0xFF) / 255f * 0.3f;
            return Matrix4x4.TRS(new Vector3(px, py, pz), Quaternion.Euler(0f, yaw, 0f), Vector3.one * scale);
        }

        // ---- Models ------------------------------------------------------------------------------------------

        /// <summary>The crag models, made once.</summary>
        public static Mesh[] Meshes()
        {
            if (_meshes != null && _meshes[0] != null) return _meshes;
            _meshes = new Mesh[Variants];
            for (int v = 0; v < Variants; v++) _meshes[v] = BuildCrag(v);
            return _meshes;
        }

        private struct HashRandom
        {
            private ulong _state;
            public HashRandom(ulong seed) { _state = seed; }
            public float Value() { _state = StableHash.Mix(_state); return (_state >> 40) / (float)(1UL << 24); }
            public float Range(float a, float b) => a + (b - a) * Value();
            public int Next(int n) => (int)(Value() * n) % n;
        }

        /// <summary>
        /// One crag: a tall main shard and two to four lower ones around it. Each shard is a rough prism that narrows
        /// and leans as it rises, faceted (flat-shaded) like the building models. Origin at the ground, y up, within
        /// about half a tile of the centre; the base reaches below ground so it sits on slopes.
        /// </summary>
        public static Mesh BuildCrag(int variant)
        {
            var rng = new HashRandom(StableHash.Combine(0x5EEDC4A6UL, (ulong)variant));
            var pos = new List<Vector3>(); var nrm = new List<Vector3>(); var uv = new List<Vector2>();
            var col = new List<Color32>(); var tris = new List<int>();
            int shards = 3 + rng.Next(2);
            for (int s = 0; s < shards; s++)
            {
                float ang = rng.Range(0f, Mathf.PI * 2f);
                float dist = s == 0 ? rng.Range(0f, 0.05f) : rng.Range(0.22f, 0.40f);
                var c = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * dist;
                float height = s == 0 ? rng.Range(0.70f, 1.05f) : rng.Range(0.25f, 0.60f);
                float radius = s == 0 ? rng.Range(0.36f, 0.46f) : rng.Range(0.18f, 0.28f);
                float leanAng = rng.Range(0f, Mathf.PI * 2f);
                var lean = new Vector2(Mathf.Cos(leanAng), Mathf.Sin(leanAng)) * rng.Range(0f, 0.10f);
                if (s > 0) lean += c.normalized * 0.06f;   // outer shards lean away from the main one
                int sides = 5 + rng.Next(3);
                float[] fr = { 1f, rng.Range(0.78f, 0.92f), rng.Range(0.40f, 0.62f) };
                float[] fh = { -0.25f, rng.Range(0.40f, 0.60f) * height, height };
                var rings = new Vector3[3, sides];
                for (int i = 0; i < sides; i++)
                {
                    float a = (i + rng.Range(-0.25f, 0.25f)) / sides * Mathf.PI * 2f;
                    float r = radius * rng.Range(0.72f, 1.15f);
                    for (int ring = 0; ring < 3; ring++)
                    {
                        float t = ring == 0 ? 0f : fh[ring] / height;
                        float y = fh[ring] + (ring == 0 ? 0f : rng.Range(-0.08f, 0.08f) * height);
                        var p = c + lean * t * height + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r * fr[ring];
                        rings[ring, i] = new Vector3(p.x, y, p.y);
                    }
                }
                byte tone = (byte)(206 + rng.Next(30));
                var tint = new Color32(tone, (byte)(tone - 6), (byte)(tone - 18), 255);
                for (int ring = 0; ring < 2; ring++)
                    for (int i = 0; i < sides; i++)
                    {
                        int j = (i + 1) % sides;
                        AddTri(rings[ring, i], rings[ring, j], rings[ring + 1, j], c, tint, pos, nrm, uv, col, tris);
                        AddTri(rings[ring, i], rings[ring + 1, j], rings[ring + 1, i], c, tint, pos, nrm, uv, col, tris);
                    }
                // top: a low peak over the top ring
                var peak = Vector3.zero;
                for (int i = 0; i < sides; i++) peak += rings[2, i];
                peak /= sides; peak.y += height * rng.Range(0.02f, 0.08f);
                for (int i = 0; i < sides; i++)
                    AddTri(rings[2, i], rings[2, (i + 1) % sides], peak, c, tint, pos, nrm, uv, col, tris);
            }
            var mesh = new Mesh { name = $"Crag {variant}" };
            mesh.SetVertices(pos);
            mesh.SetNormals(nrm);
            mesh.SetUVs(0, uv);
            var slots = new List<Vector4>(pos.Count);
            for (int i = 0; i < pos.Count; i++) slots.Add(StoneSlot);
            mesh.SetUVs(1, slots);
            mesh.SetColors(col);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>A flat-shaded triangle; UVs follow the building models' rule (drop the normal's main axis).</summary>
        private static void AddTri(Vector3 a, Vector3 b, Vector3 c, Vector2 centre, Color32 tint, List<Vector3> pos, List<Vector3> nrm,
                                   List<Vector2> uv, List<Color32> col, List<int> tris)
        {
            var n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-10f) return;
            n.Normalize();
            var outward = (a + b + c) / 3f - new Vector3(centre.x, 0f, centre.y);
            outward.y = Mathf.Max(0f, outward.y) * 0.5f;   // faces point away from the shard's axis, and up
            if (Vector3.Dot(n, outward) < 0f) n = -n;
            float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
            // A little shade on faces that point down the slope away from the sun, as in the source art.
            float shade = 0.92f + 0.08f * Mathf.Clamp01(n.y);
            var t = new Color32((byte)(tint.r * shade), (byte)(tint.g * shade), (byte)(tint.b * shade), 255);
            foreach (var p in new[] { a, b, c })
            {
                pos.Add(p); nrm.Add(n); col.Add(t);
                uv.Add(ax >= ay && ax >= az ? new Vector2(p.z, p.y) * UvScale
                     : ay >= az ? new Vector2(p.x, p.z) * UvScale
                     : new Vector2(p.x, p.y) * UvScale);
                tris.Add(pos.Count - 1);
            }
        }

        /// <summary>For editor tools and tests that build a view without a scene.</summary>
        public void Configure(BuildingCatalog cat, Camera cam) { catalog = cat; viewCamera = cam; }
    }
}
