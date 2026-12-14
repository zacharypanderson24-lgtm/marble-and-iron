using System;
using System.Collections.Generic;

namespace MarbleIron.Sim.Tech
{
    /// <summary>
    /// Technologies, by id. Numbers are fixed because saves will refer to them: append, never renumber.
    /// 1–31 are the military branch (brief §49); the other branches (agriculture, engineering, economics,
    /// governance, culture) take later ranges.
    /// </summary>
    public enum TechId : byte
    {
        None = 0,
        // Military: troops.
        Archery = 1, Horsemanship = 2, BronzeArmour = 3, Drill = 4, IronWeapons = 5,
        LongPike = 6, StandingArmy = 7, ArmouredCavalry = 8,
        // Military: siege.
        MilitaryEngineering = 16, BatteringRam = 17, Mantlets = 18, TorsionEngines = 19,
        SiegeTowers = 20, StoneThrowers = 21,
        // Military: defence (fortification and holding a city, D37).
        Earthworks = 32, WatchTowers = 33, StoneFortification = 34, BoilingOil = 35, Lilia = 36,
        IronboundGates = 37, TowerArtillery = 38,
    }

    /// <summary>The branches of brief §49. Only Military has technologies so far.</summary>
    public enum TechBranch : byte { Military = 0, Agriculture = 1, Engineering = 2, Economics = 3, Governance = 4, Culture = 5 }

    /// <summary>A column of the tree inside a branch: the military branch has troops, siege and defence.</summary>
    public enum TechLine : byte { Troops = 0, Siege = 1, Defence = 2 }

    /// <summary>One technology: what it costs, what it needs first and what it opens (D34).</summary>
    public sealed class Technology
    {
        public TechId Id { get; }
        public string Name { get; }
        public TechBranch Branch { get; }
        public TechLine Line { get; }
        /// <summary>1–3: how deep in the tree. Sets the cost.</summary>
        public int Tier { get; }
        /// <summary>Research points to finish it.</summary>
        public int Points { get; }
        /// <summary>Gold (metal) paid when research starts.</summary>
        public int Gold { get; }
        public IReadOnlyList<TechId> Requires { get; }
        /// <summary>What it opens, in a few words for the tree.</summary>
        public string Unlocks { get; }

        internal Technology(TechId id, string name, TechLine line, int tier, string unlocks, params TechId[] requires)
        {
            Id = id; Name = name; Branch = TechBranch.Military; Line = line; Tier = tier; Unlocks = unlocks;
            Requires = requires ?? Array.Empty<TechId>();
            Points = TechTree.TierPoints[tier - 1];
            Gold = TechTree.TierGold[tier - 1];
        }

        public override string ToString() => Name;
    }

    /// <summary>
    /// The technology tree (D34). Military branch first: a troops line (equipment, formations, training), a
    /// siege line (military engineering and classical siege equipment, brief §37: no trebuchets or gunpowder) and
    /// a defence line (earthworks, stone fortification and ways of holding a wall, D37).
    /// Every number is PROVISIONAL.
    /// </summary>
    public static class TechTree
    {
        /// <summary>Research points and gold by tier.</summary>
        public static readonly int[] TierPoints = { 90, 240, 480 }, TierGold = { 10, 25, 50 };

        private static readonly Technology[] _all =
        {
            new Technology(TechId.Archery, "Archery", TechLine.Troops, 1, "Archers"),
            new Technology(TechId.Horsemanship, "Horsemanship", TechLine.Troops, 1, "Light cavalry"),
            new Technology(TechId.BronzeArmour, "Bronze armour", TechLine.Troops, 1, "Spearmen"),
            new Technology(TechId.Drill, "Drill", TechLine.Troops, 2, "Morale ceiling +10; experience twice as fast", TechId.BronzeArmour),
            new Technology(TechId.IronWeapons, "Iron weapons", TechLine.Troops, 2, "Heavy infantry", TechId.BronzeArmour),
            new Technology(TechId.LongPike, "Long pike", TechLine.Troops, 2, "Pikemen", TechId.Drill),
            new Technology(TechId.StandingArmy, "Standing army", TechLine.Troops, 3, "Twice the training at each headquarters; men hold on longer unpaid", TechId.Drill),
            new Technology(TechId.ArmouredCavalry, "Armoured cavalry", TechLine.Troops, 3, "Armoured cavalry", TechId.Horsemanship, TechId.IronWeapons),

            new Technology(TechId.MilitaryEngineering, "Military engineering", TechLine.Siege, 1, "Engineers"),
            new Technology(TechId.BatteringRam, "Battering ram", TechLine.Siege, 2, "Battering rams", TechId.MilitaryEngineering),
            new Technology(TechId.Mantlets, "Mantlets", TechLine.Siege, 2, "Mantlets and covered rams", TechId.BatteringRam),
            new Technology(TechId.TorsionEngines, "Torsion engines", TechLine.Siege, 2, "Ballistae", TechId.MilitaryEngineering, TechId.IronWeapons),
            new Technology(TechId.SiegeTowers, "Siege towers", TechLine.Siege, 3, "Siege towers", TechId.Mantlets),
            new Technology(TechId.StoneThrowers, "Stone-throwers", TechLine.Siege, 3, "Stone-throwing engines", TechId.TorsionEngines),

            new Technology(TechId.Earthworks, "Earthworks", TechLine.Defence, 1, "Ditches (fossa) and earth ramparts (agger)"),
            new Technology(TechId.WatchTowers, "Wall towers", TechLine.Defence, 1, "Timber towers: archers shoot further from them"),
            new Technology(TechId.StoneFortification, "Stone fortification", TechLine.Defence, 2, "Stone walls, stone gates", TechId.Earthworks),
            new Technology(TechId.BoilingOil, "Boiling oil and stones", TechLine.Defence, 2, "Men on a gate or wall scald and crush attackers at its foot", TechId.WatchTowers),
            new Technology(TechId.Lilia, "Lilia", TechLine.Defence, 2, "Hidden stake pits in the ditches: they wound and slow attackers", TechId.Earthworks),
            new Technology(TechId.IronboundGates, "Iron-bound gates", TechLine.Defence, 3, "Gates twice as strong", TechId.StoneFortification),
            new Technology(TechId.TowerArtillery, "Tower artillery", TechLine.Defence, 3, "Stone towers with bolt-throwers that shoot at attackers", TechId.StoneFortification, TechId.TorsionEngines),
        };

        private static readonly Dictionary<TechId, Technology> _byId = BuildIndex();

        /// <summary>Every technology, troops line first, each line in tier order.</summary>
        public static IReadOnlyList<Technology> All => _all;

        public static Technology Get(TechId id) => _byId.TryGetValue(id, out var t) ? t : throw new ArgumentOutOfRangeException(nameof(id), id, "No such technology");

        private static Dictionary<TechId, Technology> BuildIndex()
        {
            var d = new Dictionary<TechId, Technology>();
            foreach (var t in _all) d.Add(t.Id, t);
            return d;
        }
    }
}
