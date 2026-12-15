using System;
using System.Collections.Generic;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Food;

namespace MarbleIron.Sim.Buildings
{
    /// <summary>How the player wants a workplace staffed (D53): first when workers are short, as usual, or shut.</summary>
    public enum WorkPriority : byte { Normal = 0, High = 1, Closed = 2 }

    /// <summary>The kinds of work, in the order they are staffed when workers are short (D53).</summary>
    public enum WorkSector : byte { Food = 0, Services = 1, Industry = 2, Workshops = 3, Trade = 4 }

    /// <summary>What a kind of building employs: how many, of which class, in which sector (D53). Farmhouses and livestock farms add more for their fields.</summary>
    public readonly struct JobSpec
    {
        public readonly int Workers;
        public readonly SocialClass Class;
        public readonly WorkSector Sector;
        public JobSpec(int workers, SocialClass cls, WorkSector sector) { Workers = workers; Class = cls; Sector = sector; }
        public bool Any => Workers > 0;
    }

    /// <summary>
    /// Jobs and workers (D53, roadmap 1.7). Workplaces need people to run them, and what they make follows how
    /// many of their places are filled. Each class works its own trade:
    /// <list type="bullet">
    /// <item><b>Common people</b> (L1) labour: farmhouses (2 + 1 per 8 fields they work), livestock farms (2 + 1 per 8
    /// pasture tiles), fishing huts, hunting lodges, gatherers, quarries, mines and lumberyards.</item>
    /// <item><b>Working citizens</b> (L2) are the craftsmen and clerks: workshops, the shipyard, markets, temples, baths,
    /// the theatre, the forum and tax offices.</item>
    /// <item><b>Merchants</b> (L3) run trade and the learned trades: the caravanserai, the harbour and the healer.</item>
    /// <item><b>Aristocrats</b> (L4) hold no jobs: they sit on the council and govern (D42).</item>
    /// </list>
    /// Two in three people are of working age (<see cref="Military.Army.AdultPercent"/>). Soldiers come out of the
    /// workforce, common people first (D33). A class with more workers than its own jobs takes the jobs of the class
    /// below (a craftsman can dig, a labourer can't run a workshop). When workers are short, places are filled in
    /// order: buildings marked High first, then food, services, industry, workshops and trade; buildings in the same
    /// band share the workers evenly. A Closed building employs nobody and frees its people for other work.
    /// Water works, storage, walls and military buildings need no staff. Everything is integer maths; every number
    /// is PROVISIONAL.
    /// </summary>
    public sealed class Jobs
    {
        /// <summary>Farmhouses and livestock farms: workers in the house, plus one per this many fields or pasture tiles they work.</summary>
        public const int FarmBase = 2, FieldsPerWorker = 8;

        private readonly World _world;
        private readonly Dictionary<int, int> _jobs = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _staffed = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _fieldFarm = new Dictionary<int, int>();   // field or pasture id → farm working it
        private readonly Dictionary<int, WorkPriority> _priority = new Dictionary<int, WorkPriority>();
        private readonly List<Building> _workplaces = new List<Building>();
        private readonly int[] _workers = new int[Population.ClassCount], _classJobs = new int[Population.ClassCount],
            _filled = new int[Population.ClassCount], _idle = new int[Population.ClassCount], _soldiersFrom = new int[Population.ClassCount];
        private int _buildingRev = -1, _roadRev = -1, _controlRev = -1, _priorityRev;

        /// <summary>Tests: every workplace is fully staffed whatever the population (for tests about something else).</summary>
        internal bool StaffAll;
        /// <summary>Tests: people of each class, in place of the homes' residents.</summary>
        internal int[] PeopleOverride;

        public Jobs(World world) { _world = world ?? throw new ArgumentNullException(nameof(world)); }

        public static void Register(Simulation sim)
        {
            if (sim.World.Jobs == null) return;
            sim.Scheduler.Daily("jobs", w => w.Jobs.Daily());
        }

        /// <summary>Bumped whenever any building's staff changes, for views and for services' reach.</summary>
        public int Revision { get; private set; }

        // ---- What each kind of building employs ----

