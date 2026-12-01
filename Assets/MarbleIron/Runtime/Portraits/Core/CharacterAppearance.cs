using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace MarbleIron.Portraits
{
    /// <summary>
    /// A character's portrait appearance. Uses the V63 identifiers unchanged and is stored
    /// separately from gameplay data. <see cref="Seed"/> and <see cref="WardrobeRevision"/>
    /// make generation deterministic: the same values always give the same portrait.
    /// </summary>
    [Serializable]
    public sealed class CharacterAppearance
    {
        public int Version = 63;
        public ulong Seed;
        public int WardrobeRevision;

        // Identity (rolled once, never changed by a job change).
        public string Skin = "peach";
        public string HairColor = "brown";
        public string Hair = "side_part";
        public string Brows = "straight";
        public string Eyes = "standard";
        public string Beard = "none";
        public string Face = "standard";

        // Age stage (young, adult, middle_aged, elderly, venerable). In game it is derived from age in years.
        public string Age = "young";

        // Wardrobe (follows the character's current role).
        public string Archetype = "aristocrat";
        public string Clothing = "patrician_toga";
        public string Headwear = "none";
        /// <summary>"original", a textile palette key, or a custom "#rrggbb" colour.</summary>
        public string ClothingColor = "original";
        /// <summary>Always "original" in V63: headwear colours follow the outfit automatically.</summary>
        public string HeadwearColor = "original";

        /// <summary>Unused by rendering; kept so V63 files round-trip.</summary>
        public string Climate = "temperate";

        public CharacterAppearance Clone() => (CharacterAppearance)MemberwiseClone();

        private static readonly Regex HexColor = new Regex("^#[0-9a-fA-F]{6}$");
        public static bool IsHexColor(string s) => s != null && HexColor.IsMatch(s);

        /// <summary>Stable key describing everything that affects the rendered pixels.</summary>
        public string RenderKey() => string.Join("|", new[]
        {
            Skin, HairColor, Hair, Brows, Eyes, Beard, Age, Archetype, Clothing, Headwear, ClothingColor, HeadwearColor
        });

        // ---- V63 JSON compatibility (the HTML's "Save JSON" / "Load JSON" format) ----

        public static CharacterAppearance FromV63Json(string json)
        {
            var o = (JsonObject)MiniJson.Parse(json);
            var a = new CharacterAppearance();
            string S(string key, string fallback) => o.Str(key) ?? fallback;
            a.Version = o["version"] is double v ? (int)v : 63;
            a.Age = S("age", a.Age);
            a.Archetype = S("archetype", a.Archetype);
            a.Climate = S("climate", a.Climate);
            a.Face = S("face", a.Face);
            a.Skin = S("skin", a.Skin);
            a.Hair = S("hair", a.Hair);
            a.HairColor = S("hair_color", a.HairColor);
            a.Brows = S("brows", a.Brows);
            a.Eyes = S("eyes", a.Eyes);
            a.Beard = S("beard", a.Beard);
            a.Clothing = S("clothing", a.Clothing);
            a.Headwear = S("headwear", a.Headwear);
            a.ClothingColor = S("clothing_color", a.ClothingColor);
            a.HeadwearColor = S("headwear_color", a.HeadwearColor);
            if (o.Str("seed") is string seed && ulong.TryParse(seed, out var parsed)) a.Seed = parsed;
            if (o["wardrobe_revision"] is double rev) a.WardrobeRevision = (int)rev;
            return a;
        }

        public string ToV63Json()
        {
            var o = new JsonObject();
            o["version"] = (double)Version;
            o["age"] = Age;
            o["archetype"] = Archetype;
            o["climate"] = Climate;
            o["face"] = Face;
            o["skin"] = Skin;
            o["hair"] = Hair;
            o["hair_color"] = HairColor;
            o["brows"] = Brows;
            o["eyes"] = Eyes;
            o["beard"] = Beard;
            o["clothing"] = Clothing;
            o["headwear"] = Headwear;
            o["clothing_color"] = ClothingColor;
            o["headwear_color"] = HeadwearColor;
            // Extra fields (ignored by the V63 HTML): stored as a string so 64-bit seeds survive JavaScript.
            o["seed"] = Seed.ToString();
            o["wardrobe_revision"] = (double)WardrobeRevision;
            return MiniJson.Serialize(o);
        }
    }

    /// <summary>V63 option lists and the V63 normalisation rules (normalizeState in the HTML).</summary>
    public sealed class AppearanceRules
    {
        public readonly PortraitData Data;
        public AppearanceRules(PortraitData data) { Data = data; }

        public IReadOnlyList<string> AvailableClothing(string archetype) =>
            Data.Roles.TryGetValue(archetype, out var list) ? list : Array.Empty<string>();

        public IReadOnlyList<string> AvailableHeadwear(string clothing) =>
            Data.Compat.TryGetValue(clothing, out var list) ? list : new[] { "none" };

        /// <summary>"original" followed by the outfit material's palette keys.</summary>
        public IReadOnlyList<string> AvailableClothingColors(string clothing)
        {
            var result = new List<string> { "original" };
            if (clothing == "none") return result;
            if (!Data.ClothingMasks.TryGetValue(clothing, out var mask) || mask.Colors == null || mask.Colors.Length == 0) return result;
            if (Data.Palettes.TryGetValue(mask.Material, out var entries))
                foreach (var e in entries) result.Add(e.Key);
            return result;
        }

        /// <summary>Returns a repaired copy, exactly as V63's normalizeState would leave it.</summary>
        public CharacterAppearance Normalize(CharacterAppearance input)
        {
            var a = input.Clone();
            a.Archetype = Ensure(a.Archetype, Data.RoleKeys);
            a.Climate = Ensure(a.Climate, Data.ClimateKeys);
            a.Eyes = Ensure(a.Eyes, Data.Eyes);
            a.Age = Ensure(a.Age, Data.Ages);
            a.Skin = Ensure(a.Skin, Data.SkinKeys);
            a.HairColor = Ensure(a.HairColor, Data.HairColorKeys);
            a.Clothing = Ensure(a.Clothing, AvailableClothing(a.Archetype));
            a.Headwear = Ensure(a.Headwear, AvailableHeadwear(a.Clothing));
            if (a.Hair == "swept") a.Hair = "side_part"; // legacy identifier
            a.Hair = Ensure(a.Hair, Data.Hairstyles);
            a.Brows = Ensure(a.Brows, Data.Brows);
            a.Beard = Ensure(a.Beard, Data.Beards);
            if (!CharacterAppearance.IsHexColor(a.ClothingColor))
                a.ClothingColor = Ensure(a.ClothingColor, AvailableClothingColors(a.Clothing));
            a.HeadwearColor = "original";
            return a;
        }

        private static string Ensure(string value, IReadOnlyList<string> options)
        {
            if (options == null || options.Count == 0) return value;
            foreach (var o in options) if (o == value) return value;
            return options[0];
        }
    }
}
