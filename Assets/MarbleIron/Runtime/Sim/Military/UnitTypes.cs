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
        // Baggage (D38): carriers, not fighters.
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
        /// <summary>Goods one beast or cart carries (stockpile units); 0 for fighting troops (D38). Size counts beasts or carts, each with one driver.</summary>
        public int Carry { get; private set; }
        /// <summary>Kilometres a day on the march (D38).</summary>
        public int MarchKm { get; private set; }
        /// <summary>Keeps its pace in mountains and hills (mules); carts lose half of it there.</summary>
        public bool SureFooted { get; private set; }
        public bool IsBaggage => Role == UnitRole.Baggage;
        /// <summary>Goods a full formation carries.</summary>
        public int CarryPerFormation => Carry * Size;

        internal UnitType WithMarch(int km, int carry = 0, bool sureFooted = false) { MarchKm = km; Carry = carry; SureFooted = sureFooted; return this; }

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
                80, 1, TechId.None, false, false, 2, 0, 2, 2).WithMarch(25),
            new UnitType(UnitKind.Slingers, "Slingers", UnitRole.Skirmish, "Light skirmishers who harass from range and run from a charge",
                40, 1, TechId.None, false, false, 1, 2, 1, 4).WithMarch(25),
            new UnitType(UnitKind.Archers, "Archers", UnitRole.Missile, "Massed shooting from walls and behind the line",
                40, 2, TechId.Archery, true, false, 1, 4, 1, 3, K(ResourceKind.Planks, 1)).WithMarch(25),
            new UnitType(UnitKind.Spearmen, "Spearmen", UnitRole.Line, "Bronze-armoured line that holds ground",
                80, 2, TechId.BronzeArmour, true, true, 3, 0, 4, 2, K(ResourceKind.CopperMetal, 1), K(ResourceKind.Planks, 1), K(ResourceKind.Leather, 1)).WithMarch(25),
            new UnitType(UnitKind.HeavyInfantry, "Heavy infantry", UnitRole.Shock, "Iron-armed swordsmen with javelins who break lines and storm breaches",
                80, 3, TechId.IronWeapons, true, true, 5, 1, 4, 2, K(ResourceKind.IronMetal, 2), K(ResourceKind.Leather, 1)).WithMarch(25),
            new UnitType(UnitKind.Pikemen, "Pikemen", UnitRole.Line, "Deep pike block: nothing charges it from the front, slow to turn",
                80, 2, TechId.LongPike, true, true, 3, 0, 5, 1, K(ResourceKind.Planks, 2), K(ResourceKind.IronMetal, 1)).WithMarch(25),
            new UnitType(UnitKind.LightCavalry, "Light cavalry", UnitRole.Cavalry, "Fast scouts and raiders; chase skirmishers, cut supply",
                30, 4, TechId.Horsemanship, true, false, 2, 2, 1, 5, K(ResourceKind.Horses, 1), K(ResourceKind.Leather, 1)).WithMarch(40),
            new UnitType(UnitKind.ArmouredCavalry, "Armoured cavalry", UnitRole.Cavalry, "Heavy horsemen who hit flanks and rear",
                30, 6, TechId.ArmouredCavalry, true, true, 5, 0, 4, 4, K(ResourceKind.Horses, 1), K(ResourceKind.IronMetal, 2), K(ResourceKind.Leather, 1)).WithMarch(40),
            new UnitType(UnitKind.Engineers, "Engineers", UnitRole.Engineering, "Build siege engines and works; weak in a fight",
                20, 3, TechId.MilitaryEngineering, true, true, 1, 0, 2, 2, K(ResourceKind.Planks, 1), K(ResourceKind.IronMetal, 1)).WithMarch(20),
            // Baggage (owner's table, 2026-12-14): carrying capacity per beast or cart and pace. Formation sizes,
            // pay, kit and techs are PROVISIONAL guesses. Donkeys and oxen are bought with gold; mules and
            // wagon teams need horses from the stockpile. Drivers come from the population like soldiers.
            new UnitType(UnitKind.PackDonkey, "Pack donkeys", UnitRole.Baggage, "Cheap transport for small raiding parties",
                10, 1, TechId.None, false, false, 0, 0, 1, 3, K(ResourceKind.GoldMetal, 1)).WithMarch(25, 100),
            new UnitType(UnitKind.PackMule, "Pack mules", UnitRole.Baggage, "Reliable military logistics, including mountainous terrain",
                10, 2, TechId.Horsemanship, false, false, 0, 0, 1, 4, K(ResourceKind.Horses, 1), K(ResourceKind.Leather, 1)).WithMarch(30, 200, sureFooted: true),
            new UnitType(UnitKind.OxCart, "Ox carts", UnitRole.Baggage, "Bulk resources and siege supplies",
                5, 2, TechId.None, false, false, 0, 0, 1, 1, K(ResourceKind.GoldMetal, 2), K(ResourceKind.Planks, 6), K(ResourceKind.Leather, 2)).WithMarch(15, 500),
            new UnitType(UnitKind.HorseWagon, "Horse wagons", UnitRole.Baggage, "Rapid transport for larger armies",
                5, 3, TechId.Horsemanship, false, false, 0, 0, 1, 4, K(ResourceKind.Horses, 2), K(ResourceKind.Planks, 4), K(ResourceKind.IronMetal, 1)).WithMarch(35, 350),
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
