using System;
using System.Collections.Generic;

namespace MarbleIron.Portraits
{
    /// <summary>
    /// Colour maths ported from the V63 HTML. Uses double precision and JavaScript's
    /// Math.round semantics (ties round towards +infinity) so results match V63 exactly.
    /// </summary>
    public static class PortraitColor
    {
        /// <summary>Packed 0xRRGGBB.</summary>
        public static int FromHex(string hex)
        {
            string s = hex.StartsWith("#", StringComparison.Ordinal) ? hex.Substring(1) : hex;
            return Convert.ToInt32(s.Substring(0, 6), 16);
        }

        public static int Pack(int r, int g, int b) => (r << 16) | (g << 8) | b;

        /// <summary>JavaScript Math.round: nearest integer, .5 rounds up (towards +infinity).</summary>
        public static double JsRound(double x)
        {
            double f = Math.Floor(x);
            return (x - f >= 0.5) ? f + 1 : f;
        }

        public static void RgbToHls(int ri, int gi, int bi, out double h, out double l, out double s)
        {
            double r = ri / 255.0, g = gi / 255.0, b = bi / 255.0;
            double max = Math.Max(Math.Max(r, g), b), min = Math.Min(Math.Min(r, g), b);
            h = 0; s = 0; l = (max + min) / 2;
            double d = max - min;
            if (d != 0)
            {
                s = d / (1 - Math.Abs(2 * l - 1));
                if (max == r) h = ((g - b) / d + (g < b ? 6 : 0));
                else if (max == g) h = ((b - r) / d + 2);
                else h = ((r - g) / d + 4);
                h /= 6;
            }
        }

        public static int HlsToRgb(double h, double l, double s)
        {
            double c = (1 - Math.Abs(2 * l - 1)) * s;
            double x = c * (1 - Math.Abs((h * 6) % 2 - 1));
            double m = l - c / 2;
            double r, g, b;
            if (h < 1.0 / 6) { r = c; g = x; b = 0; }
            else if (h < 2.0 / 6) { r = x; g = c; b = 0; }
            else if (h < 3.0 / 6) { r = 0; g = c; b = x; }
            else if (h < 4.0 / 6) { r = 0; g = x; b = c; }
            else if (h < 5.0 / 6) { r = x; g = 0; b = c; }
            else { r = c; g = 0; b = x; }
            return Pack((int)JsRound((r + m) * 255), (int)JsRound((g + m) * 255), (int)JsRound((b + m) * 255));
        }

        /// <summary>One-for-one swap of a source palette with a target palette (mapColors in V63).</summary>
        public static Dictionary<int, int> MapColors(string[] from, string[] to)
        {
            var map = new Dictionary<int, int>();
            for (int i = 0; i < from.Length; i++) map[FromHex(from[i])] = FromHex(to[i]);
            return map;
        }

        /// <summary>
        /// The dyed palette for a garment (resolvedPalette in V63): the mask colours re-hued to the
        /// target colour, keeping the garment's light/dark structure. Returns null when there is no mask.
        /// </summary>
        public static int[] ResolvedPalette(PortraitData data, ColorMask mask, bool isClothing, string variant)
        {
            if (mask == null || mask.Colors == null || mask.Colors.Length == 0) return null;
            var original = Array.ConvertAll(mask.Colors, FromHex);
            if (string.IsNullOrEmpty(variant) || variant == "original") return original;
            string target = CharacterAppearance.IsHexColor(variant) ? variant : data.FindPaletteColor(mask.Material, variant);
            if (target == null) return original;
            return Dye(original, FromHex(target), isClothing);
        }

        /// <summary>The dye recolour map (dyeMap in V63). Empty when the variant is "original" or unknown.</summary>
        public static Dictionary<int, int> DyeMap(PortraitData data, ColorMask mask, bool isClothing, string name, string variant)
        {
            var map = new Dictionary<int, int>();
            if (variant == "original" || name == "none") return map;
            if (mask == null || mask.Colors == null || mask.Colors.Length == 0) return map;
            string target = CharacterAppearance.IsHexColor(variant) ? variant : data.FindPaletteColor(mask.Material, variant);
            if (target == null) return map;
            var original = Array.ConvertAll(mask.Colors, FromHex);
            var dyed = Dye(original, FromHex(target), isClothing);
            for (int i = 0; i < original.Length; i++) map[original[i]] = dyed[i];
            return map;
        }

        private static int[] Dye(int[] original, int target, bool isClothing)
        {
            RgbToHls((target >> 16) & 255, (target >> 8) & 255, target & 255, out double th, out double tl, out double ts);
            var ls = new double[original.Length];
            double lmin = double.PositiveInfinity, lmax = double.NegativeInfinity;
            for (int i = 0; i < original.Length; i++)
            {
                int c = original[i];
                RgbToHls((c >> 16) & 255, (c >> 8) & 255, c & 255, out _, out ls[i], out _);
                lmin = Math.Min(lmin, ls[i]);
                lmax = Math.Max(lmax, ls[i]);
            }
            double center = isClothing && ls.Length >= 5 ? ls[2] : (lmin + lmax) / 2;
            var result = new int[original.Length];
            for (int i = 0; i < ls.Length; i++)
            {
                double newL = Math.Max(0, Math.Min(1, tl + (ls[i] - center) * .94));
                result[i] = HlsToRgb(th, newL, ts);
            }
            return result;
        }
    }
}
