using System.Collections.Generic;
using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Food;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Puts animals on pasture (D28): about one pasture tile in three shows the herd zoned there (the
    /// <c>agr_herd_*</c> props), turned and picked by the tile position so the pattern looks natural but never
    /// changes between runs. Herds are counted by pasture in the simulation, not simulated one by one; this is
    /// only the look. Read-only: follows the building and zone revisions.
    /// </summary>
    public sealed class HerdsView : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;
        [SerializeField] private BuildingCatalog catalog;

        private readonly Dictionary<int, (GameObject go, Livestock animal)> _shown = new Dictionary<int, (GameObject, Livestock)>();
        private readonly HashSet<int> _alive = new HashSet<int>();
        private readonly List<int> _gone = new List<int>();
        private int _buildingRev = -1, _zoneRev = -1;
        private World _world;

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
            if (catalog == null) catalog = BuildingCatalog.Load();
        }

        private void LateUpdate()
        {
            var world = game != null && game.Simulation != null ? game.Simulation.World : null;
            if (world != _world)
            {
                foreach (var s in _shown.Values) if (s.go != null) Destroy(s.go);
                _shown.Clear();
                _world = world;
                _buildingRev = _zoneRev = -1;
            }
            if (world?.Buildings == null || catalog == null) return;
            if (world.Buildings.Revision == _buildingRev && world.Zones.Revision == _zoneRev) return;
            _buildingRev = world.Buildings.Revision;
            _zoneRev = world.Zones.Revision;
            Sync(world);
        }

        private void Sync(World world)
        {
            _alive.Clear();
            foreach (var b in world.Buildings.All)
            {
                if (!Farmland.IsPasture(b.Type)) continue;
                int x = b.Origin.X, y = b.Origin.Y;
                uint h = Hash(x, y);
                if (h % 3 != 0) continue;
                var animal = world.Zones.LivestockAt(x, y);
                if (animal == Livestock.None) animal = Livestock.Chickens;
                _alive.Add(b.Id);
                if (_shown.TryGetValue(b.Id, out var s) && s.animal == animal) continue;
                if (s.go != null) Destroy(s.go);
                var entry = catalog.Find("agr_herd_" + animal);
                if (entry == null || entry.prefab == null) { _shown.Remove(b.Id); continue; }
                var go = Instantiate(entry.prefab, transform);
                go.name = $"Herd {animal} {x},{y}";
                go.transform.SetPositionAndRotation(BuildingsView.Placement(1, b.Origin, b.BaseHeight, (int)(h >> 4) & 3, out var rot), rot);
                _shown[b.Id] = (go, animal);
            }
            _gone.Clear();
            foreach (var id in _shown.Keys) if (!_alive.Contains(id)) _gone.Add(id);
            foreach (var id in _gone)
            {
                if (_shown[id].go != null) Destroy(_shown[id].go);
                _shown.Remove(id);
            }
        }

        private static uint Hash(int x, int y)
        {
            uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663);
            h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
            return h;
        }
    }
}
