using System.Linq;
using MarbleIron.Editor;
using MarbleIron.Presentation;
using MarbleIron.Sim.Terrain;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MarbleIron.Tests
{
    /// <summary>Work package 1.2: the projection and the player camera.</summary>
    public class CameraEditModeTests
    {
        private GameObject _go;
        private CameraController _ctl;
        private TerrainMap _map;

        [SetUp]
        public void SetUp()
        {
            _go = new GameObject("test camera");
            var cam = _go.AddComponent<Camera>();
            cam.aspect = 16f / 9f;
            _ctl = _go.AddComponent<CameraController>();
            _map = TerrainGenerator.Generate(11);
            _ctl.SetMap(_map);
            _ctl.JumpTo(TerrainMeshBuilder.TileCentre(_map, 64, 64), 10f);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_go);

        [Test]
        public void FourPresetViewsAreQuarterTurns()
        {
            Assert.AreEqual(45f, IsoCamera.YawForView(0));
            Assert.AreEqual(135f, IsoCamera.YawForView(1));
            Assert.AreEqual(225f, IsoCamera.YawForView(2));
            Assert.AreEqual(315f, IsoCamera.YawForView(3));
            Assert.AreEqual(45f, IsoCamera.YawForView(4));
            Assert.AreEqual(315f, IsoCamera.YawForView(-1));
        }

        [Test]
        public void TileShowsAsThe128By83DiamondOfTheArt()
        {
            // Orthographic: a point's place on screen is its x, y in camera space.
            var cam = _go.GetComponent<Camera>();
            for (int view = 0; view < 4; view++)
            {
                IsoCamera.Place(cam, Vector3.zero, 10f, IsoCamera.YawForView(view));
                var corners = new[] { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 0, 1), new Vector3(1, 0, 1) }
                    .Select(p => (Vector2)cam.transform.InverseTransformPoint(p)).ToArray();
                float w = corners.Max(c => c.x) - corners.Min(c => c.x);
                float h = corners.Max(c => c.y) - corners.Min(c => c.y);
                Assert.AreEqual(83f / 128f, h / w, 0.001f, $"view {view}");
            }
        }

        [Test]
        public void FourTurnsComeBackToTheSameView()
        {
            var rotation = _go.transform.rotation;
            var focus = _ctl.Focus;
            for (int i = 0; i < 4; i++) _ctl.Turn(1, animate: false);
            Assert.AreEqual(0, _ctl.View);
            Assert.Less(Quaternion.Angle(rotation, _go.transform.rotation), 0.01f);
            Assert.Less(Vector3.Distance(focus, _ctl.Focus), 0.05f);
            _ctl.Turn(-1, animate: false);
            Assert.AreEqual(3, _ctl.View);
            Assert.AreEqual(IsoCamera.YawForView(3), _go.transform.eulerAngles.y, 0.01f);
        }

        [Test]
        public void TurningPivotsOnTheGroundAtTheScreenCentre()
        {
            var centre = new Vector2(0.5f, 0.5f);
            Assert.IsTrue(_ctl.ViewportToGround(centre, out var before));
            _ctl.Turn(1, animate: false);
            Assert.IsTrue(_ctl.ViewportToGround(centre, out var after));
            Assert.Less(Vector2.Distance(new Vector2(before.x, before.z), new Vector2(after.x, after.z)), 0.05f);
        }

        [Test]
        public void PanKeepsTheGroundUnderTheFinger()
        {
            var from = new Vector2(0.4f, 0.4f);
            var to = new Vector2(0.6f, 0.55f);
            Assert.IsTrue(_ctl.ViewportToGround(from, out var grabbed));
            _ctl.Pan(from, to);
            Assert.IsTrue(_ctl.ViewportToGround(to, out var underFinger));
            Assert.Less(Vector3.Distance(grabbed, underFinger), 0.01f);
        }

        [Test]
        public void ZoomKeepsTheGroundUnderThePinchStill()
        {
            var at = new Vector2(0.3f, 0.7f);
            Assert.IsTrue(_ctl.ViewportToGround(at, out var before));
            _ctl.ZoomAbout(0.5f, at);
            Assert.AreEqual(5f, _ctl.Size, 0.001f);
            Assert.IsTrue(_ctl.ViewportToGround(at, out var after));
            Assert.Less(Vector3.Distance(before, after), 0.01f);
        }

        [Test]
        public void ZoomAndFocusStayWithinLimits()
        {
            _ctl.ZoomAbout(0.0001f, new Vector2(0.5f, 0.5f));
            Assert.AreEqual(_ctl.MinSize, _ctl.Size, 0.001f);
            _ctl.ZoomAbout(10000f, new Vector2(0.5f, 0.5f));
            Assert.AreEqual(_ctl.MaxSize, _ctl.Size, 0.001f);
            _ctl.JumpTo(new Vector3(-50f, 0f, 5000f), 10f);
            Assert.AreEqual(0f, _ctl.Focus.x, 1e-4f);
            Assert.AreEqual(_map.Height, _ctl.Focus.z, 1e-4f);
        }

        [Test]
        public void MainSceneCameraHasTheController()
        {
            var scene = EditorSceneManager.OpenScene(ProjectSetup.MainScene, OpenSceneMode.Single);
            var cam = scene.GetRootGameObjects().Select(r => r.GetComponent<Camera>()).FirstOrDefault(c => c != null);
            Assert.IsNotNull(cam, "camera in scene");
            Assert.IsNotNull(cam.GetComponent<CameraController>(), "run Marble & Iron > Setup to add the controller");
        }
    }
}
