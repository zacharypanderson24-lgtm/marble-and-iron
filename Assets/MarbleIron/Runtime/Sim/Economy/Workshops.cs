using System;
using System.Collections.Generic;
using MarbleIron.Sim.Buildings;

namespace MarbleIron.Sim.Economy
{
    /// <summary>What a workshop makes: up to <see cref="InputPerDay"/> units of one good in, <see cref="OutputPerInput"/> of another out per unit.</summary>
    public sealed class Recipe
    {
        /// <summary>Text the building type's id must contain, e.g. "Sawmill".</summary>
        public string BuildingIdContains { get; }
        public ResourceKind Input { get; }
        public int InputPerDay { get; }
        public ResourceKind Output { get; }
        public int OutputPerInput { get; }

        public Recipe(string buildingIdContains, ResourceKind input, int inputPerDay, ResourceKind output, int outputPerInput)
        {
            BuildingIdContains = buildingIdContains; Input = input; InputPerDay = inputPerDay; Output = output; OutputPerInput = outputPerInput;
        }

        public bool Fits(BuildingType t) => t != null && t.Id.IndexOf(BuildingIdContains, StringComparison.Ordinal) >= 0;
    }

    /// <summary>
    /// Workshops turn one good into another every day (D29), taking from the stockpile and putting the
    /// result back. A workshop works only with a road touching it and only as far as its input lasts.
    /// The first is the sawmill (lumber into planks); brickworks, smithies and the rest add a <see cref="Recipe"/>.
    /// PROVISIONAL: rates are first guesses; no workers until 1.7.
    /// </summary>
    public sealed class Workshops
    {
        /// <summary>2×2 sawmill: up to 4 lumber a day, 2 planks from each.</summary>
        public static readonly Recipe Sawmill = new Recipe("Sawmill", ResourceKind.Lumber, 4, ResourceKind.Planks, 2);

        public static readonly IReadOnlyList<Recipe> Recipes = new[] { Sawmill };

        private readonly World _world;
        private readonly int[] _lastDay = new int[256];

        public Workshops(World world) { _world = world ?? throw new ArgumentNullException(nameof(world)); }

        public static void Register(Simulation sim)
        {
            if (sim.World.Workshops == null) return;
            sim.Scheduler.Daily("workshops", w => w.Workshops.Daily());
        }

        /// <summary>The recipe a building type works, or null.</summary>
        public static Recipe RecipeFor(BuildingType t)
        {
            foreach (var r in Recipes) if (r.Fits(t)) return r;
            return null;
        }

        public bool IsWorking(Building b) => RecipeFor(b.Type) != null && _world.Farmland.HasRoad(b);

        /// <summary>Units of a kind made (positive) on the last day simulated, across all workshops.</summary>
        public int LastDayOutput(ResourceKind kind) => Math.Max(0, _lastDay[(int)kind]);

        /// <summary>Units of a kind used up on the last day simulated, across all workshops.</summary>
        public int LastDayInput(ResourceKind kind) => -Math.Min(0, _lastDay[(int)kind]);

        public void Daily()
        {
            Array.Clear(_lastDay, 0, _lastDay.Length);
            var stock = _world.Stockpile;
            foreach (var b in _world.Buildings.All)
            {
                var recipe = RecipeFor(b.Type);
                if (recipe == null || !_world.Farmland.HasRoad(b)) continue;
                int used = Math.Min(recipe.InputPerDay, stock.Amount(recipe.Input));
                if (used <= 0 || !stock.TryTake(recipe.Input, used)) continue;
                stock.Add(recipe.Output, used * recipe.OutputPerInput);
                _lastDay[(int)recipe.Input] -= used;
                _lastDay[(int)recipe.Output] += used * recipe.OutputPerInput;
            }
        }
    }
}
