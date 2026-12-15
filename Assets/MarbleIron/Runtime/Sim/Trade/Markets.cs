using System;
using System.Collections.Generic;
using MarbleIron.Core;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Geography;

namespace MarbleIron.Sim.Trade
{
    /// <summary>
    /// What goods are worth (D40). Money is gold (<see cref="ResourceKind.GoldMetal"/>); prices are in coin, a
    /// thousandth of a gold, per unit, so a base price of 40 means 100 units of wheat fetch 4 gold. Gold itself is
    /// the money and is not traded. Every price is PROVISIONAL.
    /// </summary>
    public static class TradeGoods
    {
        /// <summary>Coin in one gold.</summary>
        public const int CoinPerGold = 1000;

        /// <summary>Every good that can be bought and sold, in enum order.</summary>
        public static readonly IReadOnlyList<ResourceKind> All = BuildAll();

        /// <summary>Base price in coin per unit, before a market's own supply and demand.</summary>
        public static int BasePrice(ResourceKind k) => k switch
        {
            ResourceKind.Iron => 80, ResourceKind.Copper => 120, ResourceKind.Gold => 600,
            ResourceKind.Stone => 20, ResourceKind.Marble => 150, ResourceKind.Clay => 20, ResourceKind.Salt => 100,
            ResourceKind.Lumber => 30, ResourceKind.Planks => 60,
            ResourceKind.IronMetal => 300, ResourceKind.CopperMetal => 400,
            ResourceKind.Wheat => 40, ResourceKind.Barley => 30, ResourceKind.Vegetables => 40, ResourceKind.Grapes => 60,
            ResourceKind.Olives => 60, ResourceKind.Flax => 50, ResourceKind.Meat => 100, ResourceKind.Milk => 50,
            ResourceKind.Eggs => 60, ResourceKind.Wool => 120, ResourceKind.Leather => 150, ResourceKind.Horses => 3000,
            ResourceKind.Fish => 60, ResourceKind.Game => 80, ResourceKind.Berries => 40,
            _ => 0,
        };

        public static bool IsTradeable(ResourceKind k) => BasePrice(k) > 0;

        /// <summary>"12.34 gold" style text for an amount of coin.</summary>
        public static string Gold(long coin)
        {
            string sign = coin < 0 ? "-" : "";
            coin = Math.Abs(coin);
            return $"{sign}{coin / CoinPerGold}.{coin % CoinPerGold / 10:00}";
        }

        private static IReadOnlyList<ResourceKind> BuildAll()
        {
            var list = new List<ResourceKind>();
            foreach (var k in ResourceKinds.All) if (IsTradeable(k)) list.Add(k);
            return list.ToArray();
        }
    }

    /// <summary>
    /// The market of one settlement on the world map (D40): what its land makes cheap and what it lacks, how much it
    /// can take before prices move, and the glut or shortage your own caravans and ships have caused there, which
    /// eases by a quarter every month (brief §13: prices move, but smoothly). Built lazily from the world map round
    /// the settlement, so the politics hash is unchanged.
    /// </summary>
    public sealed class Market
    {
        /// <summary>A market's buying price is this many percent of its middle price; its selling price the inverse margin.</summary>
        public const int AskPercent = 125;
        public const int MaxGlutPercent = 60, MaxShortagePercent = 100;

        private readonly int[] _factor = new int[256];   // permille of the base price
        private readonly int[] _sold = new int[256];     // units you sold here lately (glut)
        private readonly int[] _bought = new int[256];   // units you bought here lately (shortage)

        public MapSettlement Settlement { get; }

        internal Market(MapSettlement settlement, WorldMap map, ulong seed)
        {
            Settlement = settlement;
            var land = Land.Survey(map, settlement.Cell.X, settlement.Cell.Y);
            ulong h = StableHash.Combine(StableHash.Combine(seed, 0x7EADUL), (ulong)settlement.Id);
            foreach (var k in TradeGoods.All)
            {
                int make = Production(k, land, h);
                // Plenty makes a good cheap (60% of base), none makes it dear (160%); towns and cities pay more for luxuries.
                int f = 1600 - make * 10;
                if (IsLuxury(k)) f += settlement.Kind == SettlementKind.City ? 200 : settlement.Kind == SettlementKind.Town ? 100 : 0;
                f += (int)(StableHash.Combine(h, (ulong)k) % 161) - 80;   // ±8% local colour
                _factor[(int)k] = Math.Max(400, Math.Min(2000, f));
            }
        }

