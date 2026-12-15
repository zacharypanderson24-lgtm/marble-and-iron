using System;
using System.Collections.Generic;
using MarbleIron.Sim.Economy;

namespace MarbleIron.Sim.Trade
{
    /// <summary>Kinds of ship (D41). Numbers are fixed for saves: append, never renumber.</summary>
    public enum ShipKind : byte { Coaster = 0, Merchantman = 1, Galley = 2 }

    /// <summary>What the simulation knows about a kind of ship. Every number is PROVISIONAL.</summary>
    public sealed class ShipType
    {
        public ShipKind Kind { get; }
        public string Name { get; }
        /// <summary>The model's id in the building catalogue (category "ship").</summary>
        public string ModelId { get; }
        public string Purpose { get; }
        /// <summary>Goods carried; 0 for a galley, which only escorts.</summary>
        public int Hold { get; }
        /// <summary>Kilometres a day under sail and oar, with stops for the night.</summary>
        public int Km { get; }
        public int Crew { get; }
        /// <summary>Gold a month for the crew.</summary>
        public int PayPerMonth { get; }
        /// <summary>Shipyard days to build.</summary>
        public int BuildDays { get; }
        /// <summary>Materials taken from the stockpile when the keel is laid (flax is woven into sails).</summary>
        public IReadOnlyList<(ResourceKind kind, int units)> Cost { get; }
        public bool IsMerchant => Hold > 0;

        internal ShipType(ShipKind kind, string name, string model, string purpose, int hold, int km, int crew, int pay, int days,
            params (ResourceKind, int)[] cost)
        {
            Kind = kind; Name = name; ModelId = model; Purpose = purpose; Hold = hold; Km = km; Crew = crew; PayPerMonth = pay;
            BuildDays = days; Cost = cost;
        }

        public override string ToString() => Name;
    }

    public static class ShipTypes
    {
        private static readonly ShipType[] _all =
        {
            new ShipType(ShipKind.Coaster, "Coaster", "ship_Coaster", "Small one-masted trader: cheap, quick to build, hugs the coast",
                400, 70, 8, 2, 30, (ResourceKind.Planks, 60), (ResourceKind.Lumber, 20), (ResourceKind.Flax, 15), (ResourceKind.IronMetal, 4), (ResourceKind.GoldMetal, 10)),
            new ShipType(ShipKind.Merchantman, "Merchantman", "ship_Merchantman", "Big round-hulled freighter: carries grain and stone in bulk, slow",
                1500, 55, 20, 5, 60, (ResourceKind.Planks, 200), (ResourceKind.Lumber, 60), (ResourceKind.Flax, 40), (ResourceKind.IronMetal, 10), (ResourceKind.GoldMetal, 30)),
            new ShipType(ShipKind.Galley, "Escort galley", "ship_Galley", "Fast oared warship: sails with merchants and halves the risk of pirates",
                0, 90, 60, 12, 45, (ResourceKind.Planks, 150), (ResourceKind.Lumber, 40), (ResourceKind.Flax, 20), (ResourceKind.IronMetal, 20), (ResourceKind.GoldMetal, 40)),
        };

        public static IReadOnlyList<ShipType> All => _all;

        public static ShipType Get(ShipKind kind)
        {
            int i = (int)kind;
            if (i < 0 || i >= _all.Length) throw new ArgumentOutOfRangeException(nameof(kind));
            return _all[i];
        }
    }

    /// <summary>One ship of the settlement's fleet.</summary>
    public sealed class Ship
    {
        public int Id { get; }
        public string Name { get; }
        public ShipKind Kind { get; }
        public ShipType Type => ShipTypes.Get(Kind);
        public int LaunchedDay { get; }
        /// <summary>The trade route it sails, or 0 if it lies idle in harbour.</summary>
        public int RouteId { get; internal set; }
        /// <summary>True while at sea.</summary>
        public bool Away { get; internal set; }

        internal Ship(int id, string name, ShipKind kind, int day)
        {
            Id = id; Name = name; Kind = kind; LaunchedDay = day;
        }

        public override string ToString() => $"{Type.Name} {Name}";
    }
}
