using System;
using System.Collections.Generic;
using MarbleIron.Core;

namespace MarbleIron.Sim
{
    /// <summary>
    /// Runs simulation tasks on day ticks. Each task has a period and an offset in days; it runs on
    /// every day where (day - offset) is a non-negative multiple of the period. Tasks that are due on
    /// the same day run in the order they were registered, so the result never depends on timing.
    /// Offsets spread heavy monthly work across different days of the month.
    /// </summary>
    public sealed class Scheduler
    {
        private readonly List<ScheduledTask> _tasks = new List<ScheduledTask>();

        public IReadOnlyList<ScheduledTask> Tasks => _tasks;

        public ScheduledTask Every(int periodDays, int offsetDays, string name, Action<World> run)
        {
            if (periodDays < 1) throw new ArgumentOutOfRangeException(nameof(periodDays));
            if (offsetDays < 0 || offsetDays >= periodDays) throw new ArgumentOutOfRangeException(nameof(offsetDays));
            if (string.IsNullOrEmpty(name)) throw new ArgumentException("Task needs a name", nameof(name));
            if (run == null) throw new ArgumentNullException(nameof(run));
            foreach (var t in _tasks)
                if (t.Name == name) throw new ArgumentException("Duplicate task name: " + name, nameof(name));
            var task = new ScheduledTask(name, periodDays, offsetDays, run);
            _tasks.Add(task);
            return task;
        }

        public ScheduledTask Daily(string name, Action<World> run) => Every(1, 0, name, run);

        /// <param name="dayOfMonth">0-based day of the month the task runs on.</param>
        public ScheduledTask Monthly(string name, Action<World> run, int dayOfMonth = 0) =>
            Every(GameDate.DaysPerMonth, dayOfMonth, name, run);

        /// <param name="dayOfYear">0-based day of the year the task runs on.</param>
        public ScheduledTask Yearly(string name, Action<World> run, int dayOfYear = 0) =>
            Every(GameDate.DaysPerYear, dayOfYear, name, run);

        /// <summary>Runs every task due on <paramref name="date"/>.</summary>
        public void RunDay(World world, GameDate date)
        {
            for (int i = 0; i < _tasks.Count; i++)
            {
                var t = _tasks[i];
                if (t.IsDue(date))
                {
                    t.Run(world);
                    t.RunCount++;
                }
            }
        }
    }

    public sealed class ScheduledTask
    {
        public string Name { get; }
        public int PeriodDays { get; }
        public int OffsetDays { get; }
        public long RunCount { get; internal set; }
        internal Action<World> Run { get; }

        internal ScheduledTask(string name, int period, int offset, Action<World> run)
        {
            Name = name; PeriodDays = period; OffsetDays = offset; Run = run;
        }

        public bool IsDue(GameDate date) => date.Day >= OffsetDays && (date.Day - OffsetDays) % PeriodDays == 0;
    }
}
