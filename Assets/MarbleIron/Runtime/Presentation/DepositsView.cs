using System.Collections.Generic;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Terrain;
using UnityEngine;
using UnityEngine.Rendering;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Shows where stone, marble, clay and salt lie at the surface (D27): a small coloured diamond on each
    /// tile, bigger where the deposit is richer. Ore is never shown: it lies hidden inside the mountains
    /// and the player learns of it from what mines dig out (owner, 2026-12-14).
    /// Visible while the player toggles it on (the Deposits button on the resource bar), and on its own
    /// while zoning quarry ground or placing a quarry. Read-only: it never changes the simulation.
    /// </summary>
    public sealed class DepositsView : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;
        [Tooltip("Vertex-coloured material (the terrain material).")]
        [SerializeField] private Material material;

        /// <summary>Set by the resource bar's Deposits button.</summary>
        public static bool Toggled;

        private const float Lift = 0.08f;

        private Mesh _mesh;
        private MeshRenderer _renderer;
        private ZoneTool _zoneTool;
        private BuildTool _buildTool;
        private int _revision = -1;
        private MarbleIron.Sim.World _world;
        private readonly List<Vector3> _v = new List<Vector3>();
        private readonly List<Color32> _c = new List<Color32>();
        private readonly List<int> _t = new List<int>();

        public static Color32 ColorFor(ResourceKind kind) => kind switch
        {
            ResourceKind.Stone => new Color32(128, 124, 118, 255),
            ResourceKind.Marble => new Color32(240, 238, 230, 255),
            ResourceKind.Clay => new Color32(184, 98, 58, 255),
            ResourceKind.Salt => new Color32(200, 222, 236, 255),
            ResourceKind.Iron => new Color32(120, 72, 56, 255),
            ResourceKind.Copper => new Color32(196, 120, 60, 255),
            ResourceKind.Gold => new Color32(230, 190, 60, 255),
            ResourceKind.Lumber => new Color32(110, 76, 44, 255),
            ResourceKind.Planks => new Color32(200, 160, 100, 255),
            ResourceKind.IronMetal => new Color32(90, 96, 104, 255),
            ResourceKind.CopperMetal => new Color32(214, 120, 70, 255),
            ResourceKind.GoldMetal => new Color32(250, 210, 70, 255),
            ResourceKind.Pottery => new Color32(199, 76, 37, 255),
            ResourceKind.Cloth => new Color32(72, 125, 134, 255),
            ResourceKind.Wine => new Color32(139, 68, 54, 255),
            ResourceKind.OliveOil => new Color32(153, 170, 12, 255),
            _ => new Color32(255, 0, 255, 255),
        };

        /// <summary>Whether the overlay is showing this frame.</summary>
        public bool Showing => _renderer != null && _renderer.enabled;

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
            if (material == null)
            {
                var terrain = FindAnyObjectByType<TerrainView>();
                if (terrain != null) material = terrain.Material;
            }
            _mesh = new Mesh { name = "Deposits", indexFormat = IndexFormat.UInt32 };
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

        private bool Wanted()
        {
            if (Toggled) return true;
            if (_zoneTool == null) _zoneTool = FindAnyObjectByType<ZoneTool>();
            if (_buildTool == null) _buildTool = FindAnyObjectByType<BuildTool>();
            if (_zoneTool != null && _zoneTool.Active && _zoneTool.Zone == MarbleIron.Sim.Buildings.ZoneKind.QuarryArea) return true;
            return _buildTool != null && Extraction.IsQuarry(_buildTool.Selected);
        }

        private void LateUpdate()
        {
            var world = game != null ? game.Shown : null;
            bool show = world?.Deposits != null && Wanted();
            _renderer.enabled = show;
            if (!show) return;
            if (world != _world) { _world = world; _revision = -1; }
            if (world.Deposits.Revision == _revision) return;
            _revision = world.Deposits.Revision;
            Rebuild(world.Terrain, world.Deposits);
        }

        private void Rebuild(TerrainMap map, DepositMap deposits)
        {
            _v.Clear(); _c.Clear(); _t.Clear();
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                {
                    var kind = deposits.KindAt(x, y);
                    if (!kind.IsQuarried()) continue;   // ore stays hidden
                    // Half-size diamond for a poor tile, nearly full for a rich one (1,000 units).
                    float r = 0.18f + 0.22f * Mathf.Clamp01(deposits.UnitsAt(x, y) / 1000f);
                    float cx = x + 0.5f, cz = y + 0.5f;
                    var color = ColorFor(kind);
                    int i = _v.Count;
                    _v.Add(P(map, cx, cz - r));
                    _v.Add(P(map, cx + r, cz));
                    _v.Add(P(map, cx, cz + r));
                    _v.Add(P(map, cx - r, cz));
                    _c.Add(color); _c.Add(color); _c.Add(color); _c.Add(color);
                    _t.Add(i); _t.Add(i + 2); _t.Add(i + 1);
                    _t.Add(i); _t.Add(i + 3); _t.Add(i + 2);
                }
            _mesh.Clear();
            _mesh.SetVertices(_v);
            _mesh.SetColors(_c);
            _mesh.SetTriangles(_t, 0);
            _mesh.RecalculateBounds();
        }

        private static Vector3 P(TerrainMap map, float x, float z) => new Vector3(x, GroundPick.HeightAt(map, x, z) + Lift, z);
    }
}
