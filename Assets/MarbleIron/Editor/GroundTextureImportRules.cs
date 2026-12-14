using UnityEditor;
using UnityEngine;

namespace MarbleIron.Editor
{
    /// <summary>
    /// Import rules for the ground textures in Art/Terrain (made by tools/ground/texgen.py): exact pixels like the
    /// building atlas (point filtering, mipmaps, no compression), repeating, and the alpha channel kept as the
    /// height map that the terrain shader blends materials with.
    /// </summary>
    public sealed class GroundTextureImportRules : AssetPostprocessor
    {
        public const string Folder = "Assets/MarbleIron/Art/Terrain/";
        private static readonly string[] Platforms = { "Standalone", "Android", "iPhone" };

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Folder) || !assetPath.EndsWith(".png")) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Default;
            ti.textureShape = TextureImporterShape.Texture2D;
            ti.sRGBTexture = true;
            ti.mipmapEnabled = true;
            ti.filterMode = FilterMode.Point;
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = false;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.maxTextureSize = 512;
            foreach (var platform in Platforms)
            {
                var s = ti.GetPlatformTextureSettings(platform);
                s.overridden = true;
                s.format = TextureImporterFormat.RGBA32;
                s.textureCompression = TextureImporterCompression.Uncompressed;
                s.maxTextureSize = 512;
                ti.SetPlatformTextureSettings(s);
            }
        }
    }
}