        public static JobSpec SpecOf(BuildingType t)
        {
            if (t == null || t.IsHousing || Farmland.IsGrown(t)) return default;
            if (Farmland.IsFarmhouse(t) || Farmland.IsLivestockFarm(t)) return new JobSpec(FarmBase, SocialClass.Common, WorkSector.Food);
            if (FoodBuildings.IsFishingHut(t)) return new JobSpec(3, SocialClass.Common, WorkSector.Food);
            if (FoodBuildings.IsHuntingLodge(t)) return new JobSpec(3, SocialClass.Common, WorkSector.Food);
            if (FoodBuildings.IsGathererHut(t)) return new JobSpec(2, SocialClass.Common, WorkSector.Food);
            if (Extraction.IsMine(t)) return new JobSpec(8, SocialClass.Common, WorkSector.Industry);
            if (Farmland.IsQuarry(t)) return new JobSpec(6, SocialClass.Common, WorkSector.Industry);
            if (Forestry.IsLumberyard(t)) return new JobSpec(5, SocialClass.Common, WorkSector.Industry);
            if (WaterSupply.IsWaterworks(t)) return default;
            var service = Services.TypeOf(t);
            if (service != null)
            {
                if (service == Services.Healer) return new JobSpec(2, SocialClass.Merchants, WorkSector.Services);
                if (service == Services.Market) return new JobSpec(4, SocialClass.Working, WorkSector.Services);
                if (service == Services.Temple) return new JobSpec(3, SocialClass.Working, WorkSector.Services);
                if (service == Services.Baths) return new JobSpec(5, SocialClass.Working, WorkSector.Services);
                if (service == Services.Theatre) return new JobSpec(6, SocialClass.Working, WorkSector.Services);
                if (service == Services.Forum) return new JobSpec(6, SocialClass.Working, WorkSector.Services);
                if (service == Services.TaxOffice) return new JobSpec(4, SocialClass.Working, WorkSector.Services);
                return default;
            }
            if (Workshops.IsWorkshop(t)) return new JobSpec(t.Id.IndexOf("Bloomery", StringComparison.Ordinal) >= 0 ? 6 : 4, SocialClass.Working, WorkSector.Workshops);
            switch (t.Id)
            {
                case Trade.TradeSystem.ShipyardId: return new JobSpec(8, SocialClass.Working, WorkSector.Trade);
                case Trade.TradeSystem.CaravanseraiId: return new JobSpec(4, SocialClass.Merchants, WorkSector.Trade);
                case Trade.TradeSystem.HarbourId: return new JobSpec(6, SocialClass.Merchants, WorkSector.Trade);
            }
            return default;
        }

        /// <summary>Short name of the workers a class provides, for panels: "labourers", "craftsmen", "merchants".</summary>
        public static string WorkerName(SocialClass c) => c switch
        {
            SocialClass.Common => "labourers",
            SocialClass.Working => "craftsmen",
            SocialClass.Merchants => "merchants",
            _ => "aristocrats",
        };

        /// <summary>Where the people a class of job needs come from (the housing level to zone).</summary>
        public static string HomesFor(SocialClass c) => $"level {(int)c + 1} homes";

        // ---- Reading ----

        /// <summary>Places this building offers now (0 for homes, fields, storage, walls...). A farmhouse's grows with its fields.</summary>
        public int JobsAt(Building b) { Refresh(); return b != null && _jobs.TryGetValue(b.Id, out int n) ? n : 0; }

        /// <summary>People working here today.</summary>
        public int Staffed(Building b) => StaffAll ? JobsAt(b) : b != null && _staffed.TryGetValue(b.Id, out int n) ? n : 0;

        /// <summary>Share of its places filled, 0–100; 100 for a building that needs nobody.</summary>
        public int Percent(Building b)
        {
            int jobs = JobsAt(b);
            if (jobs == 0 || StaffAll) return 100;
            return Staffed(b) * 100 / jobs;
        }

        public WorkPriority PriorityOf(Building b) => b != null && _priority.TryGetValue(b.Id, out var p) ? p : WorkPriority.Normal;

        /// <summary>People of working age of this class not under arms.</summary>
        public int Workers(SocialClass c) => _workers[(int)c];
        /// <summary>Places for this class at buildings at work (a road, ground held, not closed).</summary>
        public int JobsFor(SocialClass c) => _classJobs[(int)c];
        /// <summary>Places for this class that have someone in them (people of a higher class included).</summary>
        public int Filled(SocialClass c) => _filled[(int)c];
        /// <summary>Workers of this class with no job left for them, here or in the classes below.</summary>
        public int Idle(SocialClass c) => _idle[(int)c];
        /// <summary>Soldiers taken from this class.</summary>
        public int SoldiersFrom(SocialClass c) => _soldiersFrom[(int)c];

        public int TotalJobs => _classJobs[0] + _classJobs[1] + _classJobs[2] + _classJobs[3];
        public int TotalFilled => _filled[0] + _filled[1] + _filled[2] + _filled[3];
        public int Vacancies => TotalJobs - TotalFilled;
        public int TotalIdle => _idle[0] + _idle[1] + _idle[2] + _idle[3];

