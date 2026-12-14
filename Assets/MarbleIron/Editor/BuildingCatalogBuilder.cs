using System;
using System.Collections.Generic;
using System.IO;
using MarbleIron.Presentation;
using UnityEditor;
using UnityEngine;

namespace MarbleIron.Editor
{
    /// <summary>
    /// Builds <c>Resources/BuildingCatalog.asset</c> from <c>Art/Buildings/catalog.json</c> and the imported
    /// <c>.mimesh</c> prefabs, so the game can place the models at runtime. Runs by itself whenever models or the
    /// catalogue are (re)imported and before Play if the asset is missing; also on the menu and in ProjectSetup.
    /// </summary>
    public sealed class BuildingCatalogBuilder : AssetPostprocessor
    {
        public const string CatalogJson = "Assets/MarbleIron/Art/Buildings/catalog.json";
        public const string AssetPath = "Assets/MarbleIron/Resources/" + BuildingCatalog.ResourceName + ".asset";

        [Serializable] private sealed class JsonModel { public string id; public string category; public int footprint; }
        [Serializable] private sealed class JsonCatalog { public int version; public List<JsonModel> models; }

        private static bool _scheduled;

        [MenuItem("Marble & Iron/Setup/Rebuild Building Catalog")]
        public static void RebuildMenu()
        {
            var c = Rebuild();
            if (c != null) EditorGUIUtility.PingObject(c);
        }

        /// <summary>Creates or refreshes the catalogue asset. Returns null if the JSON is missing.</summary>
        public static BuildingCatalog Rebuild()
        {
            if (!File.Exists(CatalogJson))
            {
                Debug.LogWarning("Marble & Iron: " + CatalogJson + " not found; building catalogue not built");
                return null;
            }
            var json = JsonUtility.FromJson<JsonCatalog>(File.ReadAllText(CatalogJson));
            var entries = new List<BuildingCatalog.Entry>();
            int missing = 0;
            foreach (var m in json.models)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{BuildingModelImporter.ModelsFolder}/{m.id}.mimesh");
                if (prefab == null) { missing++; continue; }
                entries.Add(new BuildingCatalog.Entry { id = m.id, category = m.category, footprint = Mathf.Max(1, m.footprint), prefab = prefab });
            }
            var material = AssetDatabase.LoadAssetAtPath<Material>(BuildingModelImporter.MaterialPath);

            var catalog = AssetDatabase.LoadAssetAtPath<BuildingCatalog>(AssetPath);
            if (catalog == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(AssetPath));
                catalog = ScriptableObject.CreateInstance<BuildingCatalog>();
                catalog.Set(entries, material);
                AssetDatabase.CreateAsset(catalog, AssetPath);
            }
            else
            {
                catalog.Set(entries, material);
                EditorUtility.SetDirty(catalog);
            }
            AssetDatabase.SaveAssetIfDirty(catalog);
            Debug.Log($"Marble & Iron: building catalogue has {entries.Count} models" + (missing > 0 ? $" ({missing} in catalog.json not imported yet)" : ""));
            return catalog;
        }

        // Rebuild after models or the catalogue are imported (not during the import itself).
        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            bool relevant = false;
            foreach (var p in imported) if (p.EndsWith(".mimesh") || p == CatalogJson) { relevant = true; break; }
            if (!relevant) foreach (var p in deleted) if (p.EndsWith(".mimesh")) { relevant = true; break; }
            if (!relevant || _scheduled) return;
            _scheduled = true;
            EditorApplication.delayCall += () => { _scheduled = false; Rebuild(); };
        }

        [InitializeOnLoadMethod]
        private static void HookPlayMode()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingEditMode && AssetDatabase.LoadAssetAtPath<BuildingCatalog>(AssetPath) == null)
                    Rebuild();
            };
        }
    }
}
