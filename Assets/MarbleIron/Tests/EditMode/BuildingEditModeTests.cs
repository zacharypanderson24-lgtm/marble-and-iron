using System.Collections.Generic;
using System.IO;
using System.Linq;
using MarbleIron.Editor;
using MarbleIron.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace MarbleIron.Tests
{
    /// <summary>D21: the optimised 3D models, the shared atlas material and the triangle budget.</summary>
    public class BuildingEditModeTests
    {
        private const string CatalogPath = "Assets/MarbleIron/Art/Buildings/catalog.json";

        private static List<GameObject> Models() =>
            Directory.GetFiles(BuildingModelImporter.ModelsFolder, "*.mimesh").OrderBy(p => p)
                .Select(p => AssetDatabase.LoadAssetAtPath<GameObject>(p.Replace('\\', '/'))).ToList();

        [Test]
        public void EveryModelImportsWithTheSharedMaterial()
        {
            var models = Models();
            Assert.AreEqual(300, models.Count, "model count");
            var material = AssetDatabase.LoadAssetAtPath<Material>(BuildingModelImporter.MaterialPath);
            Assert.IsNotNull(material, "Buildings material");
            Assert.AreEqual("MarbleIron/BuildingAtlas", material.shader.name);
            Assert.IsTrue(material.shader.isSupported, "shader compiles");
            Assert.IsNotNull(material.mainTexture, "atlas assigned");
            foreach (var go in models)
            {
                Assert.IsNotNull(go, "imported");
                var mesh = go.GetComponent<MeshFilter>().sharedMesh;
                Assert.Greater(mesh.vertexCount, 0, go.name);
                Assert.AreSame(material, go.GetComponent<MeshRenderer>().sharedMaterial, go.name);
                var slots = new List<Vector4>();
                mesh.GetUVs(1, slots);
                Assert.AreEqual(mesh.vertexCount, slots.Count, go.name + " has atlas slots");
                Assert.IsTrue(slots.All(s => s.x >= 0 && s.y >= 0 && s.x + s.z <= 1.0001f && s.y + s.w <= 1.0001f), go.name + " slots inside the atlas");
            }
        }

        [Test]
        public void ModelsFitTheirFootprintAndBudget()
        {
            var catalog = (MarbleIron.Portraits.JsonObject)MarbleIron.Portraits.MiniJson.Parse(File.ReadAllText(CatalogPath));
            var entries = catalog.Arr("models").Cast<MarbleIron.Portraits.JsonObject>().ToList();
            Assert.AreEqual(300, entries.Count);
            foreach (var e in entries)
            {
                string id = e.Str("id");
                var go = AssetDatabase.LoadAssetAtPath<GameObject>($"{BuildingModelImporter.ModelsFolder}/{id}.mimesh");
                Assert.IsNotNull(go, id);
                var mesh = go.GetComponent<MeshFilter>().sharedMesh;
                int footprint = System.Convert.ToInt32(e["footprint"]);
                var b = mesh.bounds;
                // Tree canopies may overhang their tile a little.
                float overhang = id.StartsWith("tree_") ? 0.15f : 0.01f;
                Assert.LessOrEqual(Mathf.Max(b.size.x, b.size.z), footprint + overhang, id + " fits its footprint");
                // Mine pieces sit against a mountain face, and the walls' neighbour-mask pieces (def_1x1_*_00..15)
                // reach only toward their neighbours, so both are deliberately off-centre.
                bool mine = id.StartsWith("ind_") && id.Contains("Mine");
                bool wallPiece = id.StartsWith("def_") && !BuildTool.ShowDefencePiece(id);
                if (!mine && !wallPiece)
                {
                    Assert.AreEqual(0f, b.center.x, 0.2f, id + " centred");
                    Assert.AreEqual(0f, b.center.z, 0.2f, id + " centred");
                }
                Assert.Less(b.min.y, 0.05f, id + " stands on the ground");
                int triangles = (int)mesh.GetIndexCount(0) / 3;
                Assert.AreEqual(System.Convert.ToInt32(e["triangles"]), triangles, id + " matches the catalog");
                // Budget per tile: buildings and trees 4,000; a ripe wheat field (one tile of dense crop) 10,500.
                int budget = (id.StartsWith("agr_field") ? 10500 : 4000) * footprint * footprint;
                Assert.LessOrEqual(triangles, budget, id + " within budget");
            }
        }

        [Test]
        public void AtlasImportsLosslessWithPointFiltering()
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(BuildingAtlasImportRules.AtlasPath);
            Assert.IsNotNull(ti, "atlas exists");
            Assert.AreEqual(FilterMode.Point, ti.filterMode);
            Assert.AreEqual(TextureImporterCompression.Uncompressed, ti.textureCompression);
            Assert.IsTrue(ti.mipmapEnabled);
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(BuildingAtlasImportRules.AtlasPath);
            Assert.AreEqual(1024, tex.width);
        }

        [Test]
        public void MalformedModelFilesAreRejected()
        {
            Assert.Throws<System.IO.InvalidDataException>(() =>
            {
                using (var ms = new MemoryStream())
                {
                    using (var gz = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionMode.Compress, true))
                        gz.Write(new byte[] { (byte)'N', (byte)'O', (byte)'P', (byte)'E', 0, 0, 0, 0 }, 0, 8);
                    BuildingModelImporter.Read(ms.ToArray(), "bad");
                }
            });
        }
    }
}
