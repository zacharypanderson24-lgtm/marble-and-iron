using System;
using System.Collections.Generic;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Tech;

namespace MarbleIron.Sim.Military
{
    /// <summary>Kinds of troops (brief §31). Numbers are fixed for saves: append, never renumber.</summary>
    public enum UnitKind : byte
    {
        Militia = 0, Slingers = 1, Archers = 2, Spearmen = 3, HeavyInfantry = 4, Pikemen = 5,
        LightCavalry = 6, ArmouredCavalry = 7, Engineers = 8,
        // TEMP stub of the army thread's baggage kinds (replaced when their commit is merged).
        PackDonkey = 9, PackMule = 10, OxCart = 11, HorseWagon = 12,
    }

    /// <summary>What a kind of troops is for on the field; each has a different job, not just bigger numbers.</summary>
    public enum UnitRole : byte { Line = 0, Skirmish = 1, Missile = 2, Shock = 3, Cavalry = 4, Engineering = 5, Baggage = 6 }

    /// <summary>One piece of kit a recruit needs, taken from the stockpile when he joins.</summary>
    public readonly struct Kit
    {
        public readonly ResourceKind Kind;
        public readonly int Units;
        public Kit(ResourceKind kind, int units) { Kind = kind; Units = units; }
    }

    /// <summary>What the simulation knows about a kind of troops (D33). Every number is PROVISIONAL.</summary>
    public sealed class UnitType
    {
        public UnitKind Kind { get; }
        public string Name { get; }
        public UnitRole Role { get; }
        /// <summary>One line on what they are for.</summary>
        public string Purpose { get; }
        /// <summary>Men in a full formation of this kind.</summary>
        public int Size { get; }
        /// <summary>Gold a month for every ten men.</summary>
        public int PayPerTen { get; }
        /// <summary>Kit per recruit, from the stockpile.</summary>
        public IReadOnlyList<Kit> Kit { get; }
        /// <summary>The technology that opens them; None for troops every settlement can raise.</summary>
        public TechId Tech { get; }
        /// <summary>Needs a headquarters (principia) to raise and train; the citizen levy doesn't.</summary>
        public bool NeedsHeadquarters { get; }
        /// <summary>Needs an armory to fit out.</summary>
        public bool NeedsArmory { get; }
        /// <summary>1–5 for battles (Milestone 4): close fighting, shooting, holding, speed.</summary>
        public int Melee { get; }
        public int Ranged { get; }
        public int Defence { get; }
        public int Speed { get; }
        // TEMP stub of the army thread's baggage fields.
        public int Carry { get; internal set; }
        public int MarchKm { get; internal set; } = 25;
        public bool SureFooted { get; internal set; }
        public bool IsBaggage => Role == UnitRole.Baggage;
        public int CarryPerFormation => Carry * Size;

        internal UnitType(UnitKind kind, string name, UnitRole role, string purpose, int size, int payPerTen, TechId tech,
            bool hq, bool armory, int melee, int ranged, int defence, int speed, params Kit[] kit)
        {
            Kind = kind; Name = name; Role = role; Purpose = purpose; Size = size; PayPerTen = payPerTen; Tech = tech;
            NeedsHeadquarters = hq; NeedsArmory = armory;
            Melee = melee; Ranged = ranged; Defence = defence; Speed = speed;
            Kit = kit ?? Array.Empty<Kit>();
        }

        public override string ToString() => Name;
    }

    public static class UnitTypes
    {
        private static Kit K(ResourceKind k, int n) => new Kit(k, n);

