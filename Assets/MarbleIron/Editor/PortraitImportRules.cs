using UnityEditor;
using UnityEngine;

namespace MarbleIron.Editor
{
    /// <summary>
    /// Forces lossless import settings on every V63 portrait sprite. Recolouring matches exact
    /// RGB values, so compression, filtering, mipmaps or resizing would silently break portraits.
    /// </summary>
    public sealed class PortraitImportRules : AssetPostprocessor
    {
        public const string Folder = "Assets/MarbleIron/Resources/Portraits/";
        private static readonly string[] Platforms = { "Standalone", "Android", "iPhone", "WebGL" };

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Folder) || !assetPath.EndsWith(".png")) return;
            Apply((TextureImporter)assetImporter);
        }

        public static void Apply(TextureImporter ti)
        {
            ti.textureType = TextureImporterType.Default;
            ti.textureShape = TextureImporterShape.Texture2D;
            ti.isReadable = true;
            ti.mipmapEnabled = false;
            ti.filterMode = FilterMode.Point;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.alphaIsTransparency = false; // would alter colours of transparent pixels
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.maxTextureSize = 64;
            foreach (var platform in Platforms)
            {
                var s = ti.GetPlatformTextureSettings(platform);
                s.overridden = true;
                s.format = TextureImporterFormat.RGBA32;
                s.textureCompression = TextureImporterCompression.Uncompressed;
                s.maxTextureSize = 64;
                ti.SetPlatformTextureSettings(s);
            }
        }

        /// <summary>Returns null when the importer is lossless, otherwise the first problem found.</summary>
        public static string Problem(TextureImporter ti)
        {
            if (!ti.isReadable) return "Read/Write is disabled";
            if (ti.mipmapEnabled) return "mipmaps are enabled";
            if (ti.filterMode != FilterMode.Point) return "filter mode is not Point";
            if (ti.npotScale != TextureImporterNPOTScale.None) return "non-power-of-two scaling is enabled";
            if (ti.textureCompression != TextureImporterCompression.Uncompressed) return "compression is enabled";
            if (ti.alphaIsTransparency) return "Alpha Is Transparency is enabled";
            foreach (var platform in Platforms)
            {
                var s = ti.GetPlatformTextureSettings(platform);
                if (s.overridden && s.format != TextureImporterFormat.RGBA32) return platform + " format is " + s.format;
            }
            return null;
        }

        [MenuItem("Marble & Iron/Portraits/Reimport V63 Sprites")]
        public static void ReimportAll()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Folder.TrimEnd('/') }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti == null) continue;
                Apply(ti);
                ti.SaveAndReimport();
            }
            Portraits.Unity.PortraitLibrary.Reset();
            Debug.Log("Marble & Iron: V63 portrait sprites reimported with lossless settings.");
        }
    }
}
