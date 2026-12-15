using System;
using System.Collections.Generic;

namespace MarbleIron.Sim.Economy
{
    /// <summary>
    /// Goods the settlement stores (D27). The numbers are fixed because saves and tests will refer to them:
    /// 1–7 are dug from the ground (ores from mines, the rest from quarries), 8–9 are wood (lumber, planks), 10–12 metals smelted from the ores, 16 and up come from farming,
    /// herding, fishing and gathering (food work package). Append new kinds; never renumber.
    /// </summary>
    public enum ResourceKind : byte
    {
        None = 0,
        // Ores, from mines.
        /// <summary>Common. Tools, weapons and armour.</summary>
        Iron = 1,
        /// <summary>Uncommon. Household goods, equipment and trade.</summary>
        Copper = 2,
        /// <summary>Rare. Currency, jewellery and wealth.</summary>
        Gold = 3,
        // Non-metallic, from quarries.
        /// <summary>Ordinary construction and fortifications.</summary>
        Stone = 4,
        /// <summary>Wealthy residences and monumental buildings.</summary>
        Marble = 5,
        /// <summary>Pottery, bricks and roof tiles.</summary>
        Clay = 6,
        /// <summary>Food preservation and trade.</summary>
        Salt = 7,
        // Wood (D29).
        /// <summary>Logs felled by lumberyards.</summary>
        Lumber = 8,
        /// <summary>Sawn from lumber at a sawmill; the main building timber.</summary>
        Planks = 9,
        // Metals, smelted from ore at a bloomery (D30).
        /// <summary>Iron blooms, worked into tools, weapons and armour.</summary>
        IronMetal = 10,
        /// <summary>Copper, for household goods, equipment and trade.</summary>
        CopperMetal = 11,
        /// <summary>Gold, for coin, jewellery and wealth.</summary>
        GoldMetal = 12,
        // Goods for households (D47), made in workshops and handed out by markets.
        /// <summary>Thrown from clay at a pottery.</summary>
        Pottery = 13,
        /// <summary>Woven from flax or wool at a weaver's.</summary>
        Cloth = 14,
        /// <summary>Pressed from grapes at a wine press.</summary>
        Wine = 15,
        // Farming, herding, fishing and gathering (food thread). Food values live in Sim/Food.
        Wheat = 16, Barley = 17, Vegetables = 18, Grapes = 19, Olives = 20, Flax = 21,
        Meat = 22, Milk = 23, Eggs = 24, Wool = 25, Leather = 26, Horses = 27,
        Fish = 28, Game = 29, Berries = 30,
        /// <summary>Pressed from olives at an olive press (D47).</summary>
        OliveOil = 31,
    }

    public static class ResourceKinds
    {
        /// <summary>Every kind, in enum order (no <see cref="ResourceKind.None"/>).</summary>
        public static readonly IReadOnlyList<ResourceKind> All = BuildAll();

        /// <summary>Ores, dug by mines.</summary>
        public static readonly IReadOnlyList<ResourceKind> Ores = new[] { ResourceKind.Iron, ResourceKind.Copper, ResourceKind.Gold };

        /// <summary>Non-metallic resources, cut or dug by quarries.</summary>
        public static readonly IReadOnlyList<ResourceKind> Quarried = new[] { ResourceKind.Stone, ResourceKind.Marble, ResourceKind.Clay, ResourceKind.Salt };

        /// <summary>Everything that comes out of the ground: ores then quarried kinds.</summary>
        public static readonly IReadOnlyList<ResourceKind> Extracted = new[]
        {
            ResourceKind.Iron, ResourceKind.Copper, ResourceKind.Gold,
            ResourceKind.Stone, ResourceKind.Marble, ResourceKind.Clay, ResourceKind.Salt,
        };

        /// <summary>Lumber and planks.</summary>
        public static readonly IReadOnlyList<ResourceKind> Wood = new[] { ResourceKind.Lumber, ResourceKind.Planks };

