using System.Collections.Generic;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Terrain;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Shows every building in the world as an instance of its imported model. Read-only: it follows
    /// <see cref="BuildingRegistry.Revision"/> and never changes the simulation.
    /// </summary>
    public sealed class BuildingsView : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;
        [SerializeField] private BuildingCatalog catalog;

        private readonly Dictionary<int, GameObject> _shown = new Dictionary<int, GameObject>();
        private readonly HashSet<int> _alive = new HashSet<int>();
        private readonly List<int> _gone = new List<int>();
        private int _revision = -1;
        private BuildingRegistry _registry;

        public int ShownCount => _shown.Count;

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
            if (catalog == null) catalog = BuildingCatalog.Load();
        }

        private void LateUpdate()
        {
            var registry = game != null ? game.Simulation?.World.Buildings : null;
            if (registry != _registry)
            {
                // A new world: drop the old world's buildings.
                foreach (var go in _shown.Values) if (go != null) Destroy(go);
                _shown.Clear();
                _registry = registry;
                _revision = -1;
            }
            if (registry == null || registry.Revision == _revision) return;
            _revision = registry.Revision;
            Sync(registry, game.Simulation.World.Terrain);
        }

        private void Sync(BuildingRegistry registry, TerrainMap map)
        {
            _alive.Clear();
            foreach (var b in registry.All)
            {
                _alive.Add(b.Id);
                if (!_shown.ContainsKey(b.Id)) _shown.Add(b.Id, Create(b));
            }
            _gone.Clear();
            foreach (var id in _shown.Keys) if (!_alive.Contains(id)) _gone.Add(id);
            foreach (var id in _gone)
            {
                if (_shown[id] != null) Destroy(_shown[id]);
                _shown.Remove(id);
            }
        }

        private GameObject Create(Building b)
        {
            var entry = catalog != null ? catalog.Find(b.Type.Id) : null;
            GameObject go;
            if (entry != null && entry.prefab != null) go = Instantiate(entry.prefab, transform);
            else
            {
                // No model (catalogue missing or out of date): a plain block so the building still shows.
                go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.transform.SetParent(transform, false);
                go.transform.localScale = new Vector3(b.Footprint * 0.9f, 0.5f, b.Footprint * 0.9f);
            }
            go.name = $"{b.Type.Id} #{b.Id}";
            go.transform.SetPositionAndRotation(Placement(b.Footprint, b.Origin, b.BaseHeight, b.Rotation, out var rot), rot);
            return go;
        }

        /// <summary>Where a model with this footprint stands: the footprint centre, on its base height.</summary>
        public static Vector3 Placement(int footprint, TileCoord origin, int baseHeight, int rotation, out Quaternion rot)
        {
            rot = Quaternion.Euler(0f, 90f * rotation, 0f);
            return new Vector3(origin.X + footprint * 0.5f, baseHeight * TerrainMeshBuilder.LevelHeight, origin.Y + footprint * 0.5f);
        }
    }
}
