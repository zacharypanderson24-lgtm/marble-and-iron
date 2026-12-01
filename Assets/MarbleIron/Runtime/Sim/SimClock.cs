using System;

namespace MarbleIron.Sim
{
    public enum GameSpeed { Paused = 0, Normal = 1, Fast = 2, Fastest = 3 }

    /// <summary>
    /// Turns real time into a number of day ticks. Engine-free so it can be tested without Unity;
    /// the Unity runner feeds it unscaled frame time.
    /// PROVISIONAL (D16): Normal = 2 days per second (a month every 15 s, a year every 3 min),
    /// Fast = 6, Fastest = 20. A frame never runs more than <see cref="MaxTicksPerFrame"/> ticks, and a
    /// backlog larger than one second of game time is dropped, so a slow device slows the game down
    /// instead of freezing while it tries to catch up.
    /// </summary>
    public sealed class SimClock
    {
        public const int MaxTicksPerFrame = 4;
        private double _accumulatedDays;

        public GameSpeed Speed { get; set; } = GameSpeed.Normal;

        public static double DaysPerSecond(GameSpeed speed)
        {
            switch (speed)
            {
                case GameSpeed.Paused: return 0;
                case GameSpeed.Normal: return 2;
                case GameSpeed.Fast: return 6;
                case GameSpeed.Fastest: return 20;
                default: throw new ArgumentOutOfRangeException(nameof(speed));
            }
        }

        /// <summary>Adds <paramref name="realSeconds"/> of real time and returns how many ticks to run now.</summary>
        public int Advance(double realSeconds)
        {
            if (realSeconds < 0 || double.IsNaN(realSeconds)) realSeconds = 0;
            double rate = DaysPerSecond(Speed);
            if (rate == 0) { _accumulatedDays = 0; return 0; }
            _accumulatedDays += realSeconds * rate;
            if (_accumulatedDays > rate) _accumulatedDays = rate; // drop more than 1 s of backlog
            int ticks = (int)(_accumulatedDays + 1e-9); // 60 × (1/60 s) must make a whole second

            if (ticks > MaxTicksPerFrame) ticks = MaxTicksPerFrame;
            _accumulatedDays -= ticks;
            if (_accumulatedDays < 0) _accumulatedDays = 0;
            return ticks;
        }
    }
}
