using System.Collections.Generic;
using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Terrain;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Shows the fortifications (D36): each wall tile as the model that joins its neighbours (the 16 mask pieces of
    /// palisade, stone wall, rampart, ditch and towers; gatehouses turned across their wall). During a battle it
    /// follows the battle's own wall state, so a gate battered in or a breach shows at once: a fallen piece sinks
    /// to a low heap of rubble. Read-only.
    /// </summary>
    public sealed class WallsView : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;
        [SerializeField] private BuildingCatalog catalog;

        private sealed class Shown { public GameObject Go; public string Id; public int Rotation; public bool Fallen; }

        private readonly Dictionary<int, Shown> _shown = new Dictionary<int, Shown>();
        private readonly List<int> _gone = new List<int>();
        private readonly List<int> _tiles = new List<int>();
        private World _world;
        private int _wallRevision = -1, _battleRevision = -1;
        private object _battle;

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
            if (catalog == null) catalog = BuildingCatalog.Load();
        }

        private void LateUpdate()
        {
            var world = game != null ? game.Shown : null;
            var home = game != null ? game.Simulation?.World : null;
            if (world != _world)
            {
                foreach (var s in _shown.Values) if (s.Go != null) Destroy(s.Go);
                _shown.Clear();
                _world = world;
                _wallRevision = _battleRevision = -1;
            }
            if (world?.Walls == null) return;
            var battle = home?.Battle;
            int br = battle != null ? battle.Revision : -1;
            if (world.Walls.Revision == _wallRevision && br == _battleRevision && battle == _battle) return;
            if (world.Walls.Revision != _wallRevision) Scan(world);   // the full map only when walls change, not every battle step
            _wallRevision = world.Walls.Revision;
            _battleRevision = br;
            _battle = battle;
            Sync(world);
        }

        private void Sync(World world)
        {
            var walls = world.Walls;
            var map = world.Terrain;
            var battle = game.Simulation?.World.Battle;
            var alive = new HashSet<int>();
            foreach (int key in _tiles)
                {
                    int x = key % map.Width, y = key / map.Width;
                    alive.Add(key);
                    string id = walls.ModelId(x, y, out int rot);
                    bool fallen = battle != null && battle.InField(x, y)
                        ? WallMap.IsBarrier(walls.At(x, y)) && battle.WallHp(x, y) <= 0
                        : walls.IsBreached(x, y);
                    if (_shown.TryGetValue(key, out var s) && s.Id == id && s.Rotation == rot && s.Fallen == fallen) continue;
                    if (s != null && s.Go != null) Destroy(s.Go);
                    _shown[key] = new Shown { Go = Create(map, x, y, id, rot, fallen), Id = id, Rotation = rot, Fallen = fallen };
                }
            _gone.Clear();
            foreach (var k in _shown.Keys) if (!alive.Contains(k)) _gone.Add(k);
            foreach (var k in _gone)
            {
                if (_shown[k].Go != null) Destroy(_shown[k].Go);
                _shown.Remove(k);
            }
        }

        private void Scan(World world)
        {
            _tiles.Clear();
            var map = world.Terrain;
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                    if (world.Walls.Has(x, y)) _tiles.Add(y * map.Width + x);
        }

        private GameObject Create(TerrainMap map, int x, int y, string id, int rotation, bool fallen)
        {
            var entry = catalog != null ? catalog.Find(id) : null;
            GameObject go;
            if (entry != null && entry.prefab != null) go = Instantiate(entry.prefab, transform);
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.transform.SetParent(transform, false);
                go.transform.localScale = new Vector3(0.8f, 0.6f, 0.8f);
                var col = go.GetComponent<Collider>();
                if (col != null) Destroy(col);
            }
            go.name = $"{id} ({x},{y})";
            int lo = Mathf.Min(Mathf.Min(map.VertexHeight(x, y), map.VertexHeight(x + 1, y)), Mathf.Min(map.VertexHeight(x, y + 1), map.VertexHeight(x + 1, y + 1)));
            go.transform.SetPositionAndRotation(BuildingsView.Placement(1, new TileCoord(x, y), lo, rotation, out var r), r);
            if (fallen) go.transform.localScale = new Vector3(go.transform.localScale.x * 1.1f, go.transform.localScale.y * 0.25f, go.transform.localScale.z * 1.1f);   // rubble
            return go;
        }
    }
}
