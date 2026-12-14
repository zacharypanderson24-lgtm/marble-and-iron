using System.Collections.Generic;
using MarbleIron.Sim.Combat;
using MarbleIron.Sim.Military;
using MarbleIron.Sim.Terrain;
using UnityEngine;
using UnityEngine.Rendering;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Draws a battle (D37): each group as a block of little figures in its side's colour (red attackers, blue
    /// defenders; up to 12 figures, one per few men, SIEGE.md: formations drawn with pooled figures), its siege
    /// engine beside it (ram, tower, ladders, artillery), sliding smoothly from tile to tile; a ring under the
    /// selected group and a flag on its target. One small mesh per group from a cache, all on the vertex-coloured
    /// terrain material, so it stays cheap on phones. Read-only.
    /// </summary>
    public sealed class BattleView : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;
        [SerializeField] private Material material;

        /// <summary>The group the battle window has selected (0 = none).</summary>
        public static int SelectedId;

        private static readonly Color32 Red = new Color32(200, 55, 45, 255), Blue = new Color32(50, 90, 200, 255);
        private static readonly Color32 Skin = new Color32(222, 180, 140, 255), Wood = new Color32(120, 82, 48, 255);
        private static readonly Color32 Iron = new Color32(90, 90, 95, 255), Gold = new Color32(255, 210, 70, 255), Faded = new Color32(130, 120, 110, 255);
        private const int MaxFigures = 12, MenPerFigure = 7;

        private sealed class Shown { public GameObject Go; public MeshFilter Mf; public string Key; public Vector3 Pos; }

        private readonly Dictionary<int, Shown> _groups = new Dictionary<int, Shown>();
        private readonly Dictionary<string, Mesh> _meshes = new Dictionary<string, Mesh>();
        private readonly List<int> _gone = new List<int>();
        private Battle _battle;
        private GameObject _ring, _flag;

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
            if (material == null)
            {
                var terrain = FindAnyObjectByType<TerrainView>();
                if (terrain != null) material = terrain.Material;
            }
        }

        private void OnDestroy()
        {
            foreach (var m in _meshes.Values) if (m != null) Destroy(m);
        }

        private void LateUpdate()
        {
            var world = game != null && game.Simulation != null ? game.Simulation.World : null;
            var battle = world?.Battle;
            if (battle != _battle) { Clear(); _battle = battle; }
            if (battle == null) return;
            var map = battle.Site.Terrain;
            float k = 1f - Mathf.Exp(-Time.unscaledDeltaTime * 8f);
            foreach (var g in battle.Groups)
            {
                if (g.Gone) { if (_groups.TryGetValue(g.Id, out var dead)) { Destroy(dead.Go); _groups.Remove(g.Id); } continue; }
                if (!_groups.TryGetValue(g.Id, out var s))
                {
                    s = new Shown { Go = new GameObject(g.Name) };
                    s.Go.transform.SetParent(transform, false);
                    s.Mf = s.Go.AddComponent<MeshFilter>();
                    var mr = s.Go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = material;
                    mr.shadowCastingMode = ShadowCastingMode.On;
                    s.Pos = TilePos(map, battle, g.Tile);
                    _groups.Add(g.Id, s);
                }
                int figures = Mathf.Clamp((g.Strength + MenPerFigure - 1) / MenPerFigure, 1, MaxFigures);
                string key = $"{(int)g.Side}{(g.Routed ? "r" : "")}:{figures}:{(g.HasEngine ? (int)g.Engine : -1)}:{g.Kind}";
                if (s.Key != key) { s.Key = key; s.Mf.sharedMesh = MeshFor(key, g, figures); }
                var target = TilePos(map, battle, g.Tile);
                s.Pos = Vector3.Lerp(s.Pos, target, k);
                s.Go.transform.position = s.Pos;
                // Face where it is going or shooting.
                var aim = g.Shot ? g.ShotAt : g.Target;
                var dir = new Vector3(aim.X - g.Tile.X, 0, aim.Y - g.Tile.Y);
                if (dir.sqrMagnitude > 0.1f) s.Go.transform.rotation = Quaternion.Slerp(s.Go.transform.rotation, Quaternion.LookRotation(dir), k);
            }
            _gone.Clear();
            foreach (var id in _groups.Keys) if (battle.Find(id) == null) _gone.Add(id);
            foreach (var id in _gone) { Destroy(_groups[id].Go); _groups.Remove(id); }
            DrawSelection(map, battle);
        }

        private void DrawSelection(TerrainMap map, Battle battle)
        {
            var g = SelectedId != 0 ? battle.Find(SelectedId) : null;
            if (_ring == null)
            {
                _ring = Marker("Selected", Gold, 0.48f, 0.04f);
                _flag = Marker("Target", Gold, 0.12f, 0.7f);
            }
            bool show = g != null && !g.Gone;
            _ring.SetActive(show);
            _flag.SetActive(show && g.Order != OrderKind.Hold && !g.Target.Equals(g.Tile));
            if (!show) return;
            _ring.transform.position = _groups.TryGetValue(g.Id, out var s) ? s.Pos : TilePos(map, battle, g.Tile);
            _flag.transform.position = TilePos(map, battle, g.Target);
        }

        private GameObject Marker(string name, Color32 c, float half, float height)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var mesh = new Mesh { name = name };
            var v = new List<Vector3>(); var col = new List<Color32>(); var t = new List<int>();
            Box(v, col, t, new Vector3(0, height * 0.5f, 0), new Vector3(half, height * 0.5f, half), c);
            mesh.SetVertices(v); mesh.SetColors(col); mesh.SetTriangles(t, 0); mesh.RecalculateNormals();
            _meshes[name] = mesh;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        private static Vector3 TilePos(TerrainMap map, Battle battle, TileCoord t)
        {
            float x = t.X + 0.5f, z = t.Y + 0.5f;
            float y = GroundPick.HeightAt(map, x, z);
            if (battle.IsRaised(t.X, t.Y)) y += 0.45f;   // on the wall walk
            return new Vector3(x, y, z);
        }

        private Mesh MeshFor(string key, BattleGroup g, int figures)
        {
            if (_meshes.TryGetValue(key, out var m)) return m;
            var v = new List<Vector3>(); var c = new List<Color32>(); var t = new List<int>();
            var body = g.Routed ? Faded : g.Side == Side.Attackers ? Red : Blue;
            bool cav = g.Type.Role == UnitRole.Cavalry;
            int cols = figures <= 4 ? figures : figures <= 9 ? 3 : 4;
            int rows = (figures + cols - 1) / cols;
            for (int i = 0; i < figures; i++)
            {
                float fx = ((i % cols) - (cols - 1) * 0.5f) * 0.17f, fz = ((i / cols) - (rows - 1) * 0.5f) * 0.17f;
                if (cav)
                {
                    Box(v, c, t, new Vector3(fx, 0.09f, fz), new Vector3(0.035f, 0.045f, 0.07f), Wood);          // horse
                    Box(v, c, t, new Vector3(fx, 0.19f, fz), new Vector3(0.025f, 0.05f, 0.025f), body);         // rider
                    Box(v, c, t, new Vector3(fx, 0.26f, fz), new Vector3(0.018f, 0.018f, 0.018f), Skin);
                }
                else
                {
                    Box(v, c, t, new Vector3(fx, 0.07f, fz), new Vector3(0.03f, 0.07f, 0.025f), body);
                    Box(v, c, t, new Vector3(fx, 0.16f, fz), new Vector3(0.02f, 0.02f, 0.02f), Skin);
                    if (g.Type.Ranged == 0 || g.Kind == UnitKind.HeavyInfantry)
                        Box(v, c, t, new Vector3(fx + 0.04f, 0.13f, fz), new Vector3(0.006f, 0.12f, 0.006f), Iron);   // spear
                }
            }
            if (g.HasEngine) AddEngine(v, c, t, g.Engine);
            m = new Mesh { name = key };
            m.SetVertices(v); m.SetColors(c); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
            _meshes[key] = m;
            return m;
        }

        private static void AddEngine(List<Vector3> v, List<Color32> c, List<int> t, SiegeEngine e)
        {
            switch (e)
            {
                case SiegeEngine.Ladders:
                    Box(v, c, t, new Vector3(-0.38f, 0.03f, 0), new Vector3(0.05f, 0.02f, 0.35f), Wood); break;
                case SiegeEngine.Ram:
                    Box(v, c, t, new Vector3(0, 0.08f, 0.38f), new Vector3(0.05f, 0.05f, 0.3f), Wood);
                    Box(v, c, t, new Vector3(0, 0.08f, 0.69f), new Vector3(0.055f, 0.055f, 0.03f), Iron); break;
                case SiegeEngine.CoveredRam:
                    Box(v, c, t, new Vector3(0, 0.13f, 0.38f), new Vector3(0.16f, 0.13f, 0.3f), Wood);
                    Box(v, c, t, new Vector3(0, 0.08f, 0.69f), new Vector3(0.055f, 0.055f, 0.03f), Iron); break;
                case SiegeEngine.Mantlet:
                    Box(v, c, t, new Vector3(0, 0.12f, 0.36f), new Vector3(0.3f, 0.12f, 0.02f), Wood); break;
                case SiegeEngine.SiegeTower:
                    Box(v, c, t, new Vector3(0, 0.5f, 0.38f), new Vector3(0.16f, 0.5f, 0.16f), Wood); break;
                case SiegeEngine.Ballista:
                    Box(v, c, t, new Vector3(0, 0.08f, 0.38f), new Vector3(0.12f, 0.03f, 0.1f), Wood);
                    Box(v, c, t, new Vector3(0, 0.12f, 0.38f), new Vector3(0.22f, 0.015f, 0.02f), Iron); break;
                case SiegeEngine.StoneThrower:
                    Box(v, c, t, new Vector3(0, 0.07f, 0.38f), new Vector3(0.14f, 0.07f, 0.16f), Wood);
                    Box(v, c, t, new Vector3(0, 0.2f, 0.32f), new Vector3(0.02f, 0.13f, 0.02f), Wood); break;
            }
        }

        private static void Box(List<Vector3> v, List<Color32> c, List<int> t, Vector3 centre, Vector3 half, Color32 col)
        {
            // Six faces, four corners each, so normals come out flat.
            var faces = new[]
            {
                (Vector3.up, Vector3.right, Vector3.forward), (Vector3.down, Vector3.forward, Vector3.right),
                (Vector3.right, Vector3.forward, Vector3.up), (Vector3.left, Vector3.up, Vector3.forward),
                (Vector3.forward, Vector3.up, Vector3.right), (Vector3.back, Vector3.right, Vector3.up),
            };
            foreach (var (n, a, b) in faces)
            {
                var o = centre + Vector3.Scale(n, half);
                var da = Vector3.Scale(a, half);
                var db = Vector3.Scale(b, half);
                int i = v.Count;
                v.Add(o - da - db); v.Add(o + da - db); v.Add(o - da + db); v.Add(o + da + db);
                c.Add(col); c.Add(col); c.Add(col); c.Add(col);
                t.Add(i); t.Add(i + 2); t.Add(i + 1);
                t.Add(i + 1); t.Add(i + 2); t.Add(i + 3);
            }
        }

        private void Clear()
        {
            foreach (var s in _groups.Values) if (s.Go != null) Destroy(s.Go);
            _groups.Clear();
            SelectedId = 0;
        }
    }
}
