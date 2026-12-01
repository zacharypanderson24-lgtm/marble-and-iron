using System.Collections.Generic;
using System.Linq;
using MarbleIron.Core;

namespace MarbleIron.Portraits
{
    /// <summary>
    /// Deterministic version of V63's randomisation. Same probabilities as the HTML
    /// ("Random character" / "Random wardrobe"), but driven by the character's stored seed:
    ///  - archetype, skin, age stage, hair colour, hairstyle, beard, brows: uniform;
    ///  - outfit: uniform over the role's outfits;
    ///  - headwear: 50% none, otherwise uniform over the outfit's compatible hats (≈16.67% each);
    ///  - clothing colour: uniform over "original", the material palette and one random custom colour.
    /// V63 never randomises eyes (they keep the default) and always uses the standard face;
    /// <see cref="RandomizeEyes"/> is off by default to match.
    /// </summary>
    public sealed class AppearanceGenerator
    {
        private readonly PortraitData _data;
        private readonly AppearanceRules _rules;

        /// <summary>Not V63 behaviour. Pending design approval; off by default.</summary>
        public bool RandomizeEyes = false;

        public AppearanceGenerator(PortraitData data)
        {
            _data = data;
            _rules = new AppearanceRules(data);
        }

        /// <summary>Creates a new character appearance from a seed.</summary>
        /// <param name="archetype">The role to dress for, or null to pick one like V63.</param>
        /// <param name="ageStage">The age stage, or null to pick one like V63.</param>
        public CharacterAppearance Create(ulong seed, string archetype = null, string ageStage = null)
        {
            var rng = new Pcg32(seed, RandomStreams.PortraitIdentity);
            var a = new CharacterAppearance { Seed = seed, WardrobeRevision = 0 };
            a.Archetype = archetype ?? rng.Pick(_data.RoleKeys);
            a.Climate = rng.Pick(_data.ClimateKeys); // V63 rolls this too; it has no visual effect
            a.Skin = rng.Pick(_data.SkinKeys);
            a.Age = ageStage ?? rng.Pick(_data.Ages);
            a.HairColor = rng.Pick(_data.HairColorKeys);
            a.Hair = rng.Pick(_data.Hairstyles);
            a.Beard = rng.Pick(_data.Beards);
            a.Brows = rng.Pick(_data.Brows);
            a.Eyes = RandomizeEyes ? rng.Pick(_data.Eyes) : "standard";
            a.Face = "standard";
            RollWardrobe(a, a.Archetype, keepColor: false);
            return a;
        }

        /// <summary>
        /// Dresses the character for a new role (an appointment or job change). Identity fields
        /// (face, skin, hair, beard, brows, eyes) never change. Each call advances
        /// <see cref="CharacterAppearance.WardrobeRevision"/>, so the result is deterministic and stored.
        /// </summary>
        /// <param name="keepColor">Keep the current clothing colour when the new outfit accepts it.</param>
        public void AssignRole(CharacterAppearance a, string archetype, bool keepColor = true)
        {
            a.WardrobeRevision++;
            RollWardrobe(a, archetype, keepColor);
        }

        private void RollWardrobe(CharacterAppearance a, string archetype, bool keepColor)
        {
            var rng = new Pcg32(StableHash.Combine(a.Seed, (ulong)a.WardrobeRevision), RandomStreams.PortraitWardrobe);
            a.Archetype = archetype;
            a.Clothing = rng.Pick(_rules.AvailableClothing(archetype));

            var hats = _rules.AvailableHeadwear(a.Clothing).Where(h => h != "none").ToList();
            a.Headwear = hats.Count > 0 && rng.NextDouble() < 0.5 ? rng.Pick(hats) : "none";

            var colors = _rules.AvailableClothingColors(a.Clothing);
            bool keep = keepColor && (CharacterAppearance.IsHexColor(a.ClothingColor) || colors.Contains(a.ClothingColor));
            if (!keep)
            {
                var options = new List<string>(colors) { "custom_random" };
                string choice = rng.Pick(options);
                a.ClothingColor = choice == "custom_random" ? "#" + rng.NextInt(0x1000000).ToString("x6") : choice;
            }
            a.HeadwearColor = "original";
        }
    }

    /// <summary>Maps a character's age in years to a V63 age stage. Thresholds are PROVISIONAL.</summary>
    public static class AgeStages
    {
        public static int AdultFrom = 25, MiddleAgedFrom = 40, ElderlyFrom = 55, VenerableFrom = 70;

        public static string FromYears(int years)
        {
            if (years >= VenerableFrom) return "venerable";
            if (years >= ElderlyFrom) return "elderly";
            if (years >= MiddleAgedFrom) return "middle_aged";
            if (years >= AdultFrom) return "adult";
            return "young";
        }
    }
}
