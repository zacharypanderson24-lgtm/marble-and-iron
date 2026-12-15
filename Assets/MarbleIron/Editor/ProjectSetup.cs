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
            BuildingCatalogBuilder.Rebuild();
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

            // Real-time shadows from the sun (D21). The orthographic camera sits 200 units back, so the
            // shadow distance has to reach past it. PROVISIONAL until the phone benchmark.
            int level = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.shadowDistance = 350f;
                QualitySettings.shadowProjection = ShadowProjection.StableFit;
            }
            QualitySettings.SetQualityLevel(level, false);
        }

        /// <summary>
        /// The sun and ambient light. The sun comes from the same direction as in the art's reference renders,
        /// and the sun/ambient balance matches their shading (about 0.7 ambient, 0.35 direct).
        /// </summary>
        public static Light AddLighting()
        {
            var go = new GameObject("Sun");
            var light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.97f, 0.90f);
            light.intensity = 0.45f;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.6f;
            go.transform.rotation = Quaternion.LookRotation(new Vector3(0.63f, -0.73f, -0.27f));
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.70f, 0.70f, 0.72f);
            RenderSettings.skybox = null;
            return light;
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
            IsoCamera.Frame(cam, Vector3.zero, 12f);
            cameraGo.AddComponent<CameraController>();   // 1.2: pan, pinch, four preset views

            AddLighting();

            var gameGo = new GameObject("Game");
            var game = gameGo.AddComponent<GameBootstrap>();
            var overlay = gameGo.AddComponent<DevOverlay>();
            SetRef(overlay, "game", game);

            var terrainGo = new GameObject("Terrain");
            var terrain = terrainGo.AddComponent<TerrainView>();
            SetRef(terrain, "game", game);
            SetRef(terrain, "material", TerrainMaterial());
            SetRef(terrain, "viewCamera", cam);
            SetRef(overlay, "terrain", terrain);

            // 1.4: the town and the forest from the imported models, and the build bar.
            var catalog = AssetDatabase.LoadAssetAtPath<BuildingCatalog>(BuildingCatalogBuilder.AssetPath);
            if (catalog != null) SetRef(game, "catalog", catalog);
            var buildings = new GameObject("Buildings").AddComponent<BuildingsView>();
            SetRef(buildings, "game", game);
            if (catalog != null) SetRef(buildings, "catalog", catalog);
            var trees = new GameObject("Trees").AddComponent<TreesView>();
            SetRef(trees, "game", game);
            SetRef(trees, "viewCamera", cam);
            if (catalog != null) SetRef(trees, "catalog", catalog);
            // D23: zoned land and the zoning brush (the build bar's Zoning tab drives it).
            var zones = new GameObject("Zones").AddComponent<ZonesView>();
            SetRef(zones, "game", game);
            SetRef(zones, "material", TerrainMaterial());
            var zoneTool = gameGo.AddComponent<ZoneTool>();
            SetRef(zoneTool, "game", game);
            SetRef(zoneTool, "viewCamera", cam);
            SetRef(zoneTool, "outlineMaterial", TerrainMaterial());
            // 1.3: roads and the road brush (the build bar's Roads tab drives it).
            var roads = new GameObject("Roads").AddComponent<RoadsView>();
            SetRef(roads, "game", game);
            SetRef(roads, "material", RoadMaterial());
            var roadTool = gameGo.AddComponent<RoadTool>();
            SetRef(roadTool, "game", game);
            SetRef(roadTool, "viewCamera", cam);
            SetRef(roadTool, "outlineMaterial", TerrainMaterial());
            var tool = gameGo.AddComponent<BuildTool>();
            SetRef(tool, "zoneTool", zoneTool);
            SetRef(tool, "roadTool", roadTool);
            SetRef(tool, "game", game);
            SetRef(tool, "viewCamera", cam);
            SetRef(tool, "outlineMaterial", TerrainMaterial());
            // The main menu: new world, typed seed, resume.
            var menu = gameGo.AddComponent<MainMenu>();
            SetRef(menu, "game", game);
            // 1.5: the population window (graph, classes, housing demand).
            var population = gameGo.AddComponent<PopulationWindow>();
            SetRef(population, "game", game);
            // D33/D34: the army window (formations, tech tree, siege train).
            var army = gameGo.AddComponent<ArmyWindow>();
            SetRef(army, "game", game);
            // D36/D37: walls (brush and view) and battles (view and screen).
            var wallTool = gameGo.AddComponent<WallTool>();
            SetRef(wallTool, "game", game);
            SetRef(wallTool, "viewCamera", cam);
            SetRef(wallTool, "outlineMaterial", TerrainMaterial());
            SetRef(tool, "wallTool", wallTool);
            var wallsView = new GameObject("Walls").AddComponent<WallsView>();
            SetRef(wallsView, "game", game);
            if (catalog != null) SetRef(wallsView, "catalog", catalog);
            var battleView = new GameObject("Battle").AddComponent<BattleView>();
            SetRef(battleView, "game", game);
            SetRef(battleView, "material", TerrainMaterial());
            var battleWindow = gameGo.AddComponent<BattleWindow>();
            SetRef(battleWindow, "game", game);
            SetRef(battleWindow, "viewCamera", cam);
            // D45: ground the besiegers hold, and the siege strip.
            var controlView = new GameObject("Control").AddComponent<ControlView>();
            SetRef(controlView, "game", game);
            SetRef(controlView, "material", TerrainMaterial());
            SetRef(gameGo.AddComponent<SiegeBar>(), "game", game);
            if (catalog != null) SetRef(tool, "catalog", catalog);

            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(MainScene));
            EditorSceneManager.SaveScene(scene, MainScene);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(MainScene, true) };
        }

        public const string TerrainMaterialPath = "Assets/MarbleIron/Art/Materials/Terrain.mat";
        public const string TerrainShader = "MarbleIron/TerrainVertexColor";

        /// <summary>The terrain material asset, created if missing. Referenced by the scene, so its shader ships in builds.</summary>
        public static Material TerrainMaterial()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(TerrainMaterialPath);
            if (mat != null) return mat;
            var shader = Shader.Find(TerrainShader);
            if (shader == null) throw new System.InvalidOperationException("Shader not found: " + TerrainShader);
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(TerrainMaterialPath));
            mat = new Material(shader) { name = "Terrain" };
            AssetDatabase.CreateAsset(mat, TerrainMaterialPath);
            return mat;
        }

        public const string RoadMaterialPath = "Assets/MarbleIron/Art/Materials/Roads.mat";

        /// <summary>The road material asset (MarbleIron/Road with Road_Dirt and Road_Ford), created if missing.</summary>
        public static Material RoadMaterial()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(RoadMaterialPath);
            if (mat != null) return mat;
            var shader = Shader.Find(RoadsView.ShaderName);
            if (shader == null) throw new System.InvalidOperationException("Shader not found: " + RoadsView.ShaderName);
            mat = new Material(shader) { name = "Roads" };
            mat.SetTexture("_Dirt", AssetDatabase.LoadAssetAtPath<Texture2D>(GroundTextureImportRules.Folder + "Road_Dirt.png"));
            mat.SetTexture("_Ford", AssetDatabase.LoadAssetAtPath<Texture2D>(GroundTextureImportRules.Folder + "Road_Ford.png"));
            AssetDatabase.CreateAsset(mat, RoadMaterialPath);
            return mat;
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
