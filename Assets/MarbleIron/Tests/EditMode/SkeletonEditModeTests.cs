using System.Linq;
using MarbleIron.Editor;
using MarbleIron.Presentation;
using MarbleIron.Sim;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MarbleIron.Tests
{
    /// <summary>Work package 1.0: the skeleton is wired up in Unity. Simulation rules are tested in tests/dotnet.</summary>
    public class SkeletonEditModeTests
    {
        [Test]
        public void EngineFreeAssembliesDoNotReferenceUnity()
        {
            foreach (var type in new[] { typeof(World), typeof(MarbleIron.Core.Pcg32), typeof(MarbleIron.Portraits.PortraitComposer) })
            {
                var refs = type.Assembly.GetReferencedAssemblies().Select(a => a.Name).ToArray();
                Assert.IsFalse(refs.Any(n => n.StartsWith("UnityEngine") || n.StartsWith("UnityEditor")),
                    type.Assembly.GetName().Name + " references " + string.Join(", ", refs));
            }
        }

        [Test]
        public void MainSceneIsInTheBuildAndWired()
        {
            Assert.IsTrue(EditorBuildSettings.scenes.Any(s => s.enabled && s.path == ProjectSetup.MainScene), "main scene in build settings");
            var scene = EditorSceneManager.OpenScene(ProjectSetup.MainScene, OpenSceneMode.Single);
            var roots = scene.GetRootGameObjects();
            var game = roots.Select(r => r.GetComponent<GameBootstrap>()).FirstOrDefault(c => c != null);
            Assert.IsNotNull(game, "GameBootstrap in scene");
            var overlay = new SerializedObject(game.GetComponent<DevOverlay>());
            Assert.AreSame(game, overlay.FindProperty("game").objectReferenceValue, "overlay wired to the game");
            Assert.IsNotNull(roots.Select(r => r.GetComponent<Camera>()).FirstOrDefault(c => c != null), "camera in scene");
        }

        [Test]
        public void PlayerSettingsAreLandscapeAndAndroidReady()
        {
            Assert.IsFalse(PlayerSettings.allowedAutorotateToPortrait);
            Assert.IsTrue(PlayerSettings.allowedAutorotateToLandscapeLeft);
            Assert.AreEqual(ProjectSetup.AndroidId, PlayerSettings.GetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android));
            Assert.AreEqual(ScriptingImplementation.IL2CPP, PlayerSettings.GetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android));
        }

        [Test]
        public void ClockDrivesTicks()
        {
            var sim = new Simulation(WorldFactory.Create(7));
            var clock = new SimClock();
            for (int frame = 0; frame < 300; frame++) // 5 s at 60 fps, Normal speed
            {
                int n = clock.Advance(1.0 / 60);
                for (int i = 0; i < n; i++) sim.Tick();
            }
            Assert.AreEqual(10, sim.World.Date.Day);
        }
    }
}
