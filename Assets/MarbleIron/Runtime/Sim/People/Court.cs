using System;
using System.Collections.Generic;
using MarbleIron.Core;
using MarbleIron.Sim.Geography;
using MarbleIron.Sim.Military;

namespace MarbleIron.Sim.People
{
    /// <summary>
    /// The settlement's important people (D42, brief §20–23, §26): a small pool of characters, a council of five
    /// advisers, governors of the settlements of your realm on the world map and generals of your formations.
    /// Characters arrive, age, gain skill in office and die; posts they leave fall empty. Each post turns one skill
    /// into a real effect elsewhere in the simulation, read through the methods below. Engine-free; changed only
    /// by commands and the scheduled tasks <see cref="Register"/> adds. Every number is PROVISIONAL.
    /// </summary>
    public sealed class Court
    {
        public const int StartingPool = 7, MaxLiving = 20, MinFree = 4;
        /// <summary>Starting skills: 1 + 0–4 before the archetype boost, at most <see cref="Character.MaxSkill"/>.</summary>
        public const int BaseSkillMin = 1, BaseSkillSpread = 5;
        /// <summary>A skill used in a post goes up by 1 every this many whole years served.</summary>
        public const int YearsPerSkillPoint = 2;

        // What one point of the post's skill does (all PROVISIONAL).
        /// <summary>Steward: mines, quarries, lumberyards and workshops make this many % more per Administration point.</summary>
        public const int StewardOutputPerPoint = 3;
        /// <summary>Treasurer: soldiers' pay and research fees cost this many % less per Commerce point.</summary>
        public const int TreasurerSavingPerPoint = 3;
        /// <summary>Marshal: one more recruit trained a day per this many Military points; the levy is this many % stronger per point.</summary>
        public const int MarshalPointsPerRecruit = 2, MarshalLevyPerPoint = 5;
        /// <summary>Envoy: a settlement you march on resists this many % less, and the march needs this many % less grain, per Diplomacy point.</summary>
        public const int EnvoyPerPoint = 3;
        /// <summary>High Priest: research points come in this many % faster per Influence point (temple learning).</summary>
        public const int HighPriestResearchPerPoint = 4;
        /// <summary>Governor: the settlement pays this many % more tribute per Administration point, and grows Influence/2 % more a year.</summary>
        public const int GovernorTributePerPoint = 5;
        /// <summary>General: the formation's morale ceiling is this much higher per Military point, and in battle it fights with this much more experience per point.</summary>
        public const int GeneralMoralePerPoint = 2, GeneralBattleExperiencePerPoint = 3;

        private readonly World _world;
        private readonly List<Character> _all = new List<Character>();
        private readonly HashSet<string> _usedNames = new HashSet<string>();
        private readonly Pcg32 _rng;

        public Court(World world)
        {
            _world = world ?? throw new ArgumentNullException(nameof(world));
            _rng = new Pcg32(world.Seed, RandomStreams.Characters);
            // One of each archetype, so every seat has someone suited to it, then a couple more.
            foreach (var a in Archetypes.All) Add(a, 22 + _rng.NextInt(29), "Entered public life");
            for (int i = Archetypes.All.Length; i < StartingPool; i++) Add(RandomArchetype(), 22 + _rng.NextInt(29), "Entered public life");
        }

        public static void Register(Simulation sim)
        {
            if (sim.World.Court == null) return;
            sim.Scheduler.Daily("court", w => w.Court.Daily());
            sim.Scheduler.Yearly("court year", w => w.Court.Yearly(), dayOfYear: 120);
        }

        // ---- Reading ----

        /// <summary>Everyone, the dead included (for histories), in the order they arrived.</summary>
        public IReadOnlyList<Character> All => _all;
        public int Revision { get; private set; }

        public IEnumerable<Character> Living
        {
            get { foreach (var c in _all) if (c.InCourt) yield return c; }
        }

        /// <summary>Your people: the living who have not risen against you (D52).</summary>
        public int LivingCount { get { int n = 0; foreach (var c in _all) if (c.InCourt) n++; return n; } }

        /// <summary>Those who rose against you and rule a settlement of their own (D52).</summary>
        public IEnumerable<Character> Rebels
        {
            get { foreach (var c in _all) if (c.Alive && c.RebelOf >= 0) yield return c; }
        }

        public Character Find(int id) => id >= 0 && id < _all.Count ? _all[id] : null;

