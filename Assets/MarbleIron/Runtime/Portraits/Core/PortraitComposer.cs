using System;
using System.Collections.Generic;

namespace MarbleIron.Portraits
{
    /// <summary>A 48×48 (or other size) RGBA image. Row 0 is the TOP row, 4 bytes per pixel.</summary>
    public sealed class RgbaImage
    {
        public readonly int Width, Height;
        public readonly byte[] Pixels;

        public RgbaImage(int width, int height, byte[] pixels = null)
        {
            Width = width;
            Height = height;
            Pixels = pixels ?? new byte[width * height * 4];
            if (Pixels.Length != width * height * 4) throw new ArgumentException("Pixel buffer has the wrong size");
        }
    }

    /// <summary>Supplies decoded sprites. Implementations: Unity Resources (game) and PNG files (tests).</summary>
    public interface ISpriteSource
    {
        /// <param name="layer">Folder name in the V63 package: faces, age, clothing, veilClothing, hair, fittedHair, brows, beards, eyes, headwear.</param>
        RgbaImage Get(string layer, string name);
    }

    public struct PortraitRenderOptions
    {
        /// <summary>Draw V63's #4c516e background and 2-pixel frame. On for parity tests; off in game (the UI draws the frame).</summary>
        public bool IncludeBackgroundAndFrame;

        public static PortraitRenderOptions Game => new PortraitRenderOptions { IncludeBackgroundAndFrame = false };
        public static PortraitRenderOptions Reference => new PortraitRenderOptions { IncludeBackgroundAndFrame = true };
    }

    /// <summary>
    /// Composes a portrait exactly like renderFrame() in roman_character_creator_v63.html.
    /// Pure C#: no UnityEngine dependency, so it runs in Unity, in dotnet tests and in tools.
    /// </summary>
    public sealed class PortraitComposer
    {
        public const int Size = 48;
        private const int Background = 0x4C516E;
        private const int FrameOuter = 0x30242A;
        private const int FrameInner = 0xC39A55;

        public readonly PortraitData Data;
        public readonly AppearanceRules Rules;
        private readonly ISpriteSource _sprites;

        public PortraitComposer(PortraitData data, ISpriteSource sprites)
        {
            Data = data;
            Rules = new AppearanceRules(data);
            _sprites = sprites;
        }

        public RgbaImage Compose(CharacterAppearance appearance, PortraitRenderOptions options)
        {
            var a = Rules.Normalize(appearance);
            var img = new RgbaImage(Size, Size);
            if (options.IncludeBackgroundAndFrame) Fill(img, Background);

            var faceMap = PortraitColor.MapColors(Data.Skins[PortraitData.BaseSkin], Data.Skins[a.Skin]);
            var hairMap = PortraitColor.MapColors(Data.HairColors[PortraitData.BaseHairColor], Data.HairColors[a.HairColor]);

            // 1-2. Face and age layer, both recoloured to the skin tone.
            Draw(img, "faces", "standard", faceMap);
            Draw(img, "age", a.Age, faceMap);

            // 3. Clothing (dyed). The ritual veil over pontifex robes uses a dedicated robe sprite.
            Data.ClothingMasks.TryGetValue(a.Clothing, out var clothingMask);
            bool veil = a.Headwear == "ritual_veil" && a.Clothing == "pontifex_robes";
            Draw(img, veil ? "veilClothing" : "clothing", a.Clothing,
                PortraitColor.DyeMap(Data, clothingMask, true, a.Clothing, a.ClothingColor));

            // 4. Hair: fitted variant under closed headwear, normal hairstyle otherwise.
            string policy = Data.HairPolicy.TryGetValue(a.Headwear, out var p) ? p : "free";
            if (policy == "merchant_fitted")
                Draw(img, "fittedHair", Data.FittedHair[a.Headwear][a.Hair], hairMap);
            else if (policy != "hidden")
                Draw(img, "hair", a.Hair, hairMap); // V63's unused "selective" occlusion path is not ported

            // 5-7. Brows and beard (hair colour), eyes (never recoloured).
            Draw(img, "brows", a.Brows, hairMap);
            Draw(img, "beards", a.Beard, hairMap);
            Draw(img, "eyes", a.Eyes, null);

            // 8. Headwear, coordinated with the outfit.
            if (a.Headwear != "none")
                Draw(img, "headwear", a.Headwear, CoordinatedHeadwearMap(a, clothingMask));

            if (options.IncludeBackgroundAndFrame) DrawFrame(img);
            return img;
        }

