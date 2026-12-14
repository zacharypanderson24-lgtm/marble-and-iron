# Character portraits (V63)

Full spec: the Milestone Zero doc, tab **Portrait system (V63)**.

## Status

**Done and verified.** The C# composer (`MI.Portraits.Core`) reproduces all **1,310** reference portraits rendered by the original `reference/v63/roman_character_creator_v63.html`, byte for byte. Coverage: every outfit × compatible headwear × hairstyle, every skin × age stage, every hair colour × beard, every outfit × textile colour × headwear, custom hex colours, and V63's normalisation of invalid or legacy values.

## Using it in game

```csharp
using MarbleIron.Portraits;
using MarbleIron.Portraits.Unity;

// New character: identity and wardrobe come from the stored seed.
CharacterAppearance look = PortraitLibrary.Generator.Create(seed, "military", AgeStages.FromYears(34));

// Appointed governor: new clothes, same face.
PortraitLibrary.Generator.AssignRole(look, "aristocrat");

// Show it (cached; composed once).
rawImage.texture = PortraitLibrary.Cache.Get(look);
// or add a PortraitImage component and call Show(look).

// Save/load (V63-compatible JSON, plus seed and wardrobe revision).
string json = look.ToV63Json();
CharacterAppearance loaded = CharacterAppearance.FromV63Json(json);
```

Keep `CharacterAppearance` with the character's save data, separate from gameplay stats. As the character ages, set `look.Age = AgeStages.FromYears(years)`.

In game (D42) the simulation's `Character` stores only the appearance seed, its background archetype, the archetype it dresses as and a wardrobe revision; `Character.Appearance(generator, day)` rebuilds the V63 appearance from those, and `CourtWindow` caches the composed texture per character until the clothes or age stage change.

## Behaviour notes

- The in-game render has a transparent background and no frame; the UI draws the frame. The reference render (`PortraitRenderOptions.Reference`) adds V63's background and frame, for parity tests.
- Sprites must stay lossless: `PortraitImportRules` forces Read/Write, Point filter, no mipmaps, uncompressed RGBA32 on every platform. The EditMode test `SpriteImportSettingsAreLossless` checks it.
- V63 quirks reproduced on purpose (see DECISIONS.md D7, D8): the jeweled diadem's red gem tones follow the outfit, and eyes are not randomised.
- V63 code paths that nothing reaches (selective hat occlusion, regional/all_styles archetypes, climate pools) are not ported.

## Regenerating the goldens

Only needed if the reference HTML changes (it shouldn't): `cd tools/golden && npm install && node export_goldens.mjs --chrome "<path to chrome>"`.