        public Character HolderOf(Post p)
        {
            if (p.IsNone) return null;
            foreach (var c in _all) if (c.Alive && c.Post == p) return c;
            return null;
        }

        public Character Adviser(Seat s) => HolderOf(Post.Council(s));
        public Character GovernorOf(int settlementId) => HolderOf(Post.Governor(settlementId));
        public Character GeneralOf(int formationId) => HolderOf(Post.General(formationId));

        /// <summary>The seat holder's skill for the seat, or 0 when it is empty.</summary>
        public int SeatSkill(Seat s) => Adviser(s)?.SkillOf(Archetypes.SeatSkill(s)) ?? 0;

        // ---- Effects, read by the rest of the simulation ----

        /// <summary>Extra % output at mines, quarries, lumberyards and workshops (Steward).</summary>
        public int OutputBonusPercent => SeatSkill(Seat.Steward) * StewardOutputPerPoint;
        /// <summary>% off soldiers' pay and research fees (Treasurer).</summary>
        public int GoldSavingPercent => SeatSkill(Seat.Treasurer) * TreasurerSavingPerPoint;
        /// <summary>Extra recruits trained a day (Marshal).</summary>
        public int ExtraTrainingPerDay => SeatSkill(Seat.Marshal) / MarshalPointsPerRecruit;
        /// <summary>Extra % strength of the levy that conquers on the world map (Marshal).</summary>
        public int LevyBonusPercent => SeatSkill(Seat.Marshal) * MarshalLevyPerPoint;
        /// <summary>% off the defence of a settlement you march on and the grain the march needs (Envoy).</summary>
        public int ConquestDiscountPercent => SeatSkill(Seat.Envoy) * EnvoyPerPoint;
        /// <summary>Extra % research points (High Priest).</summary>
        public int ResearchBonusPercent => SeatSkill(Seat.HighPriest) * HighPriestResearchPerPoint;

        /// <summary>Extra % tribute a governed settlement pays.</summary>
        public int GovernorTributePercent(int settlementId) =>
            (GovernorOf(settlementId)?.SkillOf(Skill.Administration) ?? 0) * GovernorTributePerPoint;

        /// <summary>Extra yearly growth of a governed settlement, in %: the governor's Influence / 2.</summary>
        public int GovernorGrowthPercent(int settlementId) => (GovernorOf(settlementId)?.SkillOf(Skill.Influence) ?? 0) / 2;

        public int GeneralMoraleBonus(int formationId) =>
            (GeneralOf(formationId)?.SkillOf(Skill.Military) ?? 0) * GeneralMoralePerPoint;

        public int GeneralBattleExperience(int formationId) =>
            (GeneralOf(formationId)?.SkillOf(Skill.Military) ?? 0) * GeneralBattleExperiencePerPoint;

        /// <summary>What a seat does at a given skill, for the council screen.</summary>
        public static string SeatEffect(Seat seat, int skill) => seat switch
        {
            Seat.Steward => $"+{skill * StewardOutputPerPoint}% output at mines, quarries, lumberyards and workshops",
            Seat.Treasurer => $"-{skill * TreasurerSavingPerPoint}% soldiers' pay and research fees",
            Seat.Marshal => $"+{skill / MarshalPointsPerRecruit} recruits trained a day, +{skill * MarshalLevyPerPoint}% levy strength for conquest",
            Seat.Envoy => $"-{skill * EnvoyPerPoint}% resistance and grain when you conquer a settlement",
            _ => $"+{skill * HighPriestResearchPerPoint}% research points",
        };

        public static string GovernorEffect(int administration, int influence) =>
            $"+{administration * GovernorTributePerPoint}% tribute, +{influence / 2}% growth a year, +{influence / 3} contentment a month";

        public static string GeneralEffect(int military) =>
            $"+{military * GeneralMoralePerPoint} morale ceiling, +{military * GeneralBattleExperiencePerPoint} experience in battle";

        /// <summary>
        /// <paramref name="amount"/> changed by <paramref name="percent"/>, with the fraction paid out on the right share
        /// of turns (+30% on 4 a day is 5.2: 6 on one day in 5, 5 on the others). Deterministic, spread by
        /// <paramref name="salt"/> so sites don't all get their extra on the same day.
        /// </summary>
        public static int Scale(int amount, int percent, long turn, int salt = 0)
        {
            if (percent == 0 || amount <= 0) return amount;
            long whole = (long)amount * (100 + percent);
            if (whole <= 0) return 0;
            int result = (int)(whole / 100), frac = (int)(whole % 100);
            long t = turn + (long)(salt & 0xFFFF) * 37;
            if (t < 0) t = -t;
            if ((t + 1) * frac / 100 > t * frac / 100) result++;
            return result;
        }

