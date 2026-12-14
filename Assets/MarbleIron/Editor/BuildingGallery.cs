using System.Collections.Generic;
using System.Linq;
using MarbleIron.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MarbleIron.Editor
{
    /// <summary>
    /// Dev tool: a scene with every imported building, field and tree laid out by group on a flat ground,
    /// lit like the game, with the player camera (drag, pinch or wheel, Q/E to turn). Not saved unless you save it.
    /// </summary>
    public static class BuildingGallery
    {
        [MenuItem("Marble & Iron/Dev/Building Gallery")]
        public static void Open()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            ProjectSetup.AddLighting();

            var models = AssetDatabase.FindAssets("t:GameObject", new[] { BuildingModelImporter.ModelsFolder })
                .Select(AssetDatabase.GUIDToAssetPath).Where(p => p.EndsWith(".mimesh")).OrderBy(p => p)
                .Select(p => AssetDatabase.LoadAssetAtPath<GameObject>(p)).Where(g => g != null).ToList();

            var root = new GameObject("Gallery");
            float z = 0f, width = 0f;
            foreach (var group in models.GroupBy(Group))
            {
                float x = 0f, rowDepth = 0f;
                foreach (var prefab in group)
                {
                    var b = prefab.GetComponent<MeshFilter>().sharedMesh.bounds;
                    float w = Mathf.Ceil(Mathf.Max(b.size.x, b.size.z) - 0.01f);
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
                    go.transform.position = new Vector3(x + w / 2f, 0f, z + w / 2f);
                    x += w + 1f; rowDepth = Mathf.Max(rowDepth, w);
                }
                width = Mathf.Max(width, x);
                z += rowDepth + 2f;
            }

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.position = new Vector3(width / 2f, -0.03f, z / 2f);
            ground.transform.localScale = new Vector3(width / 10f + 1f, 1f, z / 10f + 1f);
            var groundMat = new Material(Shader.Find("Standard")) { color = new Color(0.55f, 0.50f, 0.38f) };
            ground.GetComponent<Renderer>().sharedMaterial = groundMat;

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.10f, 0.12f, 0.16f);
            var ctl = camGo.AddComponent<CameraController>();
            ctl.JumpTo(new Vector3(6f, 0f, 4f), 6f);
            Selection.activeObject = root;
            Debug.Log($"Marble & Iron: gallery with {models.Count} models. Press Play, then drag to pan, wheel to zoom, Q/E to turn.");
        }

        private static string Group(GameObject g)
        {
            var parts = g.name.Split('_');
            return parts[0] == "tree" ? "tree" : parts[0] == "agr" && parts[1] == "field" ? "agr_field_" + parts[2] : parts[0] + "_" + parts[1] + "_" + parts[2];
        }
    }
}