        /// <summary>How many units of one good this market takes before its price has fallen by half the glut limit.</summary>
        public int Depth => 200 + Settlement.Size / 2;

        /// <summary>Middle price in coin per unit, from the land alone.</summary>
        public int MidPrice(ResourceKind k) => Math.Max(1, TradeGoods.BasePrice(k) * _factor[(int)k] / 1000);

        /// <summary>Percent the price of <paramref name="k"/> stands above (+) or below (−) the base price here.</summary>
        public int PricePercent(ResourceKind k) => _factor[(int)k] / 10 - 100;

        public int GlutPercent(ResourceKind k) => Math.Min(MaxGlutPercent, _sold[(int)k] * 100 / (Depth * 2));
        public int ShortagePercent(ResourceKind k) => Math.Min(MaxShortagePercent, _bought[(int)k] * 100 / (Depth * 2));

        /// <summary>Coin per unit the market pays you for <paramref name="k"/> today.</summary>
        public int Bid(ResourceKind k) => Math.Max(1, MidPrice(k) * (100 - GlutPercent(k)) / 100);

        /// <summary>Coin per unit the market charges you for <paramref name="k"/> today.</summary>
        public int Ask(ResourceKind k) => Math.Max(1, MidPrice(k) * AskPercent / 100 * (100 + ShortagePercent(k)) / 100);

        /// <summary>Sells <paramref name="units"/> here; returns the coin paid, before any tariff. Prices fall as you sell.</summary>
        internal long Sell(ResourceKind k, int units)
        {
            long coin = 0;
            // Sold in tenths so a big cargo pushes the price down as it is sold, not after.
            for (int left = units; left > 0;)
            {
                int lot = Math.Max(1, Math.Min(left, Math.Max(units / 10, 1)));
                coin += (long)Bid(k) * lot;
                _sold[(int)k] += lot;
                left -= lot;
            }
            return coin;
        }

        /// <summary>Buys as much of <paramref name="k"/> as <paramref name="maxUnits"/> and <paramref name="coin"/> allow. Prices rise as you buy.</summary>
        internal int Buy(ResourceKind k, int maxUnits, ref long coin)
        {
            int got = 0;
            int lotSize = Math.Max(1, maxUnits / 10);
            while (got < maxUnits)
            {
                int price = Ask(k);
                int lot = (int)Math.Min(Math.Min(lotSize, maxUnits - got), coin / price);
                if (lot <= 0) break;
                coin -= (long)lot * price;
                _bought[(int)k] += lot;
                got += lot;
            }
            return got;
        }

        /// <summary>Gluts and shortages ease by a quarter each month.</summary>
        internal void Ease()
        {
            foreach (var k in TradeGoods.All)
            {
                int floor = Depth / 20;
                _sold[(int)k] = Math.Max(0, _sold[(int)k] - Math.Max((_sold[(int)k] + 3) / 4, floor));
                _bought[(int)k] = Math.Max(0, _bought[(int)k] - Math.Max((_bought[(int)k] + 3) / 4, floor));
            }
        }

        public static bool IsLuxury(ResourceKind k) =>
            k == ResourceKind.Marble || k == ResourceKind.Grapes || k == ResourceKind.Olives || k == ResourceKind.CopperMetal
            || k == ResourceKind.Horses || k == ResourceKind.Wool || k == ResourceKind.Gold;

