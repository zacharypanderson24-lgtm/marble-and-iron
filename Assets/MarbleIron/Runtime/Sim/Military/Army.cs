using System;
using System.Collections.Generic;
using MarbleIron.Core;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Tech;

namespace MarbleIron.Sim.Military
{
    /// <summary>Why a formation isn't growing today.</summary>
    public enum RecruitHold : byte { None = 0, Full, NoMen, NoTraining, NoHeadquarters, NoArmory, NoKit }

    /// <summary>
    /// A persistent formation (brief §29): one kind of troops, a name, a strength, morale, experience and a
    /// record. Men are counted, never simulated one by one.
    /// </summary>
    public sealed class Formation
    {
        public int Id { get; }
        public string Name { get; }
        public UnitKind Kind { get; }
        public UnitType Type => UnitTypes.Get(Kind);
        /// <summary>Men in it now.</summary>
        public int Strength { get; internal set; }
        /// <summary>0–100. Pay and food keep it up; arrears and hunger bring it down, and below a point men desert.</summary>
        public int Morale { get; internal set; }
        /// <summary>0–100. Months in service add to it now; battles will later.</summary>
        public int Experience { get; internal set; }
        public int RaisedDay { get; }
        public int Recruited { get; internal set; }
        public int Deserted { get; internal set; }
        /// <summary>Months in a row it went unpaid.</summary>
        public int UnpaidMonths { get; internal set; }
        /// <summary>Why it didn't grow on the last day, and the kit it was short of when that was the reason.</summary>
        public RecruitHold Hold { get; internal set; }
        public ResourceKind MissingKit { get; internal set; }
        public bool Full => Strength >= Type.Size;
        /// <summary>The expedition it is away on (positive ids, D39) or a trade caravan (negative ids); 0 = at home. Away formations can't defend the town.</summary>
        public int AwayOn { get; internal set; }
        public bool AtHome => AwayOn == 0;
        internal int PayCarry;

        internal Formation(int id, string name, UnitKind kind, int day, int morale)
        {
            Id = id; Name = name; Kind = kind; RaisedDay = day; Morale = morale;
        }

        public override string ToString() => $"{Name} ({Strength}/{Type.Size})";
    }

    /// <summary>
    /// The settlement's army (D33). Soldiers are drawn from the population: they go on living in their homes and
    /// eating, but stop working, so every soldier is a worker the town loses (their places at
    /// workplaces stand empty, D53 <see cref="Buildings.Jobs"/>). Soldiers eat a ration
    /// and a half and are paid in gold every month; unpaid or hungry formations lose morale and, below a point,
    /// men desert back to civilian life. The tech tree (<see cref="Research"/>, D34) opens troop kinds and siege
    /// engines; engineers build the engines into the siege train. Every number is PROVISIONAL.
    /// </summary>
    public sealed class Army
    {
        public const string HeadquartersId = "def_3x3_Principia", ArmoryId = "def_2x2_Armory";

        /// <summary>At most one person in this many can serve at once.</summary>
        public const int MaxShare = 5;
        /// <summary>Adults per hundred people: the workforce soldiers are drawn out of.</summary>
        public const int AdultPercent = 67;
        /// <summary>Recruits trained a day by the citizen levy, and by each headquarters (twice that with a standing army).</summary>
        public const int LevyPerDay = 2, TrainingPerHeadquarters = 4;
        public const int StartMorale = 50, MoraleCeiling = 70, DrillMoraleBonus = 10;
        public const int PaidMorale = 5, UnpaidMorale = 20, HungryMorale = 15;
        /// <summary>Below this morale a tenth of the men desert each month; lower with a standing army.</summary>
        public const int DesertBelow = 25, StandingArmyDesertBelow = 15, DesertPercent = 10;
        public const int ExperienceCeiling = 50;
        /// <summary>A soldier eats this many hundredths of an ordinary ration.</summary>
        public const int RationPercent = 150;
        public const int MaxFormations = 24, MaxSiegeQueue = 6, MinEngineers = 10;
        /// <summary>The war chest: gold in the stockpile when the settlement is founded.</summary>
        public const int StartingGold = 100;

        private readonly World _world;
        private readonly List<Formation> _formations = new List<Formation>();
        private readonly int[] _raisedOfKind = new int[UnitTypes.All.Count];
        private readonly int[] _siegeTrain = new int[SiegeEngines.All.Count];
        private readonly List<SiegeEngine> _queue = new List<SiegeEngine>();
        private int _nextId = 1;

