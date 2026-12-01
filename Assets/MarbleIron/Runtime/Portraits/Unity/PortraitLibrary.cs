using System.Collections.Generic;
using UnityEngine;

namespace MarbleIron.Portraits.Unity
{
    /// <summary>Loads V63 sprites from Resources/Portraits/V63 and converts them to top-down RGBA.</summary>
    public sealed class ResourcesSpriteSource : ISpriteSource
    {
        public const string Root = "Portraits/V63";
        private readonly Dictionary<string, RgbaImage> _cache = new Dictionary<string, RgbaImage>();

        public RgbaImage Get(string layer, string name)
        {
            string key = layer + "/" + name;
            if (_cache.TryGetValue(key, out var cached)) return cached;
            var tex = Resources.Load<Texture2D>(Root + "/" + key);
            if (tex == null) return null;
            var img = PortraitTextures.ToRgbaImage(tex);
            _cache[key] = img;
            Resources.UnloadAsset(tex); // pixels are copied; the source texture is no longer needed
            return img;
        }
    }

    /// <summary>Conversions between Unity textures (bottom-up rows) and <see cref="RgbaImage"/> (top-down rows).</summary>
    public static class PortraitTextures
    {
        public static RgbaImage ToRgbaImage(Texture2D tex)
        {
            if (!tex.isReadable)
                throw new UnityException($"Portrait sprite '{tex.name}' is not readable. Reimport Assets/MarbleIron/Resources/Portraits (the import rules enable Read/Write).");
            var src = tex.GetPixels32();
            int w = tex.width, h = tex.height;
            var img = new RgbaImage(w, h);
            for (int y = 0; y < h; y++)
            {
                int srcRow = (h - 1 - y) * w;
                for (int x = 0; x < w; x++)
                {
                    var c = src[srcRow + x];
                    int i = (y * w + x) * 4;
                    img.Pixels[i] = c.r; img.Pixels[i + 1] = c.g; img.Pixels[i + 2] = c.b; img.Pixels[i + 3] = c.a;
                }
            }
            return img;
        }

        /// <summary>Creates a point-filtered, mipmap-free texture from a composed portrait.</summary>
        public static Texture2D ToTexture(RgbaImage img, bool keepReadable = false)
        {
            int w = img.Width, h = img.Height, stride = w * 4;
            var flipped = new byte[img.Pixels.Length];
            for (int y = 0; y < h; y++)
                System.Buffer.BlockCopy(img.Pixels, y * stride, flipped, (h - 1 - y) * stride, stride);
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                anisoLevel = 0,
                name = "Portrait"
            };
            tex.SetPixelData(flipped, 0);
            tex.Apply(false, !keepReadable);
            return tex;
        }
    }

    /// <summary>
    /// Entry point for the game: one shared composer, generator and portrait cache.
    /// <code>
    /// var appearance = PortraitLibrary.Generator.Create(character.Seed, "military", AgeStages.FromYears(character.Age));
    /// rawImage.texture = PortraitLibrary.Cache.Get(appearance);
    /// </code>
    /// </summary>
    public static class PortraitLibrary
    {
        private static PortraitData _data;
        private static PortraitComposer _composer;
        private static AppearanceGenerator _generator;
        private static PortraitCache _cache;

        public static PortraitData Data => _data ?? (_data = LoadData());
        public static PortraitComposer Composer => _composer ?? (_composer = new PortraitComposer(Data, new ResourcesSpriteSource()));
        public static AppearanceGenerator Generator => _generator ?? (_generator = new AppearanceGenerator(Data));
        public static PortraitCache Cache => _cache ?? (_cache = new PortraitCache(Composer, 256));

        private static PortraitData LoadData()
        {
            var appearance = Resources.Load<TextAsset>(ResourcesSpriteSource.Root + "/appearance_data");
            var index = Resources.Load<TextAsset>(ResourcesSpriteSource.Root + "/sprite_index");
            if (appearance == null || index == null)
                throw new UnityException("V63 portrait data missing from Resources/Portraits/V63.");
            return PortraitData.Load(appearance.text, index.text);
        }

        /// <summary>Drops cached data (used by editor tools after reimporting assets).</summary>
        public static void Reset()
        {
            _cache?.Clear();
            _data = null; _composer = null; _generator = null; _cache = null;
        }
    }
}
