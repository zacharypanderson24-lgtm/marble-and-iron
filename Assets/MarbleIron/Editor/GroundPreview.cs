using System.Collections.Generic;
using System.IO;
using System.Linq;
using MarbleIron.Presentation;
using MarbleIron.Sim.Terrain;
using UnityEditor;
using UnityEngine;

namespace MarbleIron.Editor
{
    /// <summary>
    /// Dev tool for reviewing the ground art: renders close-ups of generated terrain with its trees and a few
    /// buildings, lit like the game, to Logs/ground/. Three shots per seed: the start site, the nearest dense
    /// forest and the nearest mountain. Uses hidden objects only, so the open scene is not changed.
    /// Also runs when a file named Logs/mi-ground-capture.txt appears (its text is the file-name prefix), so a
    /// review can be captured without touching the editor. Not in play mode.
    /// </summary>
    [InitializeOnLoad]
    public static class GroundPreview
    {
        public const string Folder = "Logs/ground";
        public const string TriggerFile = "Logs/mi-ground-capture.txt";
        private static double _nextPoll;

        static GroundPreview() => EditorApplication.update += Poll;

        private static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _nextPoll) return;
            _nextPoll = EditorApplication.timeSinceStartup + 1.0;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || !File.Exists(TriggerFile)) return;
            string prefix = File.ReadAllText(TriggerFile).Trim();
            File.Delete(TriggerFile);
            try { Capture(string.IsNullOrEmpty(prefix) ? "ground" : prefix, 42); }
            catch (System.Exception e) { File.WriteAllText(Path.Combine(Folder, "error.txt"), e.ToString()); throw; }
        }

        /// <summary>Batch mode (needs a GPU, so no -nographics): -executeMethod MarbleIron.Editor.GroundPreview.CaptureBatch [-prefix name]</summary>
        public static void CaptureBatch()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-prefix");
            Capture(i >= 0 && i + 1 < args.Length ? args[i + 1] : "ground", 42);
        }

        [MenuItem("Marble & Iron/Dev/Capture Ground Close-ups (seed 42)")]
        public static void CaptureMenu()
        {
            Capture("ground", 42);
            EditorUtility.RevealInFinder(Folder);
        }

        public static void Capture(string prefix, ulong seed)
        {
            Directory.CreateDirectory(Folder);
            var map = TerrainGenerator.Generate(seed);
            var catalog = BuildingCatalog.Load();
            var root = new GameObject("Ground Preview") { hideFlags = HideFlags.HideAndDontSave };
            var rt = new RenderTexture(1600, 900, 24) { antiAliasing = 4 };
            try
            {
                var cam = new GameObject("Camera") { hideFlags = HideFlags.HideAndDontSave }.AddComponent<Camera>();
                cam.transform.SetParent(root.transform);
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.10f, 0.12f, 0.16f);
                cam.targetTexture = rt;
                cam.aspect = 16f / 9f;

                // The game's sun, unless the open scene already has one.
                bool hasSun = Object.FindObjectsByType<Light>()
                    .Any(l => l.enabled && l.type == LightType.Directional && l.gameObject.activeInHierarchy);
                if (!hasSun)
                {
                    var sun = ProjectSetup.AddLighting();
                    sun.gameObject.hideFlags = HideFlags.HideAndDontSave;
                    sun.transform.SetParent(root.transform);
                }

                var site = map.StartSite;
                var forest = Nearest(map, site, (x, y) => DenseForest(map, x, y));
                var mountain = Nearest(map, site, (x, y) => map.IsMountain(x, y));
                var shots = new List<(string name, TileCoord at, float size)> { ("site", site, 8f) };
                if (forest.HasValue) shots.Add(("forest", forest.Value, 8f));
                if (mountain.HasValue) shots.Add(("mountain", mountain.Value, 12f));
                shots.Add(("wide", site, 22f));

                var built = new HashSet<TileCoord>();
                foreach (var shot in shots)
                {
                    var holder = new GameObject(shot.name) { hideFlags = HideFlags.HideAndDontSave };
                    holder.transform.SetParent(root.transform);
                    int r = (int)(shot.size * 2.2f) + 4;
                    BuildArea(map, catalog, holder.transform, shot.at, r, shot.name == "site" || shot.name == "wide");
                    IsoCamera.Frame(cam, TerrainMeshBuilder.TileCentre(map, shot.at.X, shot.at.Y), shot.size);
                    Save(cam, rt, $"{Folder}/{prefix}_{shot.name}.png");
                    foreach (var mf in holder.GetComponentsInChildren<MeshFilter>())
                        if (mf.sharedMesh != null && mf.sharedMesh.name.StartsWith("Terrain ")) Object.DestroyImmediate(mf.sharedMesh);
                    Object.DestroyImmediate(holder);
                }
                Debug.Log($"Marble & Iron ground preview: {shots.Count} shots in {Folder}/{prefix}_*.png");
            }
            finally
            {
                Object.DestroyImmediate(root);
                rt.Release();
                Object.DestroyImmediate(rt);
            }
        }

        private static bool DenseForest(TerrainMap map, int x, int y)
        {
            for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                    if (!map.InBounds(x + dx, y + dy) || map.Trees(x + dx, y + dy) < 2) return false;
            return true;
        }

        private static TileCoord? Nearest(TerrainMap map, TileCoord from, System.Func<int, int, bool> test)
        {
            TileCoord? best = null;
            int bestD = int.MaxValue;
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                {
                    int d = (x - from.X) * (x - from.X) + (y - from.Y) * (y - from.Y);
                    if (d < bestD && test(x, y)) { bestD = d; best = new TileCoord(x, y); }
                }
            return best;
        }

        private static void BuildArea(TerrainMap map, BuildingCatalog catalog, Transform parent, TileCoord at, int r, bool town)
        {
            var mat = ProjectSetup.TerrainMaterial();
            int n = TerrainMap.ChunkSize;
            for (int cy = Mathf.Max(0, (at.Y - r) / n); cy <= Mathf.Min(map.ChunksY - 1, (at.Y + r) / n); cy++)
                for (int cx = Mathf.Max(0, (at.X - r) / n); cx <= Mathf.Min(map.ChunksX - 1, (at.X + r) / n); cx++)
                {
                    var go = new GameObject($"Chunk {cx},{cy}") { hideFlags = HideFlags.HideAndDontSave };
                    go.transform.SetParent(parent, false);
                    go.AddComponent<MeshFilter>().sharedMesh = TerrainMeshBuilder.BuildChunk(map, cx, cy);
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = mat;
                }
            if (catalog == null) return;

            // A few houses beside the start site, so the ground can be judged against the building art.
            var blocked = new HashSet<TileCoord>();
            if (town)
            {
                string[] ids = { "res_2x2_L2_A_Artisan", "res_1x1_L1_A_Gabled", "res_1x1_L2_D_TwoStory", "res_2x2_L3_F_Loggia", "res_1x1_L1_F_Yard" };
                int[] ox = { -4, 0, 2, 3, -2 }, oy = { 2, 3, 3, -3, -3 };
                for (int i = 0; i < ids.Length; i++)
                {
                    var e = catalog.Find(ids[i]);
                    if (e == null || e.prefab == null) continue;
                    var o = new TileCoord(at.X + ox[i], at.Y + oy[i]);
                    var go = (GameObject)Object.Instantiate(e.prefab, parent);
                    go.hideFlags = HideFlags.HideAndDontSave;
                    int baseH = map.VertexHeight(o.X, o.Y);
                    go.transform.SetPositionAndRotation(BuildingsView.Placement(e.footprint, o, baseH, 0, out var rot), rot);
                    for (int dy = 0; dy < e.footprint; dy++)
                        for (int dx = 0; dx < e.footprint; dx++) blocked.Add(new TileCoord(o.X + dx, o.Y + dy));
                }
            }

            if (catalog.Material != null)
            {
                var crags = MountainsView.Meshes();
                for (int y = Mathf.Max(0, at.Y - r); y < Mathf.Min(map.Height, at.Y + r); y++)
                    for (int x = Mathf.Max(0, at.X - r); x < Mathf.Min(map.Width, at.X + r); x++)
                        for (int k = 0; k < MountainsView.CragCount(map, x, y); k++)
                        {
                            var m = MountainsView.CragMatrix(map, x, y, k, out int v);
                            var go = new GameObject("Crag") { hideFlags = HideFlags.HideAndDontSave };
                            go.transform.SetParent(parent, false);
                            go.transform.SetPositionAndRotation(m.GetColumn(3), m.rotation);
                            go.transform.localScale = m.lossyScale;
                            go.AddComponent<MeshFilter>().sharedMesh = crags[v];
                            go.AddComponent<MeshRenderer>().sharedMaterial = catalog.Material;
                        }
            }

            var entries = catalog.Entries.Where(TreesView.IsTreeSpecies).Where(e => e.Mesh != null).ToList();
            var species = entries.Select(e => e.Mesh).ToList();
            var mountainSpecies = TreesView.MountainSpecies(entries.Select(e => e.id).ToList());
            if (species.Count == 0 || catalog.Material == null) return;
            for (int y = Mathf.Max(0, at.Y - r); y < Mathf.Min(map.Height, at.Y + r); y++)
                for (int x = Mathf.Max(0, at.X - r); x < Mathf.Min(map.Width, at.X + r); x++)
                {
                    if (blocked.Contains(new TileCoord(x, y))) continue;
                    for (int k = 0; k < TreesView.DrawnTrees(map, x, y); k++)
                    {
                        var m = TreesView.TreeMatrix(map, x, y, k, species.Count, out int s, mountainSpecies);
                        var go = new GameObject("Tree") { hideFlags = HideFlags.HideAndDontSave };
                        go.transform.SetParent(parent, false);
                        go.transform.SetPositionAndRotation(m.GetColumn(3), m.rotation);
                        go.transform.localScale = m.lossyScale;
                        go.AddComponent<MeshFilter>().sharedMesh = species[s];
                        go.AddComponent<MeshRenderer>().sharedMaterial = catalog.Material;
                    }
                }
        }

        private static void Save(Camera cam, RenderTexture rt, string path)
        {
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }
    }
}