        /// <summary>When 0 or more, the number of people the army sees instead of the real population. Tests only.</summary>
        internal int PeopleOverride = -1;

        public Army(World world)
        {
            _world = world ?? throw new ArgumentNullException(nameof(world));
            world.Stockpile.Add(ResourceKind.GoldMetal, StartingGold);
        }

        public static void Register(Simulation sim)
        {
            if (sim.World.Army == null) return;
            sim.Scheduler.Daily("army", w => w.Army.Daily());
            sim.Scheduler.Monthly("army pay", w => w.Army.Monthly());   // after the food month, so it sees hunger
        }

        // ---- Reading ----

        public IReadOnlyList<Formation> Formations => _formations;
        /// <summary>Bumped on every change, for views.</summary>
        public int Revision { get; private set; }

        public int Soldiers
        {
            get { int n = 0; foreach (var f in _formations) n += f.Strength; return n; }
        }

        public int People => PeopleOverride >= 0 ? PeopleOverride : _world.Population?.Total ?? 0;
        public int Adults => People * AdultPercent / 100;
        /// <summary>The most men who can serve at once (one in <see cref="MaxShare"/> people).</summary>
        public int MaxSoldiers => People / MaxShare + (_world.Provinces?.LevyMen ?? 0);   // men of levying tributaries (D52)

        /// <summary>
        /// Share of adults not under arms, 0–100. Workplaces now follow their own staff (<see cref="Buildings.Jobs"/>,
        /// D53), where soldiers are taken out of the workforce; this is the whole-town measure D33 used before.
        /// </summary>
        public int StaffingPercent
        {
            get
            {
                int soldiers = Soldiers, adults = Adults;
                if (soldiers == 0) return 100;
                if (adults <= soldiers) return 0;
                return 100 - (soldiers * 100 + adults - 1) / adults;
            }
        }

        /// <summary>
        /// Whether a workplace would work on this turn at the whole-town <see cref="StaffingPercent"/>. Kept for D33's
        /// tests; production uses <see cref="Buildings.Jobs.Works"/>, which follows each building's own staff (D53).
        /// </summary>
        public bool Works(int buildingId, int turn)
        {
            var control = _world.Control;
            if (control != null && control.EnemyCount > 0)
            {
                var b = _world.Buildings.Get(buildingId);
                if (b != null && control.AnyEnemy(b.Origin.X, b.Origin.Y, b.Footprint)) return false;   // behind enemy lines (D45)
            }
            int s = StaffingPercent;
            if (s >= 100) return true;
            if (s <= 0) return false;
            long t = (long)turn + (long)(buildingId & 0xFFFF) * 37;
            return (t + 1) * s / 100 > t * s / 100;
        }

        /// <summary>Gold the army costs a month at its present strength.</summary>
        public int MonthlyPay
        {
            get { int tenths = 0; foreach (var f in _formations) tenths += PayTenths(f); return (tenths + 9) / 10; }
        }

        /// <summary>Extra food units a month soldiers eat on top of the ordinary ration everyone eats.</summary>
        public int ExtraRations => Soldiers * (RationPercent - 100) / 100;

        /// <summary>Headquarters (principia) with a road.</summary>
        public int Headquarters => CountWorking(HeadquartersId);
        public bool HasArmory => CountWorking(ArmoryId) > 0;

        /// <summary>Recruits that can be trained a day: the levy, plus each headquarters.</summary>
        public int TrainingPerDay
        {
            get
            {
                int perHq = TrainingPerHeadquarters * (Knows(TechId.StandingArmy) ? 2 : 1);
                return LevyPerDay + Headquarters * perHq + (_world.Court?.ExtraTrainingPerDay ?? 0)   // Marshal (D42)
                    + (_world.Provinces?.LevyTrainingPerDay ?? 0);   // levying tributaries (D52)
            }
        }

        public int MoraleCap => MoraleCeiling + (Knows(TechId.Drill) ? DrillMoraleBonus : 0);

        /// <summary>A formation's morale ceiling: the army's, raised by its general (D42).</summary>
        public int MoraleCapOf(Formation f) => MoraleCap + (_world.Court?.GeneralMoraleBonus(f.Id) ?? 0);

        /// <summary>% off soldiers' pay from the Treasurer (D42).</summary>
        public int PaySavingPercent => _world.Court?.GoldSavingPercent ?? 0;

        private int PayTenths(Formation f)
        {
            int tenths = f.Strength * f.Type.PayPerTen;
            return tenths - tenths * PaySavingPercent / 100;
        }