        /// <summary>A workplace's output today with the Steward's bonus.</summary>
        public int Output(int amount, int buildingId) => Scale(amount, OutputBonusPercent, _world.Date.Day, buildingId);

        // ---- Appointments ----

        public CommandResult CanAppoint(int characterId, Post post)
        {
            var c = Find(characterId);
            if (c == null || !c.Alive) return CommandResult.Reject("No such person");
            if (!c.InCourt) return CommandResult.Reject(c.Name + " has risen against you");
            if (c.Post == post) return CommandResult.Reject(c.Name + " already holds it");
            switch (post.Kind)
            {
                case PostKind.Council:
                    if (post.Target < 0 || post.Target >= Archetypes.Seats.Length) return CommandResult.Reject("No such seat");
                    break;
                case PostKind.Governor:
                    var s = Settlement(post.Target);
                    if (s == null) return CommandResult.Reject("No such settlement");
                    if (s.IsPlayerHome) return CommandResult.Reject("You govern your home yourself");
                    if (!_world.Politics.InPlayerRealm(s)) return CommandResult.Reject(s.Name + " is not part of your realm");
                    break;
                case PostKind.General:
                    if (_world.Army?.Find(post.Target) == null) return CommandResult.Reject("No such formation");
                    break;
                default:
                    return CommandResult.Reject("Choose a post");
            }
            return CommandResult.Ok;
        }

        /// <summary>Gives <paramref name="post"/> to the character. Whoever held it steps down; the character leaves any other post.</summary>
        internal void Appoint(int characterId, Post post)
        {
            var c = Find(characterId);
            var holder = HolderOf(post);
            if (holder != null && holder != c) StepDown(holder, "Replaced as " + PostName(post));
            if (!c.Post.IsNone) StepDown(c, null);
            c.Post = post;
            c.PostSince = _world.Date.Day;
            Redress(c);
            Log(c, "Appointed " + PostName(post));
            Revision++;
        }

        internal void Dismiss(int characterId, string why = null)
        {
            var c = Find(characterId);
            if (c == null || c.Post.IsNone) return;
            StepDown(c, why ?? "Left office as " + PostName(c.Post));
            Revision++;
        }

        /// <summary>A governor rises with his settlement (D52): he leaves your court and rules it against you.</summary>
        internal void Rebel(Character c, MapSettlement s)
        {
            Log(c, $"Rose against you and rules {s.Name}");
            c.Post = Post.None;
            c.PostSince = _world.Date.Day;
            c.RebelOf = s.Id;
            Revision++;
        }

        private void StepDown(Character c, string why)
        {
            if (why != null) Log(c, why);
            c.Post = Post.None;
            c.PostSince = _world.Date.Day;
            Redress(c);
            Revision++;
        }

        private static void Redress(Character c)
        {
            var dress = Archetypes.DressFor(c.Post, c.Background);
            if (dress == c.Dress) return;
            c.Dress = dress;
            c.WardrobeRevision++;
        }

        /// <summary>"Steward", "Governor of Tarsa", "General of the 1st Spearmen".</summary>
        public string PostName(Post p)
        {
            switch (p.Kind)
            {
                case PostKind.Council: return Archetypes.Name(p.Seat);
                case PostKind.Governor: return "Governor of " + (Settlement(p.Target)?.Name ?? "a lost settlement");
                case PostKind.General: return "General of the " + (_world.Army?.Find(p.Target)?.Name ?? "disbanded formation");
                default: return "Out of office";
            }
        }

        private MapSettlement Settlement(int id) =>
            _world.Politics != null && id >= 0 && id < _world.Politics.Settlements.Count ? _world.Politics.Settlements[id] : null;

        // ---- Scheduled ----

        /// <summary>Posts whose formation was disbanded or whose settlement left the realm fall empty.</summary>
        public void Daily()
        {
            foreach (var c in _all)
            {
                if (!c.Alive || c.Post.IsNone) continue;
                if (c.RebelOf >= 0) continue;
                if (c.Post.Kind == PostKind.General && _world.Army?.Find(c.Post.Target) == null)
                    StepDown(c, "Left command: the formation was disbanded");
                else if (c.Post.Kind == PostKind.Governor)
                {
                    var s = Settlement(c.Post.Target);
                    if (s == null || s.IsPlayerHome || !_world.Politics.InPlayerRealm(s))
                        StepDown(c, "Recalled: the settlement left your realm");
                }
            }
        }

