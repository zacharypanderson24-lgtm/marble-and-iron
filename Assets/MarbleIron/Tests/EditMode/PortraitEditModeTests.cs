using MarbleIron.Editor;
using MarbleIron.Portraits;
using MarbleIron.Portraits.Unity;
using NUnit.Framework;
using UnityEditor;

namespace MarbleIron.Tests
{
    /// <summary>
    /// Unity-side portrait tests (Window → General → Test Runner → EditMode).
    /// The engine-free logic is also covered by tests/dotnet, which runs without Unity.
    /// </summary>
    public class PortraitEditModeTests
    {
        [Test]
        public void SpriteImportSettingsAreLossless()
        {
            var guids = AssetDatabase.FindAssets("t:Texture2D", new[] { PortraitImportRules.Folder.TrimEnd('/') });
            Assert.AreEqual(154, guids.Length, "V63 package has 154 sprites");
            foreach (var guid in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var problem = PortraitImportRules.Problem((TextureImporter)AssetImporter.GetAtPath(path));
                Assert.IsNull(problem, path + ": " + problem);
            }
        }

        [Test]
        public void UnityRenderMatchesAllV63Goldens()
        {
            var result = PortraitParityCheck.Run();
            Assert.IsTrue(result.Passed, result.ToString());
        }

        [Test]
        public void CacheReturnsSameTextureForSameAppearance()
        {
            PortraitLibrary.Reset();
            var a = PortraitLibrary.Generator.Create(42, "diplomat", "adult");
            var t1 = PortraitLibrary.Cache.Get(a);
            var t2 = PortraitLibrary.Cache.Get(a.Clone());
            Assert.AreSame(t1, t2);
            Assert.AreEqual(UnityEngine.FilterMode.Point, t1.filterMode);
            Assert.AreEqual(1, t1.mipmapCount);
            Assert.AreEqual(48, t1.width);
        }

        [Test]
        public void SaveLoadKeepsPortraitIdentical()
        {
            PortraitLibrary.Reset();
            var a = PortraitLibrary.Generator.Create(1234567, "merchant", "middle_aged");
            PortraitLibrary.Generator.AssignRole(a, "military");
            var loaded = CharacterAppearance.FromV63Json(a.ToV63Json());
            var p1 = PortraitLibrary.Composer.Compose(a, PortraitRenderOptions.Game).Pixels;
            var p2 = PortraitLibrary.Composer.Compose(loaded, PortraitRenderOptions.Game).Pixels;
            CollectionAssert.AreEqual(p1, p2);
        }
    }
}