        private static readonly UnitType[] _all =
        {
            new UnitType(UnitKind.Militia, "Militia", UnitRole.Line, "Citizen levy with spear and shield: cheap, brittle, raised anywhere",
                80, 1, TechId.None, false, false, 2, 0, 2, 2),
            new UnitType(UnitKind.Slingers, "Slingers", UnitRole.Skirmish, "Light skirmishers who harass from range and run from a charge",
                40, 1, TechId.None, false, false, 1, 2, 1, 4),
            new UnitType(UnitKind.Archers, "Archers", UnitRole.Missile, "Massed shooting from walls and behind the line",
                40, 2, TechId.Archery, true, false, 1, 4, 1, 3, K(ResourceKind.Planks, 1)),
            new UnitType(UnitKind.Spearmen, "Spearmen", UnitRole.Line, "Bronze-armoured line that holds ground",
                80, 2, TechId.BronzeArmour, true, true, 3, 0, 4, 2, K(ResourceKind.CopperMetal, 1), K(ResourceKind.Planks, 1), K(ResourceKind.Leather, 1)),
            new UnitType(UnitKind.HeavyInfantry, "Heavy infantry", UnitRole.Shock, "Iron-armed swordsmen with javelins who break lines and storm breaches",
                80, 3, TechId.IronWeapons, true, true, 5, 1, 4, 2, K(ResourceKind.IronMetal, 2), K(ResourceKind.Leather, 1)),
            new UnitType(UnitKind.Pikemen, "Pikemen", UnitRole.Line, "Deep pike block: nothing charges it from the front, slow to turn",
                80, 2, TechId.LongPike, true, true, 3, 0, 5, 1, K(ResourceKind.Planks, 2), K(ResourceKind.IronMetal, 1)),
            new UnitType(UnitKind.LightCavalry, "Light cavalry", UnitRole.Cavalry, "Fast scouts and raiders; chase skirmishers, cut supply",
                30, 4, TechId.Horsemanship, true, false, 2, 2, 1, 5, K(ResourceKind.Horses, 1), K(ResourceKind.Leather, 1)),
            new UnitType(UnitKind.ArmouredCavalry, "Armoured cavalry", UnitRole.Cavalry, "Heavy horsemen who hit flanks and rear",
                30, 6, TechId.ArmouredCavalry, true, true, 5, 0, 4, 4, K(ResourceKind.Horses, 1), K(ResourceKind.IronMetal, 2), K(ResourceKind.Leather, 1)),
            new UnitType(UnitKind.Engineers, "Engineers", UnitRole.Engineering, "Build siege engines and works; weak in a fight",
                20, 3, TechId.MilitaryEngineering, true, true, 1, 0, 2, 2, K(ResourceKind.Planks, 1), K(ResourceKind.IronMetal, 1)),
            // TEMP stub of the army thread's baggage kinds.
            new UnitType(UnitKind.PackDonkey, "Pack donkeys", UnitRole.Baggage, "Moderate pace, 100 a beast", 10, 1, TechId.None, false, false, 0, 0, 1, 2, K(ResourceKind.GoldMetal, 1)) { Carry = 100, MarchKm = 25 },
            new UnitType(UnitKind.PackMule, "Pack mules", UnitRole.Baggage, "Fast, sure-footed in mountains, 200 a beast", 10, 1, TechId.None, false, false, 0, 0, 1, 3, K(ResourceKind.Horses, 1), K(ResourceKind.Leather, 1)) { Carry = 200, MarchKm = 30, SureFooted = true },
            new UnitType(UnitKind.OxCart, "Ox carts", UnitRole.Baggage, "Slow, 500 a cart", 5, 1, TechId.None, false, false, 0, 0, 1, 1, K(ResourceKind.GoldMetal, 2), K(ResourceKind.Planks, 6), K(ResourceKind.Leather, 2)) { Carry = 500, MarchKm = 15 },
            new UnitType(UnitKind.HorseWagon, "Horse wagons", UnitRole.Baggage, "Fast, 350 a wagon", 5, 2, TechId.None, false, false, 0, 0, 1, 3, K(ResourceKind.Horses, 2), K(ResourceKind.Planks, 4), K(ResourceKind.IronMetal, 1)) { Carry = 350, MarchKm = 35 },
        };

        public static IReadOnlyList<UnitType> All => _all;

        public static UnitType Get(UnitKind kind)
        {
            int i = (int)kind;
            if (i < 0 || i >= _all.Length) throw new ArgumentOutOfRangeException(nameof(kind));
            return _all[i];
        }
    }
}
