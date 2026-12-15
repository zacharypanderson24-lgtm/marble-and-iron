using System.Collections.Generic;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Trade;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Ships lying in harbour (D41): every ship of the fleet that isn't at sea is moored off one of the harbours, in a
    /// row along the quay, bow out. Ships at sea are drawn on the world map instead. Read-only: it follows the trade
    /// and building revisions and never changes the simulation.
    /// </summary>
    public sealed class ShipsView : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;
        [SerializeField] private BuildingCatalog catalog;

        /// <summary>Ships moored at one harbour; the rest wait at the next.</summary>
        public const int BerthsPerHarbour = 4;

        private readonly List<GameObject> _shown = new List<GameObject>();
        private int _tradeRevision = -1, _buildingRevision = -1;
        private TradeSystem _trade;

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
            if (catalog == null) catalog = BuildingCatalog.Load();
        }

        private void LateUpdate()
        {
            var world = game != null ? game.Simulation?.World : null;
            var trade = world?.Trade;
            if (trade != _trade) { Clear(); _trade = trade; _tradeRevision = _buildingRevision = -1; }
            if (trade == null) return;
            if (trade.Revision == _tradeRevision && world.Buildings.Revision == _buildingRevision) return;
            _tradeRevision = trade.Revision;
            _buildingRevision = world.Buildings.Revision;
            Clear();

            var harbours = new List<Building>();
            foreach (var b in world.Buildings.All) if (b.Type.Id == TradeSystem.HarbourId) harbours.Add(b);
            if (harbours.Count == 0) return;
            int slot = 0;
            foreach (var ship in trade.Ships)
            {
                if (ship.Away) continue;
                var harbour = harbours[slot / BerthsPerHarbour % harbours.Count];
                if (slot / BerthsPerHarbour >= harbours.Count) break;   // no berth left
                Moor(ship, harbour, slot % BerthsPerHarbour, world.Terrain);
                slot++;
            }
        }

        /// <summary>
        /// The harbour's water side is the model's +Z turned by its rotation (as the fishing hut, D28); berths run along
        /// the quay a tile out from the footprint, alternating left and right of the centre.
        /// </summary>
        private void Moor(Ship ship, Building harbour, int berth, Sim.Terrain.TerrainMap map)
        {
            var entry = catalog != null ? catalog.Find(ship.Type.ModelId) : null;
            GameObject go;
            if (entry != null && entry.prefab != null) go = Instantiate(entry.prefab, transform);
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.transform.SetParent(transform, false);
                go.transform.localScale = new Vector3(0.4f, 0.3f, ship.Type.Hold >= 1000 ? 1.8f : 1f);
            }
            go.name = $"{ship.Type.ModelId} {ship.Name}";
            float f = harbour.Footprint;
            var centre = new Vector3(harbour.Origin.X + f * 0.5f, 0f, harbour.Origin.Y + f * 0.5f);
            var rot = Quaternion.Euler(0f, 90f * harbour.Rotation, 0f);
            Vector3 outward = rot * Vector3.forward, along = rot * Vector3.right;
            float side = (berth / 2 + 0.5f) * (berth % 2 == 0 ? 1f : -1f) * 1.1f;
            var p = centre + outward * (f * 0.5f + 1.0f) + along * side;
            if (!map.InBounds(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.z))) { Destroy(go); return; }
            p.y = GroundPick.HeightAt(map, p.x, p.z);
            // Bow (−Z of the model) points out to sea.
            go.transform.SetPositionAndRotation(p, Quaternion.LookRotation(-outward, Vector3.up));
            _shown.Add(go);
        }

        private void Clear()
        {
            foreach (var go in _shown) if (go != null) Destroy(go);
            _shown.Clear();
        }
    }
}