        /// <summary>Once a year: service makes people better at their posts; the old may die; new people enter public life.</summary>
        public void Yearly()
        {
            int day = _world.Date.Day;
            foreach (var c in _all)
            {
                if (!c.Alive) continue;
                if (!c.Post.IsNone && day - c.PostSince >= GameDate.DaysPerYear)
                {
                    c.YearsServed++;
                    if (c.YearsServed % YearsPerSkillPoint == 0)
                    {
                        var s = c.Post.Skill;
                        if (c.Skills[(int)s] < Character.MaxSkill)
                        {
                            c.Skills[(int)s]++;
                            Log(c, Archetypes.Name(s) + " grew to " + c.Skills[(int)s] + " in office");
                        }
                    }
                }
                int age = c.AgeOn(day);
                if (_rng.NextInt(1000) < DeathPerMille(age))
                {
                    c.Alive = false;
                    c.DiedDay = day;
                    if (!c.Post.IsNone) Log(c, "Died in office as " + PostName(c.Post) + ", aged " + age);
                    else Log(c, "Died, aged " + age);
                    c.Post = Post.None;
                }
            }

            int free = 0, living = 0;
            foreach (var c in _all) if (c.InCourt) { living++; if (c.Post.IsNone) free++; }
            int arrivals = 1 + (free < MinFree ? MinFree - free : 0);
            for (int i = 0; i < arrivals && living < MaxLiving; i++, living++) Add(RandomArchetype(), 18 + _rng.NextInt(13), "Entered public life");
            Revision++;
        }

        /// <summary>Chance of dying in a year, per thousand: 5 under 50, then 10 + 5 a year over 50 (60: 6%, 70: 11%).</summary>
        public static int DeathPerMille(int age) => age < 50 ? 5 : 10 + (age - 50) * 5;

        private Archetype RandomArchetype() => Archetypes.All[_rng.NextInt(Archetypes.All.Length)];

        private Character Add(Archetype background, int age, string note)
        {
            int id = _all.Count;
            int birth = _world.Date.Day - age * GameDate.DaysPerYear - _rng.NextInt(GameDate.DaysPerYear);
            ulong look = StableHash.Combine(StableHash.Combine(_world.Seed, 0xC0DE), (ulong)id);
            var c = new Character(id, CharacterNames.New(_rng, _usedNames), background, birth, look);
            foreach (var s in Archetypes.Skills)
                c.Skills[(int)s] = Math.Min(Character.MaxSkill, BaseSkillMin + _rng.NextInt(BaseSkillSpread) + Archetypes.Boost(background, s));
            _all.Add(c);
            Log(c, note);
            Revision++;
            return c;
        }

        private void Log(Character c, string text) => c.History.Add(new CharacterEvent(_world.Date.Day, text));

        /// <summary>For tests: sets a skill directly.</summary>
        public void SetSkill(int characterId, Skill s, int value) { Find(characterId).Skills[(int)s] = value; Revision++; }
    }

    /// <summary>Gives a character a post (D42): a council seat, a governorship or command of a formation.</summary>
    public sealed class AppointCommand : ICommand
    {
        public readonly int CharacterId;
        public readonly Post Post;
        public AppointCommand(int characterId, Post post) { CharacterId = characterId; Post = post; }

        public CommandResult Validate(World world) =>
            world.Court == null ? CommandResult.Reject("No court in this world") : world.Court.CanAppoint(CharacterId, Post);

        public void Apply(World world) => world.Court.Appoint(CharacterId, Post);
    }

    /// <summary>Takes a character out of office.</summary>
    public sealed class DismissCommand : ICommand
    {
        public readonly int CharacterId;
        public DismissCommand(int characterId) { CharacterId = characterId; }

        public CommandResult Validate(World world)
        {
            var c = world.Court?.Find(CharacterId);
            if (c == null || !c.Alive) return CommandResult.Reject("No such person");
            return c.Post.IsNone ? CommandResult.Reject(c.Name + " holds no post") : CommandResult.Ok;
        }

        public void Apply(World world) => world.Court.Dismiss(CharacterId);
    }
}