        /// <summary>
        /// How much of a good the land round a settlement makes, 0–100. Ores, marble and salt come from only some
        /// places (chosen from the settlement's hash), so prices differ and trade has a reason. PROVISIONAL weights.
        /// </summary>
        private static int Production(ResourceKind k, Land l, ulong h)
        {
            int Roll(int salt) => (int)(StableHash.Combine(h, (ulong)salt) % 100);
            int c(int v) => Math.Max(0, Math.Min(100, v));
            switch (k)
            {
                case ResourceKind.Wheat: return c(l.Fertility + l.Flat / 3 - 20);
                case ResourceKind.Barley: return c(l.Fertility * 3 / 4 + l.Flat / 3 - 10);
                case ResourceKind.Vegetables: return c(l.Fertility + l.Fresh * 20 - 30);
                case ResourceKind.Grapes: return c((l.Temperature - 40) * 2 + l.Hills / 3 - Math.Abs(l.Moisture - 40));
                case ResourceKind.Olives: return c((l.Temperature - 50) * 3 - Math.Max(0, l.Moisture - 50));
                case ResourceKind.Flax: return c(l.Moisture + l.Fresh * 30 - 40);
                case ResourceKind.Meat: case ResourceKind.Leather: return c(l.Pasture + 10);
                case ResourceKind.Milk: case ResourceKind.Eggs: return c(l.Pasture / 2 + l.Fertility / 2);
                case ResourceKind.Wool: return c(l.Pasture + l.Hills / 3 - 10);
                case ResourceKind.Horses: return c(l.Pasture - 30 + (Roll(1) < 30 ? 40 : 0));
                case ResourceKind.Fish: return c(l.Sea * 2 + l.Fresh * 30);
                case ResourceKind.Game: case ResourceKind.Berries: return c(l.Forest * 2);
                case ResourceKind.Lumber: case ResourceKind.Planks: return c(l.Forest * 2 + 10);
                case ResourceKind.Stone: return c(l.Hills + 30);
                case ResourceKind.Clay: return c(l.Fresh * 50 + l.Flat / 3);
                case ResourceKind.Salt: return c((l.Sea > 0 && l.Temperature > 55 ? 60 : 0) + (Roll(2) < 15 ? 60 : 0));
                case ResourceKind.Iron: case ResourceKind.IronMetal: return c(Roll(3) < 45 ? l.Hills + 30 : 0);
                case ResourceKind.Copper: case ResourceKind.CopperMetal: return c(Roll(4) < 25 ? l.Hills + 30 : 0);
                case ResourceKind.Gold: return c(Roll(5) < 8 ? l.Hills + 40 : 0);
                case ResourceKind.Marble: return c(Roll(6) < 20 ? l.Hills + 30 : 0);
                default: return 0;
            }
        }

        /// <summary>The land within a few cells of a settlement, as percentages.</summary>
        public struct Land
        {
            public int Fertility, Temperature, Moisture, Flat, Hills, Forest, Pasture, Sea, Fresh;

            public static Land Survey(WorldMap map, int cx, int cy)
            {
                const int R = 4;
                int land = 0, fert = 0, flat = 0, hills = 0, forest = 0, pasture = 0, sea = 0, all = 0, fresh = 0;
                for (int y = cy - R; y <= cy + R; y++)
                    for (int x = cx - R; x <= cx + R; x++)
                    {
                        if (!map.InBounds(x, y)) continue;
                        all++;
                        var t = map.Terrain(x, y);
                        if (WorldMap.IsWaterKind(t)) { if (t != MapTerrain.Lake) sea++; else fresh++; continue; }
                        land++;
                        fert += map.Fertility(x, y);
                        if (map.IsRiver(x, y)) fresh++;
                        switch (t)
                        {
                            case MapTerrain.Plains: flat++; break;
                            case MapTerrain.Grassland: flat++; pasture++; break;
                            case MapTerrain.Scrub: pasture++; break;
                            case MapTerrain.Forest: forest++; break;
                            case MapTerrain.Hills: hills++; pasture++; break;
                            case MapTerrain.Mountains: hills += 2; break;
                            case MapTerrain.Wetland: fresh++; break;
                        }
                    }
                land = Math.Max(1, land); all = Math.Max(1, all);
                return new Land
                {
                    Fertility = fert / land,
                    Temperature = map.Temperature(cx, cy),
                    Moisture = map.Moisture(cx, cy),
                    Flat = flat * 100 / land,
                    Hills = Math.Min(100, hills * 100 / land),
                    Forest = forest * 100 / land,
                    Pasture = pasture * 100 / land,
                    Sea = sea * 100 / all,
                    Fresh = Math.Min(2, fresh),
                };
            }
        }
    }
}
