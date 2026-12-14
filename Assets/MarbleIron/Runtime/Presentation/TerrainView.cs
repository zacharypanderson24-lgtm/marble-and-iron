using MarbleIron.Sim;
using MarbleIron.Sim.Terrain;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Draws the world's terrain as one mesh per 16×16 chunk, and rebuilds only the chunks whose change
    /// stamp moved (levelling, felling and quarrying arrive with later work packages). Read-only: it
    /// never changes the simulation.
    /// </summary>
    public sealed class TerrainView : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;
        [SerializeField] private Material material;
        [SerializeField] private Camera viewCamera;

        private TerrainMap _map;
        private MeshFilter[] _chunks;
        private int[] _stamps;

        public TerrainMap Map => _map;
        /// <summary>The vertex-colour terrain material (also used for overlays such as footprint outlines).</summary>
        public Material Material => material;
        public int ChunkCount => _chunks?.Length ?? 0;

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
                    mf.sharedMesh = TerrainMeshBuilder.BuildChunk(map, cx, cy);
                    _chunks[i] = mf;
                    _stamps[i] = map.ChunkStamp(cx, cy);
                }
            var controller = Controller;
            if (controller != null) controller.SetMap(map);
        }

        private CameraController Controller => viewCamera != null ? viewCamera.GetComponent<CameraController>() : null;

        private void LateUpdate()
        {
            if (_map == null) return;
            for (int cy = 0; cy < _map.ChunksY; cy++)
                for (int cx = 0; cx < _map.ChunksX; cx++)
                {
                    int i = cy * _map.ChunksX + cx, stamp = _map.ChunkStamp(cx, cy);
                    if (stamp == _stamps[i]) continue;
                    TerrainMeshBuilder.BuildChunk(_map, cx, cy, _chunks[i].sharedMesh);
                    _stamps[i] = stamp;
                }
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
            _chunks = null; _stamps = null; _map = null;
        }

        private void OnDestroy() => Clear();

        /// <summary>For editor tools and tests that build a view without a scene.</summary>
        public void Configure(Material mat, Camera cam) { material = mat; viewCamera = cam; }
    }
}