        /// <summary>The farmhouse or livestock farm working this field or pasture, or null.</summary>
        public Building FarmOf(Building field)
        {
            Refresh();
            return field != null && _fieldFarm.TryGetValue(field.Id, out int id) ? _world.Buildings.Get(id) : null;
        }

        /// <summary>Share of a field's or pasture's yield that is brought in: its farm's staffing (0 when no farm works it).</summary>
        public int FieldPercent(Building field)
        {
            var farm = FarmOf(field);
            return farm == null ? 0 : Percent(farm);
        }

        /// <summary>
        /// Whether a workplace works on this turn (a day, or a felling round) at its staffing: at 70% it works 7 turns
        /// in 10, spread by building id so sites don't all stop on the same day. Lost ground stops it (D45). Deterministic.
        /// </summary>
        public bool Works(Building b, int turn)
        {
            if (b == null) return false;
            var control = _world.Control;
            if (control != null && control.EnemyCount > 0 && control.AnyEnemy(b.Origin.X, b.Origin.Y, b.Footprint)) return false;
            return Pulse(b.Id, turn, Percent(b));
        }

        /// <summary>True on <paramref name="percent"/> turns in 100, spread by id.</summary>
        public static bool Pulse(int id, int turn, int percent)
        {
            if (percent >= 100) return true;
            if (percent <= 0) return false;
            long t = (long)turn + (long)(id & 0xFFFF) * 37;
            return (t + 1) * percent / 100 > t * percent / 100;
        }

        /// <summary>Scales a monthly or yearly amount by a building's staffing.</summary>
        public int Scale(Building b, int amount) => (int)((long)amount * Percent(b) / 100);

        // ---- Commands ----

        internal void SetPriority(int buildingId, WorkPriority p)
        {
            if (p == WorkPriority.Normal) _priority.Remove(buildingId); else _priority[buildingId] = p;
            _priorityRev++;
            Assign();
        }

        // ---- Daily ----

        public void Daily() => Assign();

        /// <summary>Works out every workplace's places, and which farm works each field, when buildings, roads or the front change.</summary>
        private void Refresh()
        {
            var buildings = _world.Buildings;
            int controlRev = _world.Control?.Revision ?? 0;
            if (_buildingRev == buildings.Revision && _roadRev == _world.Roads.Revision && _controlRev == controlRev) return;
            _buildingRev = buildings.Revision;
            _roadRev = _world.Roads.Revision;
            _controlRev = controlRev;
            _jobs.Clear();
            _fieldFarm.Clear();
            _workplaces.Clear();
            var farms = new List<Building>();
            foreach (var b in buildings.All)
            {
                var spec = SpecOf(b.Type);
                if (!spec.Any || !_world.Usable(b)) continue;
                _workplaces.Add(b);
                _jobs[b.Id] = spec.Workers;
                if (Farmland.IsFarmhouse(b.Type) || Farmland.IsLivestockFarm(b.Type)) farms.Add(b);
            }
            if (farms.Count > 0)
            {
                var worked = new Dictionary<int, int>();
                foreach (var f in buildings.All)
                {
                    bool field = Farmland.IsField(f.Type);
                    if (!field && !Farmland.IsPasture(f.Type)) continue;
                    if (_world.Control != null && _world.Control.EnemyHeld(f.Origin.X, f.Origin.Y)) continue;
                    foreach (var farm in farms)   // the oldest farm whose ground it lies in works it
                    {
                        if (Farmland.IsFarmhouse(farm.Type) != field || !Farmland.InWorkArea(farm, f.Origin.X, f.Origin.Y)) continue;
                        _fieldFarm[f.Id] = farm.Id;
                        worked.TryGetValue(farm.Id, out int n);
                        worked[farm.Id] = n + 1;
                        break;
                    }
                }
                foreach (var farm in farms)
                {
                    worked.TryGetValue(farm.Id, out int n);
                    _jobs[farm.Id] = FarmBase + (n + FieldsPerWorker - 1) / FieldsPerWorker;
                }
            }
            _priorityRev++;
            Revision++;
        }

        private int _assignedRev = -1;
        private readonly int[] _lastWorkers = new int[Population.ClassCount];
        private int _lastSoldiers = -1;