        /// <summary>coordinatedHeadwearMap in V63: military helmet metals/crests, or outfit-linked hat colours.</summary>
        private Dictionary<int, int> CoordinatedHeadwearMap(CharacterAppearance a, ColorMask clothingMask)
        {
            var map = new Dictionary<int, int>();
            var outfitPalette = PortraitColor.ResolvedPalette(Data, clothingMask, true, a.ClothingColor);

            if (Array.IndexOf(PortraitData.MilitaryHelmets, a.Headwear) >= 0 &&
                Array.IndexOf(PortraitData.MilitaryOutfits, a.Clothing) >= 0)
            {
                string h = a.Headwear;
                var metal = Data.MilitaryMetal[a.Clothing];
                var metalSource = Data.HelmetMetalSource[h];
                var metalIdx = Data.HelmetMetalIndices[h];
                for (int i = 0; i < metalSource.Length; i++)
                    map[PortraitColor.FromHex(metalSource[i])] = PortraitColor.FromHex(metal[metalIdx[i]]);
                var crestSource = Data.HelmetCrestSource[h];
                var crestIdx = Data.HelmetCrestIndices[h];
                for (int i = 0; i < crestSource.Length; i++)
                    if (outfitPalette != null && crestIdx[i] < outfitPalette.Length)
                        map[PortraitColor.FromHex(crestSource[i])] = outfitPalette[crestIdx[i]];
                return map;
            }

            if (outfitPalette != null && Data.OutfitLinkedHeadwear.TryGetValue(a.Headwear, out var linked))
                foreach (var e in linked)
                    if (e.Value >= 0 && e.Value < outfitPalette.Length)
                        map[PortraitColor.FromHex(e.Key)] = outfitPalette[e.Value];
            return map;
        }

        private void Draw(RgbaImage dst, string layer, string name, Dictionary<int, int> colorMap)
        {
            var src = _sprites.Get(layer, name);
            if (src == null) throw new InvalidOperationException($"Missing portrait sprite {layer}/{name}");
            if (src.Width != Size || src.Height != Size) throw new InvalidOperationException($"Sprite {layer}/{name} is {src.Width}x{src.Height}, expected 48x48");
            byte[] s = src.Pixels, d = dst.Pixels;
            bool recolor = colorMap != null && colorMap.Count > 0;
            for (int i = 0; i < s.Length; i += 4)
            {
                byte alpha = s[i + 3];
                if (alpha == 0) continue;
                if (alpha != 255) throw new InvalidOperationException($"Sprite {layer}/{name} has partial alpha; V63 sprites use only 0 or 255. Check the texture import settings.");
                int rgb = PortraitColor.Pack(s[i], s[i + 1], s[i + 2]);
                if (recolor && colorMap.TryGetValue(rgb, out int mapped)) rgb = mapped;
                d[i] = (byte)(rgb >> 16);
                d[i + 1] = (byte)(rgb >> 8);
                d[i + 2] = (byte)rgb;
                d[i + 3] = 255;
            }
        }

        private static void Fill(RgbaImage img, int rgb)
        {
            for (int i = 0; i < img.Pixels.Length; i += 4) Set(img.Pixels, i, rgb);
        }

        private static void DrawFrame(RgbaImage img)
        {
            int n = Size - 1;
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    int i = (y * Size + x) * 4;
                    if (x == 0 || y == 0 || x == n || y == n) Set(img.Pixels, i, FrameOuter);
                    else if (x == 1 || y == 1 || x == n - 1 || y == n - 1) Set(img.Pixels, i, FrameInner);
                }
        }

        private static void Set(byte[] p, int i, int rgb)
        {
            p[i] = (byte)(rgb >> 16);
            p[i + 1] = (byte)(rgb >> 8);
            p[i + 2] = (byte)rgb;
            p[i + 3] = 255;
        }
    }
}
