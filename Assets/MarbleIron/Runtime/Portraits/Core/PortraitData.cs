using System;
using System.Collections.Generic;
using System.Linq;

namespace MarbleIron.Portraits
{
    /// <summary>Recolour mask for one garment: its material palette and its source colours.</summary>
    public sealed class ColorMask
    {
        public string Material;
        public string[] Colors; // "#rrggbb"
    }

    /// <summary>
    /// The V63 appearance rules, loaded from appearance_data.json (approved V63 data, unchanged)
    /// and sprite_index.json (the layer sprite names in V63's key order).
    /// All lists and dictionaries keep the original key order.
    /// </summary>
    public sealed class PortraitData
    {
        public const string BaseSkin = "peach";
        public const string BaseHairColor = "brown";

        public Dictionary<string, string[]> Skins = new Dictionary<string, string[]>();
        public List<string> SkinKeys = new List<string>();
        public Dictionary<string, string[]> HairColors = new Dictionary<string, string[]>();
        public List<string> HairColorKeys = new List<string>();
        public Dictionary<string, string[]> Roles = new Dictionary<string, string[]>();
        public List<string> RoleKeys = new List<string>();
        public Dictionary<string, string[]> Compat = new Dictionary<string, string[]>();
        public List<string> ClimateKeys = new List<string>();
        public List<string> Ages = new List<string>();

        /// <summary>material -> ordered (colour key -> "#rrggbb").</summary>
        public Dictionary<string, List<KeyValuePair<string, string>>> Palettes = new Dictionary<string, List<KeyValuePair<string, string>>>();
        public Dictionary<string, ColorMask> ClothingMasks = new Dictionary<string, ColorMask>();
        public Dictionary<string, ColorMask> HeadwearMasks = new Dictionary<string, ColorMask>();

        public Dictionary<string, string> HairPolicy = new Dictionary<string, string>();
        public Dictionary<string, Dictionary<string, string>> FittedHair = new Dictionary<string, Dictionary<string, string>>();
        public Dictionary<string, List<KeyValuePair<string, int>>> OutfitLinkedHeadwear = new Dictionary<string, List<KeyValuePair<string, int>>>();

        public Dictionary<string, string[]> MilitaryMetal = new Dictionary<string, string[]>();
        public Dictionary<string, string[]> HelmetMetalSource = new Dictionary<string, string[]>();
        public Dictionary<string, string[]> HelmetCrestSource = new Dictionary<string, string[]>();
        public Dictionary<string, int[]> HelmetMetalIndices = new Dictionary<string, int[]>();
        public Dictionary<string, int[]> HelmetCrestIndices = new Dictionary<string, int[]>();

        /// <summary>Layer folder name -> sprite names in V63 order.</summary>
        public Dictionary<string, List<string>> Layers = new Dictionary<string, List<string>>();

        public IReadOnlyList<string> Hairstyles => Layers["hair"];
        public IReadOnlyList<string> Beards => Layers["beards"];
        public IReadOnlyList<string> Brows => Layers["brows"];
        public IReadOnlyList<string> Eyes => Layers["eyes"];

        public static readonly string[] MilitaryOutfits = { "legionary_segmentata", "centurion_mail", "general_cuirass" };
        public static readonly string[] MilitaryHelmets = { "legionary_helmet", "centurion_helmet", "bronze_helmet" };

        public static PortraitData Load(string appearanceDataJson, string spriteIndexJson)
        {
            var root = (JsonObject)MiniJson.Parse(appearanceDataJson);
            var d = new PortraitData();

            ReadStringArrays(root.Obj("skins"), d.Skins, d.SkinKeys);
            ReadStringArrays(root.Obj("hairs"), d.HairColors, d.HairColorKeys);
            ReadStringArrays(root.Obj("roles"), d.Roles, d.RoleKeys);
            ReadStringArrays(root.Obj("compat"), d.Compat, null);
            d.ClimateKeys.AddRange(root.Obj("pools").Keys);
            d.Ages.AddRange(root.Arr("ages").Cast<string>());

            var pal = root.Obj("pal");
            var palettes = pal.Obj("palettes");
            foreach (var material in palettes.Keys)
            {
                var entries = palettes.Obj(material);
                d.Palettes[material] = entries.Keys.Select(k => new KeyValuePair<string, string>(k, entries.Str(k))).ToList();
            }
            var masks = pal.Obj("masks");
            ReadMasks(masks.Obj("clothing"), d.ClothingMasks);
            ReadMasks(masks.Obj("headwear"), d.HeadwearMasks);

            var policy = root.Obj("hairPolicy");
            foreach (var k in policy.Keys) d.HairPolicy[k] = policy.Str(k);

            var fitted = root.Obj("merchantFittedHair");
            foreach (var hat in fitted.Keys)
            {
                var styles = fitted.Obj(hat);
                d.FittedHair[hat] = styles.Keys.ToDictionary(s => s, s => styles.Str(s));
            }

            var linked = root.Obj("outfitLinkedHeadwear");
            foreach (var hat in linked.Keys)
            {
                var e = linked.Obj(hat);
                d.OutfitLinkedHeadwear[hat] = e.Keys.Select(c => new KeyValuePair<string, int>(c, Convert.ToInt32(e[c]))).ToList();
            }

            var mil = root.Obj("militaryMaterials");
            ReadStringArrays(mil.Obj("metal"), d.MilitaryMetal, null);
            ReadStringArrays(mil.Obj("metalSource"), d.HelmetMetalSource, null);
            ReadStringArrays(mil.Obj("crestSource"), d.HelmetCrestSource, null);
            ReadIntArrays(mil.Obj("metalIndices"), d.HelmetMetalIndices);
            ReadIntArrays(mil.Obj("crestIndices"), d.HelmetCrestIndices);

            var layers = ((JsonObject)MiniJson.Parse(spriteIndexJson)).Obj("layers");
            foreach (var layer in layers.Keys) d.Layers[layer] = layers.Arr(layer).Cast<string>().ToList();

            return d;
        }

        private static void ReadStringArrays(JsonObject o, Dictionary<string, string[]> into, List<string> keys)
        {
            foreach (var k in o.Keys)
            {
                into[k] = o.Arr(k).Cast<string>().ToArray();
                keys?.Add(k);
            }
        }

        private static void ReadIntArrays(JsonObject o, Dictionary<string, int[]> into)
        {
            foreach (var k in o.Keys) into[k] = o.Arr(k).Select(Convert.ToInt32).ToArray();
        }

        private static void ReadMasks(JsonObject o, Dictionary<string, ColorMask> into)
        {
            foreach (var k in o.Keys)
            {
                var m = o.Obj(k);
                into[k] = new ColorMask { Material = m.Str("material"), Colors = m.Arr("colors").Cast<string>().ToArray() };
            }
        }

        public bool HasSprite(string layer, string name) => Layers.TryGetValue(layer, out var l) && l.Contains(name);

        public string FindPaletteColor(string material, string key)
        {
            if (material == null || !Palettes.TryGetValue(material, out var entries)) return null;
            foreach (var e in entries) if (e.Key == key) return e.Value;
            return null;
        }
    }
}