        /// <summary>Fills the places: classes top down, each band of priority and sector in turn, shared evenly within a band.</summary>
        private void Assign()
        {
            Refresh();
            var pop = _world.Population;
            int soldiers = _world.Army?.Soldiers ?? 0;
            var workers = new int[Population.ClassCount];
            for (int c = 0; c < Population.ClassCount; c++)
                workers[c] = (PeopleOverride != null ? PeopleOverride[c] : pop?.Count((SocialClass)c) ?? 0) * Military.Army.AdultPercent / 100;
            bool same = _assignedRev == _priorityRev && soldiers == _lastSoldiers;
            for (int c = 0; c < Population.ClassCount && same; c++) same = workers[c] == _lastWorkers[c];
            if (same) return;   // nothing that decides the staffing has changed
            _assignedRev = _priorityRev;
            _lastSoldiers = soldiers;
            Array.Copy(workers, _lastWorkers, workers.Length);

            // Soldiers leave the workforce: common people first, then working citizens, then merchants (D33).
            Array.Clear(_soldiersFrom, 0, _soldiersFrom.Length);
            int toArms = soldiers;
            for (int c = 0; c < Population.ClassCount && toArms > 0; c++)
            {
                int n = Math.Min(workers[c], toArms);
                workers[c] -= n; _soldiersFrom[c] = n; toArms -= n;
            }
            Array.Copy(workers, _workers, workers.Length);

            var before = new Dictionary<int, int>(_staffed);
            _staffed.Clear();
            Array.Clear(_classJobs, 0, _classJobs.Length);
            Array.Clear(_filled, 0, _filled.Length);
            Array.Clear(_idle, 0, _idle.Length);

            // The classes top down: what one class can't use in its own jobs goes down to the class below.
            var spare = new int[Population.ClassCount];   // free workers in the pool, by the class they came from
            var band = new List<Building>();
            for (int c = Population.ClassCount - 1; c >= 0; c--)
            {
                if (c != (int)SocialClass.Aristocracy) spare[c] += workers[c];   // aristocrats hold offices, not jobs
                for (int pass = 0; pass < 2; pass++)   // High first, then Normal
                    for (int s = 0; s <= (int)WorkSector.Trade; s++)
                    {
                        band.Clear();
                        int wanted = 0;
                        foreach (var b in _workplaces)
                        {
                            var spec = SpecOf(b.Type);
                            if ((int)spec.Class != c || (int)spec.Sector != s) continue;
                            var p = PriorityOf(b);
                            if (p == WorkPriority.Closed || (p == WorkPriority.High) != (pass == 0)) continue;
                            band.Add(b);
                            wanted += _jobs[b.Id];
                        }
                        if (band.Count == 0) continue;
                        _classJobs[c] += wanted;
                        int pool = 0;
                        for (int k = c; k < Population.ClassCount; k++) pool += spare[k];
                        int give = Math.Min(pool, wanted);
                        Take(spare, c, give);
                        _filled[c] += give;
                        // Evenly: each its share, rounding down, then one more each in id order until all are placed.
                        int placed = 0;
                        foreach (var b in band)
                        {
                            int n = wanted == 0 ? 0 : (int)((long)_jobs[b.Id] * give / wanted);
                            _staffed[b.Id] = n;
                            placed += n;
                        }
                        foreach (var b in band)
                        {
                            if (placed >= give) break;
                            if (_staffed[b.Id] < _jobs[b.Id]) { _staffed[b.Id]++; placed++; }
                        }
                    }
            }
            for (int c = 0; c < Population.ClassCount; c++) _idle[c] = spare[c];

            bool changed = before.Count != _staffed.Count;
            if (!changed)
                foreach (var kv in _staffed)
                    if (!before.TryGetValue(kv.Key, out int was) || was != kv.Value) { changed = true; break; }
            if (changed) Revision++;
        }

        /// <summary>Takes <paramref name="n"/> workers from the pool for a class-<paramref name="c"/> job: its own class first, then the nearest above.</summary>
        private static void Take(int[] spare, int c, int n)
        {
            for (int k = c; k < spare.Length && n > 0; k++)
            {
                int t = Math.Min(spare[k], n);
                spare[k] -= t; n -= t;
            }
        }
    }

    /// <summary>Marks a workplace High priority, Normal, or Closed (D53).</summary>
    public sealed class SetWorkPriorityCommand : ICommand
    {
        public int BuildingId { get; }
        public WorkPriority Priority { get; }

        public SetWorkPriorityCommand(int buildingId, WorkPriority priority) { BuildingId = buildingId; Priority = priority; }

        public CommandResult Validate(World world)
        {
            var b = world.Buildings?.Get(BuildingId);
            if (b == null || world.Jobs == null) return CommandResult.Reject("No such building");
            if (!Jobs.SpecOf(b.Type).Any) return CommandResult.Reject("Nobody works here");
            return CommandResult.Ok;
        }

        public void Apply(World world) => world.Jobs.SetPriority(BuildingId, Priority);

        public override string ToString() => $"Work priority {Priority} for building {BuildingId}";
    }
}
