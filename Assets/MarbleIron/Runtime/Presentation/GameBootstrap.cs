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

        public Simulation Simulation { get; private set; }
        public SimClock Clock { get; } = new SimClock();

        /// <summary>Average milliseconds per day tick over recent frames (budget: 4 ms on the target phone).</summary>
        public double AverageTickMs { get; private set; }
        public int TicksLastFrame { get; private set; }

        /// <summary>Raised once the world exists, for views that are created before it.</summary>
        public event Action<Simulation> WorldReady;

        private readonly Stopwatch _watch = new Stopwatch();

        private void Awake()
        {
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 0;
            ulong s = seed != 0 ? (ulong)seed : (ulong)DateTime.UtcNow.Ticks;
            Simulation = new Simulation(WorldFactory.Create(s));
            UnityEngine.Debug.Log($"Marble & Iron: world seed {s}");
        }

        private void Start() => WorldReady?.Invoke(Simulation);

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
