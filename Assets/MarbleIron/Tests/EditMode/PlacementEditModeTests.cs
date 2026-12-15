using System.IO;
using System.Linq;
using MarbleIron.Editor;
using MarbleIron.Presentation;
using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Terrain;
using NUnit.Framework;
using UnityEngine;

namespace MarbleIron.Tests
{
    /// <summary>Work package 1.4, first slice: the runtime catalogue, ground picking and showing placed buildings.</summary>
    public class PlacementEditModeTests
    {
        /// <summary>Models listed in catalog.json (counted, not hardcoded, so new art doesn't break the test).</summary>
        private static int CatalogJsonCount() =>
            File.ReadAllText(BuildingCatalogBuilder.CatalogJson).Split(new[] { "\"id\"" }, System.StringSplitOptions.None).Length - 1;

        [Test]
        public void CatalogueHasEveryModelAndRegistersThePlaceableOnes()
        {
            var catalog = BuildingCatalogBuilder.Rebuild();
            Assert.IsNotNull(catalog, "built");
            Assert.AreSame(catalog, BuildingCatalog.Load(), "loadable from Resources");
            int models = CatalogJsonCount();
            Assert.GreaterOrEqual(models, 141, "catalog.json read");
            Assert.AreEqual(models, catalog.Entries.Count, "every model");
            Assert.IsTrue(catalog.Entries.All(e => e.prefab != null && e.Mesh != null), "prefabs resolved");
            Assert.IsNotNull(catalog.Material, "shared material");

            var world = WorldFactory.Create(42);
            catalog.RegisterTypes(world.BuildingTypes);
            // Trees and ships (D41: ships are built at a shipyard and sail, never placed) are not placeable.
            int notPlaced = catalog.Entries.Count(e => e.category == BuildingCatalog.Vegetation || e.category == BuildingCatalog.Ships);
            Assert.AreEqual(models - notPlaced, world.BuildingTypes.Count, "trees and ships are not placeable");
            Assert.IsTrue(world.BuildingTypes.TryGet("civ_3x3_Forum", out var forum) && forum.Footprint == 3, "forum is 3×3");
        }

        /// <summary>D23: the art gives houses levels 1–4 and apartments levels 1–3 (level 4 apartments keep a level-3 model).</summary>
        [Test]
        public void HousingArtCoversTheLevels()
        {
            var world = WorldFactory.Create(42);
            BuildingCatalogBuilder.Rebuild().RegisterTypes(world.BuildingTypes);
            for (int level = 1; level <= 4; level++)
                Assert.IsTrue(world.BuildingTypes.All.Any(t => t.Density == HousingDensity.Low && t.Level == level), "houses level " + level);
            for (int level = 1; level <= 3; level++)
                Assert.IsTrue(world.BuildingTypes.All.Any(t => t.Density == HousingDensity.Dense && t.Level == level), "apartments level " + level);
            Assert.IsTrue(world.BuildingTypes.All.Any(t => t.Density == HousingDensity.Low && t.Level == 1 && t.Footprint == 1), "a 1×1 starter house");
        }

        [Test]
        public void PickingFindsTheTileUnderTheCursorOnHillsToo()
        {
            var go = new GameObject("pick camera");
            try
            {
                var cam = go.AddComponent<Camera>();
                cam.aspect = 16f / 9f;
                var map = TerrainGenerator.Generate(11);
                int tested = 0;
                for (int view = 0; view < 4; view++)
                    for (int y = 8; y < map.Height - 8; y += 13)
                        for (int x = 8; x < map.Width - 8; x += 11)
                        {
                            var centre = TerrainMeshBuilder.TileCentre(map, x, y);
                            IsoCamera.Place(cam, centre, 8f, IsoCamera.YawForView(view));
                            var screen = cam.WorldToScreenPoint(new Vector3(centre.x, GroundPick.HeightAt(map, centre.x, centre.z), centre.z));
                            Assert.IsTrue(GroundPick.ScreenToTile(cam, map, screen, out var tile), $"hit at {x},{y}");
                            // A tile nearer the camera can hide this one on a slope, but only a neighbour.
                            Assert.LessOrEqual(Mathf.Abs(tile.X - x) + Mathf.Abs(tile.Y - y), 2, $"view {view} tile {x},{y} picked {tile}");
                            if (tile.X == x && tile.Y == y) tested++;
                        }
                Assert.Greater(tested, 100, "most picks are exact");
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void FootprintCentresOnTheCursor()
        {
            Assert.AreEqual(new TileCoord(10, 20), BuildTool.OriginFor(new Vector3(10.4f, 0, 20.6f), 1));
            Assert.AreEqual(new TileCoord(10, 20), BuildTool.OriginFor(new Vector3(11.2f, 0, 20.9f), 2));
            Assert.AreEqual(new TileCoord(9, 19), BuildTool.OriginFor(new Vector3(10.5f, 0, 20.5f), 3));
            var p = BuildingsView.Placement(2, new TileCoord(10, 20), 2, 1, out var rot);
            Assert.AreEqual(new Vector3(11f, 2 * TerrainMeshBuilder.LevelHeight, 21f), p);
            Assert.AreEqual(90f, rot.eulerAngles.y, 0.01f);
            Assert.AreEqual("L3 LCourt", BuildTool.Pretty("res_2x2_L3_B_LCourt"));
            Assert.AreEqual("Field ripe 04", BuildTool.Pretty("agr_field_ripe_04"));
            // Walls, palisades and towers are drawn with the Walls tab (D36), so none of their pieces is on the Defence tab.
            Assert.IsFalse(BuildTool.ShowDefencePiece("def_1x1_Palisade_05"), "palisade pieces come from the Walls tab");
            Assert.IsFalse(BuildTool.ShowDefencePiece("def_1x1_WallTower_00"), "tower pieces come from the Walls tab");
            Assert.IsFalse(BuildTool.ShowDefencePiece("def_1x1_StoneTower_05"), "connected tower piece");
            Assert.IsFalse(BuildTool.ShowDefencePiece("def_1x1_Gatehouse"), "gatehouses come from the Walls tab");
            Assert.IsTrue(BuildTool.ShowDefencePiece("def_1x1_Watchtower"), "watchtower is placed alone");
            Assert.IsTrue(BuildTool.ShowDefencePiece("def_3x3_Principia"), "buildings show");
        }
    }
}
