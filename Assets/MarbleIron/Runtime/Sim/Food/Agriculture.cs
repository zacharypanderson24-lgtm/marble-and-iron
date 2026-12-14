using System;
using MarbleIron.Sim.Economy;

namespace MarbleIron.Sim.Food
{
    /// <summary>The six crops a farmland zone can grow (D28). Stored per tile in the zone map, so the numbers are saved data.</summary>
    public enum Crop : byte { None = 0, Wheat = 1, Barley = 2, Vegetables = 3, Grapes = 4, Olives = 5, Flax = 6 }

    /// <summary>The five animals a pasture zone can keep (D28). Herds are counted by pasture, never simulated one by one.</summary>
    public enum Livestock : byte { None = 0, Chickens = 1, Pigs = 2, Sheep = 3, Cattle = 4, Horses = 5 }

    /// <summary>How far the settlement has come; each stage opens more of agriculture (owner's progression table).</summary>
    public enum SettlementStage : byte { EarlyVillage = 0, EstablishedVillage = 1, Town = 2, ProsperousCity = 3 }

    /// <summary>Food groups for dietary variety. Variety helps happiness and health; it is never needed to survive.</summary>
    public enum FoodGroup : byte { None = 0, Grain, Vegetables, Meat, MilkAndEggs, Fish, FruitAndOil }

    /// <summary>One good a herd gives, per pasture tile per year at full grazing.</summary>
    public readonly struct HerdOutput
    {
        public readonly ResourceKind Kind;
        public readonly int PerTileYear;
        public HerdOutput(ResourceKind kind, int perTileYear) { Kind = kind; PerTileYear = perTileYear; }
    }

    /// <summary>
    /// The fixed tables of D28: what each crop and herd gives, when it unlocks, and which goods are food.
    /// One unit of food feeds one person for one month. PROVISIONAL: every number here is a first guess for
    /// balancing in 1.11.
    /// </summary>
    public static class Agriculture
    {
        /// <summary>Population at which each stage begins (stages never go back once reached).</summary>
        public static readonly int[] StagePopulation = { 0, 150, 600, 2500 };

        public static readonly Crop[] Crops = { Crop.Wheat, Crop.Barley, Crop.Vegetables, Crop.Grapes, Crop.Olives, Crop.Flax };
        public static readonly Livestock[] Animals = { Livestock.Chickens, Livestock.Pigs, Livestock.Sheep, Livestock.Cattle, Livestock.Horses };

        /// <summary>Every good farming, herding, fishing, hunting or gathering can put in the stockpile.</summary>
        public static readonly ResourceKind[] Goods =
        {
            ResourceKind.Wheat, ResourceKind.Barley, ResourceKind.Vegetables, ResourceKind.Grapes, ResourceKind.Olives, ResourceKind.Flax,
            ResourceKind.Meat, ResourceKind.Milk, ResourceKind.Eggs, ResourceKind.Wool, ResourceKind.Leather, ResourceKind.Horses,
            ResourceKind.Fish, ResourceKind.Game, ResourceKind.Berries,
        };

        /// <summary>The goods people eat, in the order the food menu lists them.</summary>
        public static readonly ResourceKind[] Foods =
        {
            ResourceKind.Wheat, ResourceKind.Barley, ResourceKind.Vegetables, ResourceKind.Berries, ResourceKind.Meat, ResourceKind.Game,
            ResourceKind.Milk, ResourceKind.Eggs, ResourceKind.Fish, ResourceKind.Grapes, ResourceKind.Olives,
        };

        public static readonly FoodGroup[] Groups = { FoodGroup.Grain, FoodGroup.Vegetables, FoodGroup.Meat, FoodGroup.MilkAndEggs, FoodGroup.Fish, FoodGroup.FruitAndOil };

        /// <summary>
        /// The food group a good belongs to, or None for goods nobody eats (flax, wool, leather, horses).
        /// Grapes and olives count as fruit and oil until wine and oil presses arrive with production chains.
        /// </summary>
        public static FoodGroup GroupOf(ResourceKind k)
        {
            switch (k)
            {
                case ResourceKind.Wheat: case ResourceKind.Barley: return FoodGroup.Grain;
                case ResourceKind.Vegetables: case ResourceKind.Berries: return FoodGroup.Vegetables;
                case ResourceKind.Meat: case ResourceKind.Game: return FoodGroup.Meat;
                case ResourceKind.Milk: case ResourceKind.Eggs: return FoodGroup.MilkAndEggs;
                case ResourceKind.Fish: return FoodGroup.Fish;
                case ResourceKind.Grapes: case ResourceKind.Olives: return FoodGroup.FruitAndOil;
                default: return FoodGroup.None;
            }
        }

