using System;
using System.Collections.Generic;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Tech;

namespace MarbleIron.Sim.Military
{
    /// <summary>Classical siege equipment (brief §37). Numbers fixed for saves: append, never renumber.</summary>
    public enum SiegeEngine : byte { Ladders = 0, Ram = 1, Mantlet = 2, CoveredRam = 3, SiegeTower = 4, Ballista = 5, StoneThrower = 6 }

    /// <summary>What it takes to build one engine (D33). Every number is PROVISIONAL.</summary>
    public sealed class SiegeEngineType
    {
        public SiegeEngine Engine { get; }
        public string Name { get; }
        public string Purpose { get; }
        public TechId Tech { get; }
        /// <summary>Days of engineers' work. Ladders need no engineers.</summary>
        public int Days { get; }
        public bool NeedsEngineers => Engine != SiegeEngine.Ladders;
        public IReadOnlyList<Kit> Cost { get; }

        internal SiegeEngineType(SiegeEngine engine, string name, string purpose, TechId tech, int days, params Kit[] cost)
        {
            Engine = engine; Name = name; Purpose = purpose; Tech = tech; Days = days; Cost = cost ?? Array.Empty<Kit>();
        }

        public override string ToString() => Name;
    }

    public static class SiegeEngines
    {
        private static Kit K(ResourceKind k, int n) => new Kit(k, n);

        private static readonly SiegeEngineType[] _all =
        {
            new SiegeEngineType(SiegeEngine.Ladders, "Scaling ladders", "Escalade: climb the wall where it is low and lightly held", TechId.None, 2, K(ResourceKind.Planks, 5)),
            new SiegeEngineType(SiegeEngine.Ram, "Battering ram", "Breaks a closed gate", TechId.BatteringRam, 10, K(ResourceKind.Lumber, 10), K(ResourceKind.IronMetal, 5)),
            new SiegeEngineType(SiegeEngine.Mantlet, "Mantlet", "Moving screen that covers men approaching the wall", TechId.Mantlets, 5, K(ResourceKind.Planks, 10), K(ResourceKind.Leather, 5)),
            new SiegeEngineType(SiegeEngine.CoveredRam, "Covered ram", "A ram under a hide roof: works on gates and walls under fire", TechId.Mantlets, 15, K(ResourceKind.Lumber, 10), K(ResourceKind.Planks, 20), K(ResourceKind.IronMetal, 5), K(ResourceKind.Leather, 10)),
            new SiegeEngineType(SiegeEngine.SiegeTower, "Siege tower", "Puts men on top of the wall", TechId.SiegeTowers, 30, K(ResourceKind.Planks, 60), K(ResourceKind.IronMetal, 10), K(ResourceKind.Leather, 20)),
            new SiegeEngineType(SiegeEngine.Ballista, "Ballista", "Torsion bolt-thrower: clears defenders from the wall", TechId.TorsionEngines, 15, K(ResourceKind.Planks, 15), K(ResourceKind.IronMetal, 5), K(ResourceKind.Leather, 5)),
            new SiegeEngineType(SiegeEngine.StoneThrower, "Stone-thrower", "Torsion engine that batters walls and towers from afar", TechId.StoneThrowers, 25, K(ResourceKind.Planks, 30), K(ResourceKind.IronMetal, 10), K(ResourceKind.Leather, 10)),
        };

        public static IReadOnlyList<SiegeEngineType> All => _all;

        public static SiegeEngineType Get(SiegeEngine engine)
        {
            int i = (int)engine;
            if (i < 0 || i >= _all.Length) throw new ArgumentOutOfRangeException(nameof(engine));
            return _all[i];
        }
    }
}
