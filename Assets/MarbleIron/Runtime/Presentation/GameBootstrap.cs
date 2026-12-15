using System;
using System.Diagnostics;
using MarbleIron.Sim;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Creates the world when the scene starts and drives the simulation from real time.
    /// This is the only place Unity advances the simulation; views only read it.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class GameBootstrap : MonoBehaviour
    {
        [Tooltip("World seed. 0 picks a new seed each run.")]
        [SerializeField] private long seed = 0;
        [Tooltip("The imported models. Empty: loaded from Resources/BuildingCatalog.")]
        [SerializeField] private BuildingCatalog catalog;

        public Simulation Simulation { get; private set; }
        public SimClock Clock { get; } = new SimClock();

        /// <summary>Average milliseconds per day tick over recent frames (budget: 4 ms on the target phone).</summary>
        public double AverageTickMs { get; private set; }
        public int TicksLastFrame { get; private set; }

        /// <summary>Raised once the world exists, for views that are created before it.</summary>
        public event Action<Simulation> WorldReady;

        /// <summary>Raised when <see cref="NewWorld"/> swaps in a new world.</summary>
        public event Action<Simulation> WorldReplaced;

        public ulong Seed => Simulation != null ? Simulation.World.Seed : 0;

        /// <summary>
        /// The world the map views draw: the city, or, while an expedition fights somewhere else (D39), the town
        /// being attacked. Views that cache a world rebuild when this changes.
        /// </summary>
        public MarbleIron.Sim.World Shown => Simulation == null ? null
            : Simulation.World.Battle != null ? Simulation.World.Battle.Site
            : Visiting ?? Simulation.World;

        /// <summary>Another settlement being looked at from the world map (read-only), or null (D39 view).</summary>
        public MarbleIron.Sim.World Visiting { get; private set; }
        public MarbleIron.Sim.Geography.MapSettlement VisitingSettlement { get; private set; }
        private readonly System.Collections.Generic.Dictionary<long, MarbleIron.Sim.World> _sites = new System.Collections.Generic.Dictionary<long, MarbleIron.Sim.World>();

        /// <summary>Shows another settlement's town (its generated street plan) in place of the city until <see cref="EndVisit"/>.</summary>
        public void Visit(MarbleIron.Sim.Geography.MapSettlement s)
        {
            if (Simulation == null || s == null) return;
            if (s.IsPlayerHome) { EndVisit(); return; }
            long key = ((long)s.Id << 8) | (long)s.Kind;   // a village that grew into a town gets a new plan
            if (!_sites.TryGetValue(key, out var site))
            {
                site = MarbleIron.Sim.Combat.SettlementSite.Build(Simulation.World, s);
                if (_sites.Count >= 8) _sites.Clear();   // phones: keep only a few plans in memory
                _sites[key] = site;
            }
            Visiting = site;
            VisitingSettlement = s;
        }

        public void EndVisit() { Visiting = null; VisitingSettlement = null; }

        private readonly Stopwatch _watch = new Stopwatch();

        private void Awake()
        {
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 0;
            if (catalog == null) catalog = BuildingCatalog.Load();
            if (catalog == null) UnityEngine.Debug.LogWarning("Marble & Iron: no building catalogue in Resources. Run Marble & Iron > Setup > Rebuild Building Catalog.");
            CreateWorld(seed != 0 ? (ulong)seed : RandomSeed());
            EnsureViews();
        }

        /// <summary>A fresh seed from the clock, kept positive so it fits the seed field and a typed seed.</summary>
        public static ulong RandomSeed() => MarbleIron.Core.StableHash.Mix((ulong)DateTime.UtcNow.Ticks) & 0x7FFFFFFFFFFFFFFFUL;

        private void CreateWorld(ulong s)
        {
            Simulation = new Simulation(WorldFactory.Create(s));
            if (catalog != null) catalog.RegisterTypes(Simulation.World.BuildingTypes);
            AverageTickMs = 0;
            UnityEngine.Debug.Log($"Marble & Iron: world seed {s}, {Simulation.World.BuildingTypes.Count} building types");
        }

        /// <summary>Replaces the world with a new one (0: a random seed) and tells the views.</summary>
        public void NewWorld(ulong newSeed = 0)
        {
            EndVisit();
            _sites.Clear();
            CreateWorld(newSeed != 0 ? newSeed : RandomSeed());
            Clock.Speed = GameSpeed.Normal;
            WorldReplaced?.Invoke(Simulation);
        }

        private void Start() => WorldReady?.Invoke(Simulation);

        /// <summary>
        /// Adds the world views a scene made before they existed is missing (as TerrainView does for the
        /// camera), so an older Main scene still plays. ProjectSetup puts them in the scene properly.
        /// </summary>
        private void EnsureViews()
        {
            if (FindAnyObjectByType<BuildingsView>() == null) new GameObject("Buildings").AddComponent<BuildingsView>();
            if (FindAnyObjectByType<TreesView>() == null) new GameObject("Trees").AddComponent<TreesView>();
            if (FindAnyObjectByType<RoadsView>() == null) new GameObject("Roads").AddComponent<RoadsView>();
            if (FindAnyObjectByType<ZonesView>() == null) new GameObject("Zones").AddComponent<ZonesView>();
            if (FindAnyObjectByType<RoadTool>() == null) gameObject.AddComponent<RoadTool>();
            if (FindAnyObjectByType<ZoneTool>() == null) gameObject.AddComponent<ZoneTool>();
            if (FindAnyObjectByType<BuildTool>() == null) gameObject.AddComponent<BuildTool>();
            if (FindAnyObjectByType<MainMenu>() == null) gameObject.AddComponent<MainMenu>();
            if (FindAnyObjectByType<PopulationWindow>() == null) gameObject.AddComponent<PopulationWindow>();
            if (FindAnyObjectByType<ArmyWindow>() == null) gameObject.AddComponent<ArmyWindow>();   // D33/D34
            if (FindAnyObjectByType<CourtWindow>() == null) gameObject.AddComponent<CourtWindow>();   // D42
            if (FindAnyObjectByType<VisitBar>() == null) gameObject.AddComponent<VisitBar>();         // looking at another town
            if (FindAnyObjectByType<TradeWindow>() == null) gameObject.AddComponent<TradeWindow>();   // D40/D41
            if (FindAnyObjectByType<ShipsView>() == null) new GameObject("Ships").AddComponent<ShipsView>();   // D41
            if (FindAnyObjectByType<WallsView>() == null) new GameObject("Walls").AddComponent<WallsView>();   // D36
            if (FindAnyObjectByType<AqueductsView>() == null) new GameObject("Aqueducts").AddComponent<AqueductsView>();   // D50
            if (FindAnyObjectByType<WallTool>() == null) gameObject.AddComponent<WallTool>();
            if (FindAnyObjectByType<BattleView>() == null) new GameObject("Battle").AddComponent<BattleView>();   // D37
            if (FindAnyObjectByType<BattleWindow>() == null) gameObject.AddComponent<BattleWindow>();
            if (FindAnyObjectByType<ControlView>() == null) new GameObject("Control").AddComponent<ControlView>();   // D45 ground the besiegers hold
            if (FindAnyObjectByType<SiegeBar>() == null) gameObject.AddComponent<SiegeBar>();
            if (FindAnyObjectByType<DepositsView>() == null) new GameObject("Deposits").AddComponent<DepositsView>();
            if (FindAnyObjectByType<ResourceBar>() == null) gameObject.AddComponent<ResourceBar>();
            if (FindAnyObjectByType<HerdsView>() == null) new GameObject("Herds").AddComponent<HerdsView>();   // D28 food
            if (FindAnyObjectByType<FoodPanel>() == null) gameObject.AddComponent<FoodPanel>();
            if (FindAnyObjectByType<FarmZonePicker>() == null) gameObject.AddComponent<FarmZonePicker>();
            if (FindAnyObjectByType<WorldMapWindow>() == null) gameObject.AddComponent<WorldMapWindow>();   // D32 world map
            if (FindAnyObjectByType<DevOverlay>() == null) gameObject.AddComponent<DevOverlay>();   // D43 the time panel
            if (FindAnyObjectByType<HudDock>() == null) gameObject.AddComponent<HudDock>();   // D43 the dock and key numbers
            if (FindAnyObjectByType<TutorialPanel>() == null) gameObject.AddComponent<TutorialPanel>();   // D46 the tutorial
            if (FindAnyObjectByType<BuildingPanel>() == null) gameObject.AddComponent<BuildingPanel>();   // D47/D48 tap a building
            if (FindAnyObjectByType<AdvisorPanel>() == null) gameObject.AddComponent<AdvisorPanel>();     // D49 what to do next
        }

        private void Update()
        {
            int ticks = Clock.Advance(Time.unscaledDeltaTime);
            TicksLastFrame = ticks;
            if (ticks == 0) return;
            _watch.Restart();
            for (int i = 0; i < ticks; i++) Simulation.Tick();
            _watch.Stop();
            double ms = _watch.Elapsed.TotalMilliseconds / ticks;
            AverageTickMs = AverageTickMs == 0 ? ms : AverageTickMs * 0.9 + ms * 0.1;
        }
    }
}