        /// <summary>Iron, copper and gold smelted at a bloomery.</summary>
        public static readonly IReadOnlyList<ResourceKind> Metals = new[] { ResourceKind.IronMetal, ResourceKind.CopperMetal, ResourceKind.GoldMetal };

        /// <summary>Household goods from workshops (D47): pottery, cloth, wine and olive oil.</summary>
        public static readonly IReadOnlyList<ResourceKind> Goods = new[] { ResourceKind.Pottery, ResourceKind.Cloth, ResourceKind.Wine, ResourceKind.OliveOil };

        public static bool IsGood(this ResourceKind k) => k == ResourceKind.Pottery || k == ResourceKind.Cloth || k == ResourceKind.Wine || k == ResourceKind.OliveOil;

        public static bool IsOre(this ResourceKind k) => k >= ResourceKind.Iron && k <= ResourceKind.Gold;
        public static bool IsQuarried(this ResourceKind k) => k >= ResourceKind.Stone && k <= ResourceKind.Salt;

        /// <summary>Display name: ores read "Iron ore", metals plain "Iron"; the rest are the enum name.</summary>
        public static string Name(ResourceKind k) => k switch
        {
            ResourceKind.None => "",
            ResourceKind.Iron => "Iron ore",
            ResourceKind.Copper => "Copper ore",
            ResourceKind.Gold => "Gold ore",
            ResourceKind.IronMetal => "Iron",
            ResourceKind.CopperMetal => "Copper",
            ResourceKind.GoldMetal => "Gold",
            ResourceKind.OliveOil => "Olive oil",
            _ => k.ToString(),
        };

        private static IReadOnlyList<ResourceKind> BuildAll()
        {
            var list = new List<ResourceKind>();
            foreach (ResourceKind k in Enum.GetValues(typeof(ResourceKind)))
                if (k != ResourceKind.None) list.Add(k);
            list.Sort();
            return list.ToArray();
        }
    }

    /// <summary>
    /// The settlement's stores: whole units of each <see cref="ResourceKind"/>. PROVISIONAL (D27): one
    /// city-wide store; warehouses, granaries and carrying goods to them come with storage (1.8).
    /// </summary>
    public sealed class Stockpile
    {
        private readonly int[] _amount = new int[256];

        /// <summary>Bumped on every change, so views redraw only when something moved.</summary>
        public int Revision { get; private set; }

        public int Amount(ResourceKind kind) => _amount[(int)kind];

        /// <summary>
        /// Room left for a kind (D38), set by <see cref="Storage"/> on worlds with a map. Null means no limit
        /// (bare stockpiles and test worlds).
        /// </summary>
        public Func<ResourceKind, int> RoomFor { get; set; }

        /// <summary>Units of a kind that still fit; <see cref="int.MaxValue"/> without a limit.</summary>
        public int Room(ResourceKind kind) => RoomFor == null ? int.MaxValue : Math.Max(0, RoomFor(kind));

        /// <summary>Stores as many of the units as there is room for and returns how many; the rest is lost (D38).</summary>
        public int Add(ResourceKind kind, int units)
        {
            if (units < 0) throw new ArgumentOutOfRangeException(nameof(units));
            if (kind == ResourceKind.None) throw new ArgumentException("No resource kind", nameof(kind));
            units = Math.Min(units, Room(kind));
            if (units == 0) return 0;
            _amount[(int)kind] = checked(_amount[(int)kind] + units);
            Revision++;
            return units;
        }

        /// <summary>Takes all the units or none of them.</summary>
        public bool TryTake(ResourceKind kind, int units)
        {
            if (units < 0) throw new ArgumentOutOfRangeException(nameof(units));
            if (_amount[(int)kind] < units) return false;
            if (units == 0) return true;
            _amount[(int)kind] -= units;
            Revision++;
            return true;
        }

        public int Total(IEnumerable<ResourceKind> kinds)
        {
            int sum = 0;
            foreach (var k in kinds) sum += _amount[(int)k];
            return sum;
        }
    }
}
