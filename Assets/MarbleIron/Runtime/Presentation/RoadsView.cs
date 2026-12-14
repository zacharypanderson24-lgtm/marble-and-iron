using System.Collections.Generic;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Terrain;
using UnityEngine;
using UnityEngine.Rendering;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Draws the roads (1.3) as packed-earth strips lying on the ground: a square at each road tile's centre
    /// and an arm towards every neighbouring road, so straights, corners, junctions and crossings join up
    /// by themselves. Placeholder look until road art exists. Read-only: it never changes the simulation.
    /// </summary>
    public sealed class RoadsView : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;
        [Tooltip("Vertex-coloured material (the terrain material).")]
        [SerializeField] private Material material;

        /// <summary>Half the road's width, in tiles.</summary>
        public const float HalfWidth = 0.22f;
        private const float Lift = 0.07f;
        private static readonly Color32 Earth = new Color32(176, 146, 104, 255);
        private static readonly Color32 FordStones = new Color32(150, 150, 140, 255);

        private Mesh _mesh;
        private int _revision = -1;
        private MarbleIron.Sim.World _world;
        private readonly List<Vector3> _v = new List<Vector3>();
        private readonly List<Color32> _c = new List<Color32>();
        private readonly List<int> _t = new List<int>();

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
            if (material == null)
            {
                var terrain = FindAnyObjectByType<TerrainView>();
                if (terrain != null) material = terrain.Material;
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
            _v.Clear(); _c.Clear(); _t.Clear();
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                {
                    if (!roads.Has(x, y)) continue;
                    var color = map.Water(x, y) == WaterKind.Ford ? FordStones : Earth;
                    float cx = x + 0.5f, cz = y + 0.5f, w = HalfWidth;
                    Quad(map, cx - w, cz - w, cx + w, cz + w, color);
                    int mask = roads.Mask(x, y);
                    if ((mask & RoadMap.East) != 0) Quad(map, cx + w, cz - w, x + 1f, cz + w, color);
                    if ((mask & RoadMap.West) != 0) Quad(map, x, cz - w, cx - w, cz + w, color);
                    if ((mask & RoadMap.North) != 0) Quad(map, cx - w, cz + w, cx + w, y + 1f, color);
                    if ((mask & RoadMap.South) != 0) Quad(map, cx - w, y, cx + w, cz - w, color);
                }
            _mesh.Clear();
            _mesh.SetVertices(_v);
            _mesh.SetColors(_c);
            _mesh.SetTriangles(_t, 0);
            _mesh.RecalculateBounds();
        }

        /// <summary>A ground-hugging quad from (x0, z0) to (x1, z1), split in two along its length so it follows slopes.</summary>
        private void Quad(TerrainMap map, float x0, float z0, float x1, float z1, Color32 color)
        {
            float xm = (x0 + x1) * 0.5f, zm = (z0 + z1) * 0.5f;
            // 2×2 cells, so a half-tile arm bends with the ground.
            float[] xs = { x0, xm, x1 }, zs = { z0, zm, z1 };
            int i = _v.Count;
            for (int b = 0; b < 3; b++)
                for (int a = 0; a < 3; a++)
                {
                    _v.Add(new Vector3(xs[a], GroundPick.HeightAt(map, xs[a], zs[b]) + Lift, zs[b]));
                    _c.Add(color);
                }
            for (int b = 0; b < 2; b++)
                for (int a = 0; a < 2; a++)
                {
                    int k = i + b * 3 + a;
                    _t.Add(k); _t.Add(k + 3); _t.Add(k + 1);
                    _t.Add(k + 1); _t.Add(k + 3); _t.Add(k + 4);
                }
        }
    }
}