        /// <summary>Gold paid out last month, and gold that was owed but not there.</summary>
        public int PaidLastMonth { get; private set; }
        public int UnpaidLastMonth { get; private set; }
        public bool HungryLastMonth { get; private set; }

        public int SiegeTrain(SiegeEngine e) => _siegeTrain[(int)e];
        /// <summary>Engines ordered and not finished, the first one being built.</summary>
        public IReadOnlyList<SiegeEngine> SiegeQueue => _queue;
        /// <summary>Days of work done on the first engine in the queue.</summary>
        public int SiegeProgress { get; private set; }
        /// <summary>Engineers in formations of at least <see cref="MinEngineers"/> men.</summary>
        public bool HasEngineers
        {
            get { foreach (var f in _formations) if (f.Kind == UnitKind.Engineers && f.Strength >= MinEngineers) return true; return false; }
        }

        public bool Knows(TechId id) => _world.Research == null ? id == TechId.None : _world.Research.Knows(id);

        public Formation Find(int id)
        {
            foreach (var f in _formations) if (f.Id == id) return f;
            return null;
        }

        /// <summary>Whether this kind of troops can be raised now, and why not.</summary>
        public CommandResult CanRaise(UnitKind kind)
        {
            var t = UnitTypes.Get(kind);
            if (!Knows(t.Tech)) return CommandResult.Reject($"{t.Name} need {TechTree.Get(t.Tech).Name}");
            if (t.NeedsHeadquarters && Headquarters == 0) return CommandResult.Reject($"{t.Name} need a headquarters (principia) by a road");
            if (t.NeedsArmory && !HasArmory) return CommandResult.Reject($"{t.Name} need an armory by a road");
            if (_formations.Count >= MaxFormations) return CommandResult.Reject($"At most {MaxFormations} formations");
            if (Soldiers >= MaxSoldiers) return CommandResult.Reject($"No men to spare: at most one person in {MaxShare} can serve");
            return CommandResult.Ok;
        }

        public CommandResult CanBuild(SiegeEngine engine)
        {
            var e = SiegeEngines.Get(engine);
            if (!Knows(e.Tech)) return CommandResult.Reject($"{e.Name} need {TechTree.Get(e.Tech).Name}");
            if (e.NeedsEngineers && !HasEngineers) return CommandResult.Reject($"Needs engineers: a formation of at least {MinEngineers}");
            if (_queue.Count >= MaxSiegeQueue) return CommandResult.Reject("The engineers' yard is full");
            foreach (var k in e.Cost)
                if (_world.Stockpile.Amount(k.Kind) < k.Units) return CommandResult.Reject($"Needs {k.Units} {ResourceKinds.Name(k.Kind).ToLowerInvariant()}");
            return CommandResult.Ok;
        }

        // ---- Changing (through commands and the scheduler) ----

        internal Formation Raise(UnitKind kind)
        {
            var t = UnitTypes.Get(kind);
            int n = ++_raisedOfKind[(int)kind];
            var f = new Formation(_nextId++, $"{Ordinal(n)} {t.Name}", kind, _world.Date.Day, StartMorale);
            _formations.Add(f);
            Revision++;
            return f;
        }

        internal void Disband(int id)
        {
            var f = Find(id);
            if (f == null) return;
            _formations.Remove(f);   // the men go back to work; their kit is not returned
            Revision++;
        }

        internal void OrderEngine(SiegeEngine engine)
        {
            foreach (var k in SiegeEngines.Get(engine).Cost) _world.Stockpile.TryTake(k.Kind, k.Units);
            _queue.Add(engine);
            Revision++;
        }

        public void Daily()
        {
            Recruit();
            BuildEngines();
        }

        /// <summary>Formations fill in the order they were raised, as far as men, training places and kit allow.</summary>
        private void Recruit()
        {
            int places = TrainingPerDay, soldiers = Soldiers, max = MaxSoldiers;
            bool hq = Headquarters > 0, armory = HasArmory;
            var store = _world.Stockpile;
            foreach (var f in _formations)
            {
                var t = f.Type;
                f.MissingKit = ResourceKind.None;
                if (!f.AtHome) continue;   // away: recruits wait for it to come home
                if (f.Full) { f.Hold = RecruitHold.Full; continue; }
                if (t.NeedsHeadquarters && !hq) { f.Hold = RecruitHold.NoHeadquarters; continue; }
                if (t.NeedsArmory && !armory) { f.Hold = RecruitHold.NoArmory; continue; }
                f.Hold = RecruitHold.None;
                while (!f.Full)
                {
                    if (soldiers >= max) { f.Hold = RecruitHold.NoMen; break; }
                    if (places <= 0) { f.Hold = RecruitHold.NoTraining; break; }
                    var missing = ResourceKind.None;
                    foreach (var k in t.Kit) if (store.Amount(k.Kind) < k.Units) { missing = k.Kind; break; }
                    if (missing != ResourceKind.None) { f.Hold = RecruitHold.NoKit; f.MissingKit = missing; break; }
                    foreach (var k in t.Kit) store.TryTake(k.Kind, k.Units);
                    f.Strength++;
                    f.Recruited++;
                    soldiers++;
                    places--;
                    Revision++;
                }
                if (f.Full) f.Hold = RecruitHold.Full;
            }
        }

