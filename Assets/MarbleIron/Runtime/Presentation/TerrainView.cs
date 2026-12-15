using MarbleIron.Sim;
using MarbleIron.Sim.Terrain;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Draws the world's terrain as one mesh per 16×16 chunk, and rebuilds only the chunks whose change
    /// stamp moved (levelling, felling and quarrying arrive with later work packages). Read-only: it
    /// never changes the simulation.
    /// <para>D29: a 512×512 map has 1,024 chunks, so loading builds only the chunks in view (in the first
    /// frame); after that, chunks coming into view are built first (up to <see cref="BuildsPerFrame"/> a frame)
    /// and the rest a few a frame in the background, so a phone never builds the whole map in one go.
    /// Outside play mode or without a camera (editor previews, tests) every chunk is built at once.</para>
    /// </summary>
    public sealed class TerrainView : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;
        [SerializeField] private Material material;
        [SerializeField] private Camera viewCamera;

        private TerrainMap _map;
        private MeshFilter[] _chunks;
        private int[] _stamps;
        private bool[] _built;
        private readonly Plane[] _planes = new Plane[6];

        /// <summary>Chunks coming into view built per frame after the first (the rest wait a frame).</summary>
        public const int BuildsPerFrame = 24;
        /// <summary>Chunks out of view built per frame while nothing in view is waiting.</summary>
        public const int BackgroundBuildsPerFrame = 4;
        private bool _firstFrame;

        public TerrainMap Map => _map;
        /// <summary>The vertex-colour terrain material (also used for overlays such as footprint outlines).</summary>
        public Material Material => material;
        public int ChunkCount => _chunks?.Length ?? 0;
        /// <summary>How many chunk meshes have been built so far.</summary>
        public int BuiltCount { get; private set; }

        private void Start()
        {
            // The player camera (1.2). Added here as well as by ProjectSetup, so older scenes still get it.
            if (viewCamera != null && viewCamera.GetComponent<CameraController>() == null)
                viewCamera.gameObject.AddComponent<CameraController>();
            if (game != null && game.Simulation != null)
            {
                Show(game.Simulation.World.Terrain);
                FrameStartSite();
            }
        }

        /// <summary>Builds the meshes for <paramref name="map"/>, replacing any previous map.</summary>
        public void Show(TerrainMap map)
        {
            Clear();
            _map = map;
            if (map == null) return;
            _chunks = new MeshFilter[map.ChunksX * map.ChunksY];
            _stamps = new int[_chunks.Length];
            _built = new bool[_chunks.Length];
            BuiltCount = 0;
            bool eager = viewCamera == null || !Application.isPlaying;   // editor previews and tests get every chunk at once
            for (int cy = 0; cy < map.ChunksY; cy++)
                for (int cx = 0; cx < map.ChunksX; cx++)
                {
                    var go = new GameObject($"Chunk {cx},{cy}");
                    go.transform.SetParent(transform, false);
                    var mf = go.AddComponent<MeshFilter>();
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = material;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;   // hills shade the ground
                    mr.receiveShadows = true;                                            // buildings shade it too
                    int i = cy * map.ChunksX + cx;
                    mf.sharedMesh = new Mesh { name = $"Terrain {cx},{cy}" };
                    _chunks[i] = mf;
                    if (eager) Build(cx, cy);
                }
            var controller = Controller;
            if (controller != null) controller.SetMap(map);
            _firstFrame = !eager;
        }

        private void Build(int cx, int cy)
        {
            int i = cy * _map.ChunksX + cx;
            TerrainMeshBuilder.BuildChunk(_map, cx, cy, _chunks[i].sharedMesh);
            _stamps[i] = _map.ChunkStamp(cx, cy);
            if (!_built[i]) { _built[i] = true; BuiltCount++; }
        }

        /// <summary>The space a chunk can occupy, built or not: its tiles, from the lowest to the highest ground (relief included).</summary>
        public static Bounds ChunkBounds(int cx, int cy)
        {
            float n = TerrainMap.ChunkSize;
            float lo = TerrainMap.MinHeight * TerrainMeshBuilder.LevelHeight, hi = TerrainMap.MaxHeight * TerrainMeshBuilder.LevelHeight + TerrainRelief.MaxUplift;
            return new Bounds(new Vector3(cx * n + n * 0.5f, (lo + hi) * 0.5f, cy * n + n * 0.5f), new Vector3(n, hi - lo, n));
        }

        /// <summary>
        /// Builds up to <paramref name="budget"/> unbuilt chunks that are in view (or, with <paramref name="inView"/>
        /// false, any unbuilt chunks), and returns how many it built.
        /// </summary>
        private int BuildWaiting(int budget, bool inView)
        {
            if (BuiltCount == _chunks.Length || budget <= 0) return 0;
            if (inView) GeometryUtility.CalculateFrustumPlanes(viewCamera, _planes);
            int done = 0;
            for (int cy = 0; cy < _map.ChunksY && done < budget; cy++)
                for (int cx = 0; cx < _map.ChunksX && done < budget; cx++)
                {
                    if (_built[cy * _map.ChunksX + cx]) continue;
                    if (inView && !GeometryUtility.TestPlanesAABB(_planes, ChunkBounds(cx, cy))) continue;
                    Build(cx, cy);
                    done++;
                }
            return done;
        }

        private CameraController Controller => viewCamera != null ? viewCamera.GetComponent<CameraController>() : null;

        private void LateUpdate()
        {
            // An expedition's battle is fought on another town's map (D39): show it, and the city again after.
            var shown = game != null ? game.Shown?.Terrain : null;
            if (shown != null && _map != null && shown != _map)
            {
                Show(shown);
                FrameStartSite();
            }
            if (_map == null) return;
            for (int cy = 0; cy < _map.ChunksY; cy++)
                for (int cx = 0; cx < _map.ChunksX; cx++)
                {
                    int i = cy * _map.ChunksX + cx;
                    if (!_built[i] || _map.ChunkStamp(cx, cy) == _stamps[i]) continue;
                    Build(cx, cy);
                }
            if (viewCamera == null || BuiltCount == _chunks.Length) return;
            int built = BuildWaiting(_firstFrame ? int.MaxValue : BuildsPerFrame, inView: true);
            _firstFrame = false;
            if (built == 0) BuildWaiting(BackgroundBuildsPerFrame, inView: false);
        }

        public void FrameStartSite()
        {
            if (_map == null || viewCamera == null) return;
            var s = _map.StartSite;
            Frame(TerrainMeshBuilder.TileCentre(_map, s.X, s.Y), 18f);
        }

        public void FrameWholeMap()
        {
            if (_map == null || viewCamera == null) return;
            var centre = TerrainMeshBuilder.TileCentre(_map, _map.Width / 2, _map.Height / 2);
            Frame(centre, IsoCamera.FitMapSize(_map.Width, viewCamera.aspect));
        }

        private void Frame(Vector3 target, float size)
        {
            var controller = Controller;
            if (controller != null) controller.JumpTo(target, size);   // keeps the player's current heading
            else IsoCamera.Frame(viewCamera, target, size);           // editor previews: no controller
        }

        public void Clear()
        {
            if (_chunks != null)
                foreach (var mf in _chunks)
                    if (mf != null)
                    {
                        if (Application.isPlaying) { Destroy(mf.sharedMesh); Destroy(mf.gameObject); }
                        else { DestroyImmediate(mf.sharedMesh); DestroyImmediate(mf.gameObject); }
                    }
            _chunks = null; _stamps = null; _built = null; _map = null; BuiltCount = 0;
        }

        private void OnDestroy() => Clear();

        /// <summary>For editor tools and tests that build a view without a scene.</summary>
        public void Configure(Material mat, Camera cam) { material = mat; viewCamera = cam; }
    }
}