        public static bool IsFood(ResourceKind k) => GroupOf(k) != FoodGroup.None;

        public static string GroupName(FoodGroup g)
        {
            switch (g)
            {
                case FoodGroup.Grain: return "Grain";
                case FoodGroup.Vegetables: return "Vegetables and berries";
                case FoodGroup.Meat: return "Meat";
                case FoodGroup.MilkAndEggs: return "Milk and eggs";
                case FoodGroup.Fish: return "Fish";
                case FoodGroup.FruitAndOil: return "Grapes and olives";
                default: return "";
            }
        }

        // ---- Crops ----

        public static ResourceKind Produce(Crop c)
        {
            switch (c)
            {
                case Crop.Wheat: return ResourceKind.Wheat;
                case Crop.Barley: return ResourceKind.Barley;
                case Crop.Vegetables: return ResourceKind.Vegetables;
                case Crop.Grapes: return ResourceKind.Grapes;
                case Crop.Olives: return ResourceKind.Olives;
                case Crop.Flax: return ResourceKind.Flax;
                default: return ResourceKind.None;
            }
        }

        /// <summary>Units one field gives at harvest at 100% suitability. PROVISIONAL.</summary>
        public static int YieldPerField(Crop c)
        {
            switch (c)
            {
                case Crop.Wheat: return 150;
                case Crop.Barley: return 130;
                case Crop.Vegetables: return 120;
                case Crop.Grapes: return 90;
                case Crop.Olives: return 90;
                case Crop.Flax: return 60;
                default: return 0;
            }
        }

        public static SettlementStage Unlocks(Crop c)
        {
            switch (c)
            {
                case Crop.Wheat: case Crop.Vegetables: return SettlementStage.EarlyVillage;
                case Crop.Barley: return SettlementStage.EstablishedVillage;
                default: return SettlementStage.Town;   // flax, olives, grapes
            }
        }

        public static string Name(Crop c) => c == Crop.None ? "" : c.ToString();

        // ---- Herds ----

        private static readonly HerdOutput[] ChickenOut = { new HerdOutput(ResourceKind.Eggs, 60), new HerdOutput(ResourceKind.Meat, 12) };
        private static readonly HerdOutput[] PigOut = { new HerdOutput(ResourceKind.Meat, 72) };
        private static readonly HerdOutput[] SheepOut = { new HerdOutput(ResourceKind.Wool, 20), new HerdOutput(ResourceKind.Meat, 24), new HerdOutput(ResourceKind.Milk, 24) };
        private static readonly HerdOutput[] CattleOut = { new HerdOutput(ResourceKind.Meat, 30), new HerdOutput(ResourceKind.Milk, 40), new HerdOutput(ResourceKind.Leather, 6) };
        private static readonly HerdOutput[] HorseOut = { new HerdOutput(ResourceKind.Horses, 3) };
        private static readonly HerdOutput[] NoOut = new HerdOutput[0];

        /// <summary>
        /// What a pasture tile of this herd gives a year at full grazing. Cattle also pull ploughs: each cattle
        /// pasture tile lifts its farm's field yields (see <see cref="FoodSupply"/>). PROVISIONAL.
        /// </summary>
        public static HerdOutput[] Outputs(Livestock a)
        {
            switch (a)
            {
                case Livestock.Chickens: return ChickenOut;
                case Livestock.Pigs: return PigOut;
                case Livestock.Sheep: return SheepOut;
                case Livestock.Cattle: return CattleOut;
                case Livestock.Horses: return HorseOut;
                default: return NoOut;
            }
        }

        public static SettlementStage Unlocks(Livestock a)
        {
            switch (a)
            {
                case Livestock.Chickens: return SettlementStage.EarlyVillage;
                case Livestock.Horses: return SettlementStage.ProsperousCity;
                default: return SettlementStage.EstablishedVillage;   // pigs, sheep, cattle
            }
        }

        public static string Name(Livestock a) => a == Livestock.None ? "" : a.ToString();

        public static string StageName(SettlementStage s)
        {
            switch (s)
            {
                case SettlementStage.EarlyVillage: return "Early village";
                case SettlementStage.EstablishedVillage: return "Established village";
                case SettlementStage.Town: return "Town";
                default: return "Prosperous city";
            }
        }

        /// <summary>"Olives open at Town (600 people)".</summary>
        public static string LockedReason(string what, SettlementStage s) =>
            $"{what} open at {StageName(s)} ({StagePopulation[(int)s]} people)";
    }
}
