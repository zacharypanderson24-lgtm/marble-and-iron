using System.Linq;
using MarbleIron.Editor;
using MarbleIron.Presentation;
using MarbleIron.Sim;
using MarbleIron.Sim.Terrain;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MarbleIron.Tests
{
    /// <summary>Work package 1.1 in Unity: terrain meshes and the scene wiring. Generator rules are tested in tests/dotnet.</summary>
    public class TerrainEditModeTests
    {
        [Test]
        public void UnityGeneratesTheSameMapAsDotnet()
        {
            // Same pinned hash as tests/dotnet TerrainTests.GeneratorOutputIsPinned: Unity's compiler and runtime agree.
            Assert.AreEqual(2685327915197490945UL, TerrainGenerator.Generate(42).ComputeHash());
        }

        [Test]
        public void ChunkMeshesCoverTheMap()
        {
            var map = TerrainGenerator.Generate(7);
            var mesh = TerrainMeshBuilder.BuildChunk(map, 2, 3);
            int tiles = TerrainMap.ChunkSize * TerrainMap.ChunkSize;
            Assert.AreEqual(tiles * TerrainMeshBuilder.VerticesPerTile, mesh.vertexCount);
            Assert.AreEqual(tiles * 6, mesh.triangles.Length);
            Assert.AreEqual(mesh.vertexCount, mesh.colors32.Length);
            var b = mesh.bounds;
            Assert.AreEqual(2 * 16, b.min.x, 1e-4); Assert.AreEqual(3 * 16 + 16, b.max.z, 1e-4);
            Object.DestroyImmediate(mesh);
        }

        [Test]
        public void ViewBuildsAndRebuildsTouchedChunks()
        {
            var go = new GameObject("test terrain");
            try
            {
                var view = go.AddComponent<TerrainView>();
                view.Configure(ProjectSetup.TerrainMaterial(), null);
                var map = TerrainGenerator.Generate(3);
                view.Show(map);
                Assert.AreEqual(map.ChunksX * map.ChunksY, view.ChunkCount);
                Assert.AreEqual(view.ChunkCount, go.GetComponentsInChildren<MeshRenderer>().Length);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void TerrainMaterialUsesTheTerrainShader()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(ProjectSetup.TerrainMaterialPath);
            Assert.IsNotNull(mat, "material asset exists");
            Assert.AreEqual(ProjectSetup.TerrainShader, mat.shader.name);
            Assert.IsTrue(mat.shader.isSupported, "shader compiles");
        }

        [Test]
        public void MainSceneHasAWiredTerrainView()
        {
            var scene = EditorSceneManager.OpenScene(ProjectSetup.MainScene, OpenSceneMode.Single);
            var view = scene.GetRootGameObjects().Select(r => r.GetComponent<TerrainView>()).FirstOrDefault(v => v != null);
            Assert.IsNotNull(view, "TerrainView in scene");
            var so = new SerializedObject(view);
            Assert.IsNotNull(so.FindProperty("game").objectReferenceValue, "wired to the game");
            Assert.IsNotNull(so.FindProperty("material").objectReferenceValue, "has the material");
            Assert.IsNotNull(so.FindProperty("viewCamera").objectReferenceValue, "has the camera");
        }
    }
}
