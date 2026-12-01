using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MarbleIron.Core;
using MarbleIron.Portraits;

namespace MarbleIron.Tests
{
    /// <summary>Loads PNG sprites straight from the Unity Resources folder.</summary>
    public sealed class PngFolderSpriteSource : ISpriteSource
    {
        private readonly string _root;
        private readonly Dictionary<string, RgbaImage> _cache = new Dictionary<string, RgbaImage>();
        public PngFolderSpriteSource(string root) { _root = root; }

        public RgbaImage Get(string layer, string name)
        {
            string key = layer + "/" + name;
            if (!_cache.TryGetValue(key, out var img))
                _cache[key] = img = Load(Path.Combine(_root, layer, name + ".png"));
            return img;
        }

        public static RgbaImage Load(string path)
        {
            var (w, h, rgba) = Png.Decode(File.ReadAllBytes(path));
            return new RgbaImage(w, h, rgba);
        }
    }

    public static class Repo
    {
        public static readonly string Root = FindRoot();
        public static string V63 => Path.Combine(Root, "Assets/MarbleIron/Resources/Portraits/V63");
        public static string Goldens => Path.Combine(Root, "tests/goldens/portraits");

        private static string FindRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Assets", "MarbleIron"))) dir = dir.Parent;
            if (dir == null) throw new DirectoryNotFoundException("Repository root not found");
            return dir.FullName;
        }

        private static PortraitData _data;
        public static PortraitData Data => _data ??= PortraitData.Load(
            File.ReadAllText(Path.Combine(V63, "appearance_data.json")),
            File.ReadAllText(Path.Combine(V63, "sprite_index.json")));

