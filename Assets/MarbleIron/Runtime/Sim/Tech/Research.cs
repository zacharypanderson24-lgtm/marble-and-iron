using System;
using System.Collections.Generic;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Economy;

namespace MarbleIron.Sim.Tech
{
    /// <summary>
    /// What the settlement knows and what it is researching (D34). One technology at a time: starting it pays its
    /// gold, then research points come in every day until it is done. Points a day: a base for the founding
    /// families' craftsmen plus one per <see cref="EducatedPerPoint"/> merchants and aristocrats (the educated
    /// classes) until schools and scholars exist. PROVISIONAL numbers.
    /// </summary>
    public sealed class Research
    {
        public const int BasePointsPerDay = 2, EducatedPerPoint = 25;

        private readonly World _world;
        private readonly HashSet<TechId> _known = new HashSet<TechId>();

        public Research(World world) { _world = world ?? throw new ArgumentNullException(nameof(world)); }

        public static void Register(Simulation sim)
        {
            if (sim.World.Research == null) return;
            sim.Scheduler.Daily("research", w => w.Research.Daily());
        }

        /// <summary>The technology being researched, or None.</summary>
        public TechId Current { get; private set; }
        /// <summary>Points put into <see cref="Current"/> so far.</summary>
        public int Progress { get; private set; }
        /// <summary>Bumped whenever something is learnt or started, for views.</summary>
        public int Revision { get; private set; }

        public bool Knows(TechId id) => id == TechId.None || _known.Contains(id);
        public int KnownCount => _known.Count;

        public int PointsPerDay
        {
            get
            {
                var pop = _world.Population;
                int educated = pop == null ? 0 : pop.Count(SocialClass.Merchants) + pop.Count(SocialClass.Aristocracy);
                return BasePointsPerDay + educated / EducatedPerPoint;
            }
        }

        /// <summary>Every prerequisite known and not known itself.</summary>
        public bool CanResearch(TechId id)
        {
            if (id == TechId.None || Knows(id)) return false;
            foreach (var r in TechTree.Get(id).Requires) if (!Knows(r)) return false;
            return true;
        }

        /// <summary>Days left on the current research at today's rate (0 when idle).</summary>
        public int DaysLeft => Current == TechId.None ? 0 : (TechTree.Get(Current).Points - Progress + PointsPerDay - 1) / PointsPerDay;

        internal CommandResult CheckStart(TechId id)
        {
            if (id == TechId.None) return CommandResult.Reject("Choose a technology");
            var t = TechTree.Get(id);
            if (Knows(id)) return CommandResult.Reject(t.Name + " is already known");
            if (Current == id) return CommandResult.Reject(t.Name + " is already being researched");
            if (Current != TechId.None) return CommandResult.Reject("Already researching " + TechTree.Get(Current).Name);
            foreach (var r in t.Requires)
                if (!Knows(r)) return CommandResult.Reject("Needs " + TechTree.Get(r).Name + " first");
            if (_world.Stockpile.Amount(ResourceKind.GoldMetal) < t.Gold) return CommandResult.Reject($"Needs {t.Gold} gold");
            return CommandResult.Ok;
        }

        internal void Start(TechId id)
        {
            _world.Stockpile.TryTake(ResourceKind.GoldMetal, TechTree.Get(id).Gold);
            Current = id;
            Progress = 0;
            Revision++;
        }

        /// <summary>Stops the current research. The gold is not refunded and the progress is lost.</summary>
        internal void Abandon()
        {
            Current = TechId.None;
            Progress = 0;
            Revision++;
        }

        /// <summary>Marks a technology known at once, prerequisites and all. For tests and future scenarios.</summary>
        public void Grant(TechId id)
        {
            if (id == TechId.None) return;
            foreach (var r in TechTree.Get(id).Requires) Grant(r);
            if (_known.Add(id)) Revision++;
            if (Current == id) Abandon();
        }

        public void Daily()
        {
            if (Current == TechId.None) return;
            Progress += PointsPerDay;
            if (Progress < TechTree.Get(Current).Points) return;
            _known.Add(Current);
            Current = TechId.None;
            Progress = 0;
            Revision++;
        }
    }
}
