using System;
using System.IO;
using MarbleIron.Presentation;
using MarbleIron.Sim.Terrain;
using UnityEditor;
using UnityEngine;

namespace MarbleIron.Editor
{
    /// <summary>
    /// Renders generated terrain to PNGs (whole map and start-site close-up) in Logs/terrain/, for
    /// reviewing the generator without playing. Batch mode needs a GPU, so don't pass -nographics:
    /// Unity.exe -batchmode -quit -projectPath . -executeMethod MarbleIron.Editor.TerrainPreview.CaptureBatch -seeds 1,2,3
    /// </summary>
    public static class TerrainPreview
    {
        public const string Folder = "Logs/terrain";

        [MenuItem("Marble & Iron/Dev/Capture Terrain Previews (seeds 1–6)")]
        public static void CaptureMenu()
        {
            Capture(new ulong[] { 1, 2, 3, 4, 5, 6 });
            EditorUtility.RevealInFinder(Folder);
        }

        public static void CaptureBatch()
        {
            var args = Environment.GetCommandLineArgs();
            ulong[] seeds = { 1, 2, 3, 4, 5, 6 };
            int i = Array.IndexOf(args, "-seeds");
            if (i >= 0 && i + 1 < args.Length) seeds = Array.ConvertAll(args[i + 1].Split(','), ulong.Parse);
            Capture(seeds);
        }

        public static void Capture(ulong[] seeds)
        {
            Directory.CreateDirectory(Folder);
            var camGo = new GameObject("Preview Camera") { hideFlags = HideFlags.HideAndDontSave };
            var viewGo = new GameObject("Preview Terrain") { hideFlags = HideFlags.HideAndDontSave };
            var rt = new RenderTexture(1600, 900, 24);
            try
            {
                var cam = camGo.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.10f, 0.12f, 0.16f);
                cam.targetTexture = rt;
                cam.aspect = 16f / 9f;
                var view = viewGo.AddComponent<TerrainView>();
                view.Configure(ProjectSetup.TerrainMaterial(), cam);
                foreach (var seed in seeds)
                {
                    var map = TerrainGenerator.Generate(seed);
                    view.Show(map);
                    view.FrameWholeMap();
                    Save(cam, rt, $"{Folder}/terrain_{seed}_map.png");
                    view.FrameStartSite();
                    Save(cam, rt, $"{Folder}/terrain_{seed}_site.png");
                    Debug.Log($"Marble & Iron terrain preview: seed {seed}, layout {map.Layout}, start {map.StartSite}");
                }
                view.Clear();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(viewGo);
                UnityEngine.Object.DestroyImmediate(camGo);
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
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
            UnityEngine.Object.DestroyImmediate(tex);
        }
    }
}