        private static PortraitComposer _composer;
        public static PortraitComposer Composer => _composer ??= new PortraitComposer(Data, new PngFolderSpriteSource(V63));
    }

    public static class GoldenParityTests
    {
        /// <summary>Every golden rendered by the original V63 HTML must be reproduced byte for byte.</summary>
        [Test]
        public static void AllGoldensMatchV63Pixels()
        {
            var manifest = (JsonObject)MiniJson.Parse(File.ReadAllText(Path.Combine(Repo.Goldens, "manifest.json")));
            var failures = new List<string>();
            int count = 0;
            foreach (JsonObject c in manifest.Arr("cases"))
            {
                count++;
                string id = c.Str("id");
                var requested = CharacterAppearance.FromV63Json(MiniJson.Serialize(c.Obj("requested")));
                var expectedState = CharacterAppearance.FromV63Json(MiniJson.Serialize(c.Obj("normalized")));

                var normalized = Repo.Composer.Rules.Normalize(requested);
                if (normalized.RenderKey() != expectedState.RenderKey())
                {
                    failures.Add($"{id}: normalisation {normalized.RenderKey()} != V63 {expectedState.RenderKey()}");
                    continue;
                }

                var actual = Repo.Composer.Compose(requested, PortraitRenderOptions.Reference).Pixels;
                var golden = PngFolderSpriteSource.Load(Path.Combine(Repo.Goldens, id + ".png")).Pixels;
                int diffs = 0, first = -1;
                for (int i = 0; i < golden.Length; i++)
                    if (golden[i] != actual[i]) { diffs++; if (first < 0) first = i / 4; }
                if (diffs > 0) failures.Add($"{id}: {diffs} channel values differ, first at pixel ({first % 48},{first / 48})");
            }
            Assert.Equal(1310, count, "golden case count");
            Assert.That(failures.Count == 0, $"{failures.Count}/{count} goldens differ:\n      " + string.Join("\n      ", failures.Take(15)));
        }
    }

    public static class ComposerTests
    {
        [Test]
        public static void GameRenderHasTransparentBackground()
        {
            var img = Repo.Composer.Compose(new CharacterAppearance(), PortraitRenderOptions.Game);
            Assert.Equal((byte)0, img.Pixels[3], "top-left corner alpha");
            Assert.That(img.Pixels.Where((b, i) => i % 4 == 3).Any(a => a == 255), "portrait should not be empty");
        }

        [Test]
        public static void GameRenderMatchesReferenceInsideTheFrame()
        {
            // The in-game render is the reference render minus background and frame.
            var gen = new AppearanceGenerator(Repo.Data);
            for (ulong s = 1; s <= 50; s++)
            {
                var a = gen.Create(s);
                var game = Repo.Composer.Compose(a, PortraitRenderOptions.Game).Pixels;
                var reference = Repo.Composer.Compose(a, PortraitRenderOptions.Reference).Pixels;
                for (int y = 2; y < 46; y++)
                    for (int x = 2; x < 46; x++)
                    {
                        int i = (y * 48 + x) * 4;
                        if (game[i + 3] == 255)
                            Assert.That(game[i] == reference[i] && game[i + 1] == reference[i + 1] && game[i + 2] == reference[i + 2], $"seed {s} pixel ({x},{y})");
                    }
            }
        }

        [Test]
        public static void V63JsonRoundTrips()
        {
            var a = new AppearanceGenerator(Repo.Data).Create(987654321987654321UL);
            var b = CharacterAppearance.FromV63Json(a.ToV63Json());
            Assert.Equal(a.RenderKey(), b.RenderKey());
            Assert.Equal(a.Seed, b.Seed);
            Assert.Equal(a.WardrobeRevision, b.WardrobeRevision);
        }
    }

    public static class GeneratorTests
    {
        [Test]
        public static void SameSeedGivesSamePortrait()
        {
            var gen = new AppearanceGenerator(Repo.Data);
            for (ulong s = 1; s < 200; s++)
            {
                var a = gen.Create(s);
                var b = gen.Create(s);
                Assert.Equal(a.RenderKey(), b.RenderKey());
                Assert.That(Repo.Composer.Compose(a, PortraitRenderOptions.Game).Pixels
                    .SequenceEqual(Repo.Composer.Compose(b, PortraitRenderOptions.Game).Pixels), $"seed {s} pixels");
            }
        }

        [Test]
        public static void GeneratedAppearancesAreAlreadyValid()
        {
            var gen = new AppearanceGenerator(Repo.Data);
            var rules = new AppearanceRules(Repo.Data);
            for (ulong s = 1; s < 5000; s++)
            {
                var a = gen.Create(s);
                Assert.Equal(a.RenderKey(), rules.Normalize(a).RenderKey(), $"seed {s}");
                Repo.Composer.Compose(a, PortraitRenderOptions.Game); // must not throw (missing sprite etc.)
            }
        }

        [Test]
        public static void RoleChangeKeepsIdentity()
        {
            var gen = new AppearanceGenerator(Repo.Data);
            for (ulong s = 1; s < 500; s++)
            {
                var a = gen.Create(s, "merchant", "adult");
                var before = a.Clone();
                gen.AssignRole(a, "military");
                Assert.Equal("military", a.Archetype);
                Assert.That(Repo.Data.Roles["military"].Contains(a.Clothing), "military outfit");
                Assert.Equal((before.Skin, before.Hair, before.HairColor, before.Beard, before.Brows, before.Eyes, before.Age),
                             (a.Skin, a.Hair, a.HairColor, a.Beard, a.Brows, a.Eyes, a.Age), "identity");
                Assert.Equal(1, a.WardrobeRevision);
            }
        }

        [Test]
        public static void HeadwearProbabilitiesMatchV63()
        {
            var gen = new AppearanceGenerator(Repo.Data);
            const int n = 60000;
            var counts = new int[4];
            for (ulong s = 0; s < n; s++)
            {
                var a = gen.Create(StableHash.Mix(s), "military");
                counts[Array.IndexOf(Repo.Data.Compat[a.Clothing], a.Headwear)]++;
            }
            Assert.Near(0.5, counts[0] / (double)n, 0.01, "no headwear");
            for (int slot = 1; slot <= 3; slot++) Assert.Near(1 / 6.0, counts[slot] / (double)n, 0.01, $"hat option {slot}");
        }

        [Test]
        public static void ClothingColourProbabilitiesMatchV63()
        {
            var gen = new AppearanceGenerator(Repo.Data);
            const int n = 60000;
            int original = 0, custom = 0;
            for (ulong s = 0; s < n; s++)
            {
                var a = gen.Create(StableHash.Mix(s + 777));
                if (a.ClothingColor == "original") original++;
                else if (CharacterAppearance.IsHexColor(a.ClothingColor)) custom++;
            }
            Assert.Near(1 / 12.0, original / (double)n, 0.006, "original");
            Assert.Near(1 / 12.0, custom / (double)n, 0.006, "custom colour");
        }

        [Test]
        public static void AgeStageThresholds()
        {
            Assert.Equal("young", AgeStages.FromYears(18));
            Assert.Equal("adult", AgeStages.FromYears(25));
            Assert.Equal("middle_aged", AgeStages.FromYears(45));
            Assert.Equal("elderly", AgeStages.FromYears(60));
            Assert.Equal("venerable", AgeStages.FromYears(80));
        }
    }

    public static class CoreTests
    {
        [Test]
        public static void Pcg32MatchesReferenceImplementation()
        {
            // pcg32_srandom_r(&rng, 42u, 54u) from the PCG reference demo program.
            var rng = new Pcg32(42, 54);
            uint[] expected = { 0xa15c02b7, 0x7b47f409, 0xba1d3330, 0x83d2f293, 0xbfa4784b, 0xcbed606e };
            foreach (var e in expected) Assert.Equal(e, rng.NextUInt());
        }

        [Test]
        public static void JsRoundMatchesJavaScript()
        {
            Assert.Equal(3.0, PortraitColor.JsRound(2.5));
            Assert.Equal(-2.0, PortraitColor.JsRound(-2.5));
            Assert.Equal(0.0, PortraitColor.JsRound(0.49999999999999994));
            Assert.Equal(128.0, PortraitColor.JsRound(127.5));
        }
    }
}
