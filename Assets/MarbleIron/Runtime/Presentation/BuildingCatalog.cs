using System;
using System.Collections.Generic;
using MarbleIron.Sim.Buildings;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Every imported model (buildings, fields, trees) with its footprint and category, so the game can
    /// place them at runtime. Built in the editor from <c>Art/Buildings/catalog.json</c> and the imported
    /// <c>.mimesh</c> prefabs (menu Marble &amp; Iron/Setup/Rebuild Building Catalog; also done automatically
    /// when missing). Lives in Resources so it ships in builds without a scene reference.
    /// </summary>
    [CreateAssetMenu(menuName = "Marble & Iron/Building Catalog")]
    public sealed class BuildingCatalog : ScriptableObject
    {
        public const string ResourceName = "BuildingCatalog";
        public const string Vegetation = "vegetation";

        [Serializable]
        public sealed class Entry
        {
            public string id;
            public string category;
            public int footprint = 1;
            public GameObject prefab;

            public Mesh Mesh
            {
                get
                {
                    if (prefab == null) return null;
                    var mf = prefab.GetComponent<MeshFilter>();
                    return mf != null ? mf.sharedMesh : null;
                }
            }
        }

        [SerializeField] private List<Entry> entries = new List<Entry>();
        [SerializeField] private Material material;

        public IReadOnlyList<Entry> Entries => entries;
        /// <summary>The shared building material (D21).</summary>
        public Material Material => material;

        private Dictionary<string, Entry> _byId;

        public Entry Find(string id)
        {
            if (_byId == null)
            {
                _byId = new Dictionary<string, Entry>(StringComparer.Ordinal);
                foreach (var e in entries) if (e != null && !string.IsNullOrEmpty(e.id)) _byId[e.id] = e;
            }
            return id != null && _byId.TryGetValue(id, out var entry) ? entry : null;
        }

        /// <summary>Ships (D41): drawn at harbours and on the world map, never placed.</summary>
        public const string Ships = "ship";

        /// <summary>True for models the player places (not trees or ships).</summary>
        public static bool IsPlaceable(Entry e) => e != null && e.prefab != null && e.category != Vegetation && e.category != Ships;

        /// <summary>Tells the simulation about every placeable model.</summary>
        public void RegisterTypes(BuildingTypes types)
        {
            foreach (var e in entries)
                if (IsPlaceable(e) && !types.TryGet(e.id, out _))
                    types.Register(new BuildingType(e.id, Mathf.Max(1, e.footprint), e.category));
        }

        /// <summary>The catalogue shipped in Resources, or null if it hasn't been built yet.</summary>
        public static BuildingCatalog Load() => Resources.Load<BuildingCatalog>(ResourceName);

        /// <summary>For the editor builder.</summary>
        public void Set(List<Entry> list, Material mat)
        {
            entries = list;
            material = mat;
            _byId = null;
        }

        private void OnValidate() => _byId = null;
    }
}
