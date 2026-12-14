using MarbleIron.Presentation;
using MarbleIron.Sim;
using MarbleIron.Sim.Geography;
using MarbleIron.Sim.Terrain;
using NUnit.Framework;
using UnityEngine;

namespace MarbleIron.Tests
{
    /// <summary>The world map (D32) in Unity: same output as dotnet, and the map window's painting. Generator rules are tested in tests/dotnet.</summary>
    public class WorldMapEditModeTests
    {
        [Test]
        public void UnityGeneratesTheSameWorldMapAsDotnet()
        {
            // Same pinned hash as tests/dotnet WorldMapTests.WorldMapOutputIsPinned.
            Assert.AreEqual(9024442770834261478UL, WorldMapGenerator.Generate(42, TerrainLayout.River | TerrainLayout.Coast).ComputeHash());
        }

        [Test]
        public void NewWorldsHaveAWorldMap()
        {
            var world = WorldFactory.Create(3);
            Assert.IsNotNull(world.Map);
            Assert.IsNotNull(world.Map.PlayerRegion);
        }

        [Test]
        public void PainterFillsTheTextureForEveryLayer()
        {
            var world = WorldFactory.Create(5);
            var map = world.Map;
            foreach (WorldMapLayer layer in System.Enum.GetValues(typeof(WorldMapLayer)))
            {
                var px = WorldMapPainter.Paint(map, layer, WorldMapWindow.TextureScale, world.Politics);
                Assert.AreEqual(map.Width * map.Height * WorldMapWindow.TextureScale * WorldMapWindow.TextureScale, px.Length);
                // Bottom-up rows: the top-left cell (ocean in the west) is at the start of the last row.
                int s = WorldMapWindow.TextureScale, pw = map.Width * s;
                var corner = px[(map.Height * s - 2) * pw + 1];
                Assert.Greater(corner.b, corner.r, layer + ": the west edge is ocean blue");
                var tex = new Texture2D(pw, map.Height * s, TextureFormat.RGBA32, false);
                tex.SetPixels32(px);
                tex.Apply();
                Object.DestroyImmediate(tex);
            }
        }
    }
}