        /// <summary>The whole siege train leaves with an expedition (D39); returns what went.</summary>
        internal int[] TakeSiegeTrain()
        {
            var taken = (int[])_siegeTrain.Clone();
            Array.Clear(_siegeTrain, 0, _siegeTrain.Length);
            Revision++;
            return taken;
        }

        internal void ReturnSiegeTrain(int[] engines)
        {
            if (engines == null) return;
            for (int i = 0; i < engines.Length && i < _siegeTrain.Length; i++) _siegeTrain[i] += engines[i];
            Revision++;
        }

        internal void Touch() => Revision++;

        private void BuildEngines()
        {
            if (_queue.Count == 0) return;
            var e = SiegeEngines.Get(_queue[0]);
            if (e.NeedsEngineers && !HasEngineers) return;
            SiegeProgress++;
            if (SiegeProgress < e.Days) return;
            _siegeTrain[(int)e.Engine]++;
            _queue.RemoveAt(0);
            SiegeProgress = 0;
            Revision++;
        }

        /// <summary>Pay day: each formation in turn is paid in gold if there is enough; then morale, experience, desertion.</summary>
        public void Monthly()
        {
            var store = _world.Stockpile;
            HungryLastMonth = _world.Food != null && _world.Food.ShortLastMonth > 0;
            int paid = 0, unpaid = 0;
            int expGain = Knows(TechId.Drill) ? 2 : 1;
            int desertBelow = Knows(TechId.StandingArmy) ? StandingArmyDesertBelow : DesertBelow;
            foreach (var f in _formations)
            {
                f.PayCarry += PayTenths(f);
                int owed = f.PayCarry / 10;
                f.PayCarry -= owed * 10;
                int morale = f.Morale, cap = MoraleCapOf(f);
                if (owed == 0 || store.TryTake(ResourceKind.GoldMetal, owed))
                {
                    paid += owed;
                    f.UnpaidMonths = 0;
                    if (morale < cap) morale = Math.Min(cap, morale + PaidMorale);
                }
                else
                {
                    unpaid += owed;   // wages not paid are lost to the men, not owed later
                    f.UnpaidMonths++;
                    morale -= UnpaidMorale;
                }
                if (HungryLastMonth) morale -= HungryMorale;
                f.Morale = Math.Max(0, Math.Min(100, morale));
                if (f.Strength > 0) f.Experience = Math.Min(ExperienceCeiling, Math.Max(f.Experience, f.Experience + expGain));
                if (f.Morale < desertBelow && f.Strength > 0)
                {
                    int gone = Math.Max(1, f.Strength * DesertPercent / 100);
                    f.Strength -= gone;
                    f.Deserted += gone;
                }
            }
            PaidLastMonth = paid;
            UnpaidLastMonth = unpaid;
            Revision++;
        }

        private int CountWorking(string id)
        {
            if (_world.Buildings == null || _world.Farmland == null) return 0;
            int n = 0;
            foreach (var b in _world.Buildings.All)
                if (b.Type.Id == id && _world.Farmland.HasRoad(b)) n++;
            return n;
        }

        public static string Ordinal(int n)
        {
            int t = n % 100;
            string s = t >= 11 && t <= 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
            return n + s;
        }

        public static string HoldText(Formation f) => f.Hold switch
        {
            RecruitHold.Full => "At full strength",
            RecruitHold.NoMen => "Waiting for men: the town can spare no more",
            RecruitHold.NoTraining => "Recruiting, waiting for training places",
            RecruitHold.NoHeadquarters => "Needs a headquarters (principia) by a road",
            RecruitHold.NoArmory => "Needs an armory by a road",
            RecruitHold.NoKit => $"Waiting for {ResourceKinds.Name(f.MissingKit).ToLowerInvariant()}",
            _ => "Recruiting",
        };
    }
}
