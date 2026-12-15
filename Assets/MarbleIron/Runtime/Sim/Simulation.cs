using System;
using System.Collections.Generic;

namespace MarbleIron.Sim
{
    /// <summary>
    /// Advances a <see cref="World"/> one day per tick. A tick:
    /// 1. applies the commands submitted since the last tick, in submission order (each re-validated);
    /// 2. runs the scheduler tasks due today;
    /// 3. moves the date on by one day and bumps <see cref="World.Revision"/>.
    /// Given the same world, the same tasks and the same commands on the same days, the result is identical.
    /// </summary>
    public sealed class Simulation
    {
        private readonly List<ICommand> _pending = new List<ICommand>();
        private readonly List<CommandRecord> _history = new List<CommandRecord>();

        public World World { get; }
        public Scheduler Scheduler { get; } = new Scheduler();

        /// <summary>Every command resolved so far (applied or rejected at the tick boundary), in order.</summary>
        public IReadOnlyList<CommandRecord> History => _history;

        public int PendingCount => _pending.Count;

        /// <summary>Raised for each command as it is applied or rejected at a tick boundary.</summary>
        public event Action<CommandRecord> CommandResolved;

        public Simulation(World world)
        {
            World = world ?? throw new ArgumentNullException(nameof(world));
            Buildings.Housing.Register(this);
            Buildings.Farmland.Register(this);
            Buildings.Jobs.Register(this);      // first of the work: everything that produces reads today's staff (D53)
            Food.FoodSupply.Register(this);   // before Population, which reads PeopleFed
            Buildings.WaterSupply.Register(this);   // before services, which read which fountains have water
            Buildings.Services.Register(this);  // before Population, which reads the beds needs allow
            Buildings.Population.Register(this);
            Economy.Extraction.Register(this);
            Economy.Forestry.Register(this);
            Economy.Workshops.Register(this);   // after the lumberyards, so today's lumber can be sawn today
            Tech.Research.Register(this);
            Buildings.WallMap.Register(this);
            Military.Army.Register(this);       // after food, so pay day sees last month's hunger
            People.Court.Register(this);
            Military.Expeditions.Register(this);
            Combat.Siege.Register(this);
            Geography.Provinces.Register(this);   // day 28, before the world's tribute on day 29
            Geography.WorldPolitics.Register(this);
            Geography.RivalRealms.Register(this);   // after expeditions and sieges, so it sees how today's fights ended
            Trade.TradeSystem.Register(this);   // after the army, so caravans see today's formations
        }

        /// <summary>
        /// Validates the command now and, if it is acceptable, queues it for the next tick boundary.
        /// A command rejected here is not queued and not recorded; the caller shows the reason.
        /// </summary>
        public CommandResult Submit(ICommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            var result = command.Validate(World);
            if (result.Accepted)
            {
                _pending.Add(command);
                if (command is Buildings.BuildRoadCommand road)
                    foreach (var t in road.Tiles) World.PlannedRoads.Add(((long)t.Y << 32) | (uint)t.X);
                if (command is Buildings.BuildAqueductCommand aq)
                    foreach (var t in aq.Tiles) World.PlannedAqueducts.Add(((long)t.Y << 32) | (uint)t.X);
            }
            return result;
        }

        public void Tick()
        {
            if (World.Battle != null) return;   // the city's days stand still while a battle is fought (D37)
            if (World.Buildings != null) World.Buildings.Day = World.Date.Day;
            ApplyPendingCommands();
            Scheduler.RunDay(World, World.Date);
            World.Date = World.Date.Next;
            World.Revision++;
        }

        public void RunDays(int days)
        {
            for (int i = 0; i < days; i++) Tick();
        }

        private void ApplyPendingCommands()
        {
            if (_pending.Count == 0) return;
            // Copy first: a command's Apply must not see commands submitted during this boundary.
            var batch = _pending.ToArray();
            _pending.Clear();
            World.PlannedRoads.Clear();
            World.PlannedAqueducts.Clear();   // laid (or refused) in this batch, before the buildings ordered after them
            foreach (var command in batch)
            {
                var result = command.Validate(World);
                if (result.Accepted) command.Apply(World);
                var record = new CommandRecord(command, World.Date.Day, result);
                _history.Add(record);
                CommandResolved?.Invoke(record);
            }
        }
    }
}
