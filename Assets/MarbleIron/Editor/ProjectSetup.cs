using MarbleIron.Presentation;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MarbleIron.Editor
{
    /// <summary>
    /// Applies the project's player settings and (re)creates the main scene. Idempotent: run it again
    /// after changing anything here. Batch mode: -executeMethod MarbleIron.Editor.ProjectSetup.Run
    /// </summary>
    public static class ProjectSetup
    {
        public const string MainScene = "Assets/MarbleIron/Scenes/Main.unity";
        /// <summary>PROVISIONAL: change before the first store upload; it cannot change afterwards.</summary>
        public const string AndroidId = "com.marbleiron.game";

        [MenuItem("Marble & Iron/Setup/Apply Project Settings and Rebuild Main Scene")]
        public static void Run()
        {
            ApplyPlayerSettings();
            CreateMainScene();
            AssetDatabase.SaveAssets();
            Debug.Log("Marble & Iron: project setup applied");
        }

        public static void ApplyPlayerSettings()
        {
            PlayerSettings.companyName = "MarbleIron";
            PlayerSettings.productName = "Marble & Iron";
            PlayerSettings.bundleVersion = "0.1.0";

            // D1: landscape (PROVISIONAL), both landscape directions.
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.runInBackground = false;

            var android = NamedBuildTarget.Android;
            PlayerSettings.SetApplicationIdentifier(android, AndroidId);
            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
        }

        public static void CreateMainScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cameraGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = cameraGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.10f, 0.12f, 0.16f);
            cam.nearClipPlane = -1000f;
            cam.farClipPlane = 1000f;
            cameraGo.transform.position = new Vector3(0, 0, -10);

            var gameGo = new GameObject("Game");
            var game = gameGo.AddComponent<GameBootstrap>();
            var overlay = gameGo.AddComponent<DevOverlay>();
            SetRef(overlay, "game", game);

            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(MainScene));
            EditorSceneManager.SaveScene(scene, MainScene);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(MainScene, true) };
        }

        private static void SetRef(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null) throw new System.MissingFieldException(target.GetType().Name, field);
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
