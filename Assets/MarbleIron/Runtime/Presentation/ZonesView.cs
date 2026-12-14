using System.Collections.Generic;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Terrain;
using UnityEngine;
using UnityEngine.Rendering;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Marks zoned land that has no building yet: a coloured square inset in each tile, green for houses
    /// (low density), orange for apartments (dense), darker for higher levels.
    /// Zoned tiles nothing can grow on yet (housing away from a road; farmland or quarry ground no working
    /// farmhouse or quarry reaches) are drawn smaller. Farmland is wheat-coloured, quarry ground grey. Rebuilt when the zones or the buildings change.
    /// Read-only: it never changes the simulation.
    /// </summary>
    public sealed class ZonesView : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;
        [Tooltip("Vertex-coloured material (the terrain material).")]
        [SerializeField] private Material material;

        private const float Inset = 0.18f, Lift = 0.06f;

        private Mesh _mesh;
        private int _zoneRevision = -1, _buildingRevision = -1, _roadRevision = -1;
        private MarbleIron.Sim.World _world;
        private readonly List<Vector3> _v = new List<Vector3>();
        private readonly List<Color32> _c = new List<Color32>();
        private readonly List<int> _t = new List<int>();

        public int MarkedTiles { get; private set; }

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
            if (material == null)
            {
                var terrain = FindAnyObjectByType<TerrainView>();
                if (terrain != null) material = terrain.Material;
            }
            _mesh = new Mesh { name = "Zones", indexFormat = IndexFormat.UInt32 };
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
            if (world?.Zones == null) return;
            if (world != _world) { _world = world; _zoneRevision = _buildingRevision = _roadRevision = -1; }
            if (world.Zones.Revision == _zoneRevision && world.Buildings.Revision == _buildingRevision && world.Roads.Revision == _roadRevision) return;
            _zoneRevision = world.Zones.Revision;
            _buildingRevision = world.Buildings.Revision;
            _roadRevision = world.Roads.Revision;
            Rebuild(world.Terrain, world.Zones, world.Buildings, world.Housing, world.Farmland, world.Roads);
        }

        private void Rebuild(TerrainMap map, ZoneMap zones, BuildingRegistry buildings, Housing housing, Farmland farmland, RoadMap roads)
        {
            bool roadsHere(int x, int y) => roads.Has(x, y);
            _v.Clear(); _c.Clear(); _t.Clear();
            int n = TerrainMap.ChunkSize;
            for (int cy = 0; cy < map.ChunksY; cy++)
                for (int cx = 0; cx < map.ChunksX; cx++)
                {
                    if (zones.ZonedInChunk(cx, cy) == 0) continue;   // D29: skip the unzoned bulk of a 512×512 map
                    for (int y = cy * n; y < (cy + 1) * n; y++)
                        for (int x = cx * n; x < (cx + 1) * n; x++)
                        {
                            var zone = zones.At(x, y);
                            if (zone == ZoneKind.None || buildings.At(x, y) != null || roadsHere(x, y)) continue;
                            var color = zone == ZoneKind.Farmland || zone == ZoneKind.Pasture
                                ? FarmZonePicker.ColorFor(zone, zones.ChoiceAt(x, y))   // D28: crop colours, pasture
                                : ZoneTool.ColorFor(zone, zones.LevelAt(x, y));
                            bool working = zone == ZoneKind.Farmland || zone == ZoneKind.QuarryArea || zone == ZoneKind.Pasture
                                ? farmland != null && farmland.Served(zone, x, y)
                                : housing != null && housing.NearRoad(x, y);
                            float inset = working ? Inset : 0.34f;
                            int i = _v.Count;
                            _v.Add(P(map, x + inset, y + inset));
                            _v.Add(P(map, x + 1 - inset, y + inset));
                            _v.Add(P(map, x + inset, y + 1 - inset));
                            _v.Add(P(map, x + 1 - inset, y + 1 - inset));
                            _c.Add(color); _c.Add(color); _c.Add(color); _c.Add(color);
                            _t.Add(i); _t.Add(i + 2); _t.Add(i + 1);
                            _t.Add(i + 1); _t.Add(i + 2); _t.Add(i + 3);
                        }
                }
            MarkedTiles = _v.Count / 4;
            _mesh.Clear();
            _mesh.SetVertices(_v);
            _mesh.SetColors(_c);
            _mesh.SetTriangles(_t, 0);
            _mesh.RecalculateBounds();
        }

        private static Vector3 P(TerrainMap map, float x, float z) => new Vector3(x, GroundPick.HeightAt(map, x, z) + Lift, z);
    }
}
