using System;
using System.Collections.Generic;
using MarbleIron.Sim.Buildings;

namespace MarbleIron.Sim.Economy
{
    /// <summary>
    /// One thing a workshop makes: each batch takes <see cref="InputPerBatch"/> of one good and gives
    /// <see cref="OutputPerBatch"/> of another, up to <see cref="BatchesPerDay"/> batches a day.
    /// </summary>
    public sealed class Recipe
    {
        /// <summary>Text the building type's id must contain, e.g. "Sawmill".</summary>
        public string BuildingIdContains { get; }
        public ResourceKind Input { get; }
        public int InputPerBatch { get; }
        public ResourceKind Output { get; }
        public int OutputPerBatch { get; }
        public int BatchesPerDay { get; }

        /// <summary>The most input one building uses in a day.</summary>
        public int InputPerDay => InputPerBatch * BatchesPerDay;

        public Recipe(string buildingIdContains, ResourceKind input, int inputPerBatch, ResourceKind output, int outputPerBatch, int batchesPerDay)
        {
            if (inputPerBatch < 1 || outputPerBatch < 1 || batchesPerDay < 1) throw new ArgumentOutOfRangeException(nameof(batchesPerDay));
            BuildingIdContains = buildingIdContains; Input = input; InputPerBatch = inputPerBatch;
            Output = output; OutputPerBatch = outputPerBatch; BatchesPerDay = batchesPerDay;
        }

        public bool Fits(BuildingType t) => t != null && t.Id.IndexOf(BuildingIdContains, StringComparison.Ordinal) >= 0;

        public override string ToString() => $"{InputPerBatch} {Input} → {OutputPerBatch} {Output}, {BatchesPerDay}× a day";
    }

    /// <summary>
    /// Workshops turn one good into another every day (D29), taking from the stockpile and putting the result
    /// back, in whole batches only. A workshop works only with a road touching it and only as far as its
    /// input lasts; a building with several recipes runs each of them every day, in the order listed.
    /// Adding a workshop is adding a <see cref="Recipe"/>.
    /// PROVISIONAL: rates are first guesses; no workers or fuel until 1.7.
    /// </summary>
    public sealed class Workshops
    {
        /// <summary>2×2 sawmill (D29): 1 lumber into 2 planks, 4 times a day.</summary>
        public static readonly Recipe Sawmill = new Recipe("Sawmill", ResourceKind.Lumber, 1, ResourceKind.Planks, 2, 4);

        /// <summary>2×2 bloomery (D30): 2 ore into 1 metal (the rest is slag); daily batches roughly follow how fast a mine digs each ore.</summary>
        public static readonly Recipe BloomIron = new Recipe("Bloomery", ResourceKind.Iron, 2, ResourceKind.IronMetal, 1, 2);
        public static readonly Recipe BloomCopper = new Recipe("Bloomery", ResourceKind.Copper, 2, ResourceKind.CopperMetal, 1, 2);
        public static readonly Recipe BloomGold = new Recipe("Bloomery", ResourceKind.Gold, 2, ResourceKind.GoldMetal, 1, 1);

        /// <summary>Household goods (D47): 2×2 pottery, weaver's, wine press and olive press. Rates are guesses.</summary>
        public static readonly Recipe Pottery = new Recipe("Pottery", ResourceKind.Clay, 1, ResourceKind.Pottery, 2, 2);
        public static readonly Recipe WeaveFlax = new Recipe("Weaver", ResourceKind.Flax, 2, ResourceKind.Cloth, 1, 2);
        public static readonly Recipe WeaveWool = new Recipe("Weaver", ResourceKind.Wool, 2, ResourceKind.Cloth, 1, 2);
        public static readonly Recipe WinePress = new Recipe("WinePress", ResourceKind.Grapes, 3, ResourceKind.Wine, 2, 3);
        public static readonly Recipe OlivePress = new Recipe("OlivePress", ResourceKind.Olives, 3, ResourceKind.OliveOil, 1, 3);

        public static readonly IReadOnlyList<Recipe> Recipes = new[] { Sawmill, BloomIron, BloomCopper, BloomGold, Pottery, WeaveFlax, WeaveWool, WinePress, OlivePress };

        private readonly World _world;
        private readonly int[] _lastDay = new int[256];

        public Workshops(World world) { _world = world ?? throw new ArgumentNullException(nameof(world)); }

        public static void Register(Simulation sim)
        {
            if (sim.World.Workshops == null) return;
            sim.Scheduler.Daily("workshops", w => w.Workshops.Daily());
        }

        /// <summary>The recipes a building type works (empty for buildings that aren't workshops).</summary>
        public static List<Recipe> RecipesFor(BuildingType t)
        {
            var list = new List<Recipe>();
            foreach (var r in Recipes) if (r.Fits(t)) list.Add(r);
            return list;
        }

        public static bool IsWorkshop(BuildingType t)
        {
            foreach (var r in Recipes) if (r.Fits(t)) return true;
            return false;
        }

        public bool IsWorking(Building b) => IsWorkshop(b.Type) && _world.Usable(b);   // D48 road, D50 not on lost ground

        /// <summary>Units of a kind made on the last day simulated, across all workshops.</summary>
        public int LastDayOutput(ResourceKind kind) => Math.Max(0, _lastDay[(int)kind]);

        /// <summary>Units of a kind used up on the last day simulated, across all workshops.</summary>
        public int LastDayInput(ResourceKind kind) => -Math.Min(0, _lastDay[(int)kind]);

        private int RoomAfter(Recipe r, int batches)
        {
            int room = _world.Stockpile.Room(r.Output);
            if (room == int.MaxValue) return room;
            return Storage.KindOf(r.Input) == Storage.KindOf(r.Output) ? room + batches * r.InputPerBatch : room;
        }

        public void Daily()
        {
            Array.Clear(_lastDay, 0, _lastDay.Length);
            var stock = _world.Stockpile;
            foreach (var b in _world.Buildings.All)
            {
                if (!IsWorking(b)) continue;
                if (_world.Jobs != null && !_world.Jobs.Works(b, _world.Date.Day)) continue;   // works as many days as it has hands (D53; soldiers leave the workforce, D33)
                foreach (var recipe in Recipes)
                {
                    if (!recipe.Fits(b.Type)) continue;
                    int batches = Math.Min(recipe.BatchesPerDay, stock.Amount(recipe.Input) / recipe.InputPerBatch);
                    // Room for the output once the input has left (they may share a store, like lumber and planks).
                    while (batches > 0 && RoomAfter(recipe, batches) < batches * recipe.OutputPerBatch) batches--;
                    if (batches <= 0) continue;
                    int used = batches * recipe.InputPerBatch, made = batches * recipe.OutputPerBatch;
                    if (_world.Court != null) made = _world.Court.Output(made, b.Id);   // Steward (D42): less waste
                    if (!stock.TryTake(recipe.Input, used)) continue;
                    stock.Add(recipe.Output, made);
                    _lastDay[(int)recipe.Input] -= used;
                    _lastDay[(int)recipe.Output] += made;
                }
            }
        }
    }
}
