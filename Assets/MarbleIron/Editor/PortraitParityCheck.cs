using System.Collections.Generic;
using System.IO;
using MarbleIron.Portraits;
using MarbleIron.Portraits.Unity;
using UnityEngine;

namespace MarbleIron.Editor
{
    /// <summary>
    /// Compares Unity-rendered portraits with the goldens exported from the original V63 HTML
    /// (tests/goldens/portraits, produced by tools/golden/export_goldens.mjs). Unlike the dotnet
    /// tests, this goes through Unity's own texture import, so it also proves the import is lossless.
    /// </summary>
    public static class PortraitParityCheck
    {
        public sealed class Result
        {
            public int Total;
            public readonly List<string> Failures = new List<string>();
            public bool Passed => Total > 0 && Failures.Count == 0;
            public override string ToString() => Passed
                ? $"All {Total} V63 goldens match pixel for pixel."
                : $"{Failures.Count}/{Total} goldens differ.\n" + string.Join("\n", Failures.GetRange(0, Mathf.Min(20, Failures.Count)));
        }

        public static string GoldenFolder => Path.GetFullPath(Path.Combine(Application.dataPath, "../tests/goldens/portraits"));

        public static Result Run()
        {
            var result = new Result();
            string manifestPath = Path.Combine(GoldenFolder, "manifest.json");
            if (!File.Exists(manifestPath))
            {
                result.Failures.Add("Golden manifest not found at " + manifestPath);
                return result;
            }

            PortraitLibrary.Reset();
            var composer = PortraitLibrary.Composer;
            var manifest = (JsonObject)MiniJson.Parse(File.ReadAllText(manifestPath));
            var decoder = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                foreach (JsonObject c in manifest.Arr("cases"))
                {
                    result.Total++;
                    string id = c.Str("id");
                    var requested = CharacterAppearance.FromV63Json(MiniJson.Serialize(c.Obj("requested")));
                    var expected = CharacterAppearance.FromV63Json(MiniJson.Serialize(c.Obj("normalized")));
                    if (composer.Rules.Normalize(requested).RenderKey() != expected.RenderKey())
                    {
                        result.Failures.Add(id + ": normalisation differs from V63");
                        continue;
                    }

                    if (!decoder.LoadImage(File.ReadAllBytes(Path.Combine(GoldenFolder, id + ".png"))))
                    {
                        result.Failures.Add(id + ": golden PNG could not be decoded");
                        continue;
                    }
                    var golden = PortraitTextures.ToRgbaImage(decoder).Pixels;
                    var actual = composer.Compose(requested, PortraitRenderOptions.Reference).Pixels;
                    int diffs = 0, first = -1;
                    for (int i = 0; i < golden.Length && i < actual.Length; i++)
                        if (golden[i] != actual[i]) { diffs++; if (first < 0) first = i / 4; }
                    if (diffs > 0 || golden.Length != actual.Length)
                        result.Failures.Add($"{id}: {diffs} channel values differ, first at ({first % 48},{first / 48})");
                }
            }
            finally
            {
                Object.DestroyImmediate(decoder);
            }
            return result;
        }
    }
}
