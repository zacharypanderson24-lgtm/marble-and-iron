using System;
using System.Collections.Generic;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Economy;

namespace MarbleIron.Sim.Guide
{
    /// <summary>One piece of advice: what is wrong (or what to do next) and where to fix it.</summary>
    public sealed class Advice
    {
        public string Text { get; }
        /// <summary>The dock window that fixes it ("Build", "Food", "People"...), or null.</summary>
        public string Window { get; }
        /// <summary>For Build: the group of the Build window to open ("Town services", "Roads"...).</summary>
        public string BuildGroup { get; }
        /// <summary>True for problems that cost the town (hunger, cut-off buildings); false for next steps.</summary>
        public bool Urgent { get; }

        public Advice(string text, string window, string buildGroup, bool urgent)
        {
            Text = text; Window = window; BuildGroup = buildGroup; Urgent = urgent;
        }

        public override string ToString() => Text;
    }

    /// <summary>
    /// The town's advisor (UX pass, 2026-12-15): reads the world and says, most pressing first, what is holding the
    /// town back and which button fixes it: hunger, buildings without a road, homes lacking water or a temple,
    /// people who want homes, no taxes, full stores, idle workshops; on empty land, where to start. Engine-free so
    /// every rule is tested; the HUD shows the first few as buttons that open the right window.
    /// </summary>
    public static class Advisor
    {
        public static List<Advice> For(World world, int max = 3)
        {
            var list = new List<Advice>();
            if (world?.Buildings == null) return list;
            void Add(Advice a) { if (list.Count < max) list.Add(a); }

            var pop = world.Population;
            int people = pop?.Total ?? 0;

            // Rival armies on the march (D51): the nearest first.
            if (world.Rivals != null && world.Politics != null)
            {
                Geography.Threat next = null;
                foreach (var t in world.Rivals.Threats) if (next == null || t.ArriveDay < next.ArriveDay) next = t;
                if (next != null)
                {
                    int days = Math.Max(0, next.ArriveDay - world.Date.Day);
                    string what = next.Kind == Geography.ThreatKind.Siege ? "besiege" : next.Kind == Geography.ThreatKind.Conquest ? "take" : next.Kind == Geography.ThreatKind.Plunder ? "plunder" : "raid";
                    Add(new Advice($"{next.Leader} ({next.Men:N0} men) comes to {what} {world.Politics.Settlements[next.TargetId].Name} in {days} days: raise troops, build walls, or pay them off on the map", "Map", null, true));
                }
            }

            // Where to start.
            if (world.Roads.Count == 0) { Add(new Advice("Start with a road: everything in a town needs one", "Build", "Roads", false)); return list; }
            if (!HasHomes(world)) Add(new Advice("Zone land for homes beside your road", "Build", "Housing", false));

            // Siege (D50): water and food cut off, people dying.
            var water = world.Water;
            if (pop != null && pop.Trapped)
            {
                int thirst = pop.ThirstThisMonth + pop.ThirstLastMonth, hunger = pop.HungerThisMonth + pop.HungerLastMonth;
                if (thirst > 0) Add(new Advice($"{thirst} died of thirst: retake the aqueduct and spring house, or build cisterns", "Army", null, true));
                if (hunger > 0) Add(new Advice($"{hunger} starved: break the siege or take back the fields", "Army", null, true));
                if (water != null && water.OnCisterns > 0) Add(new Advice($"The aqueduct is cut: the cisterns hold about {water.DaysLeft} days of water", "Army", null, true));
            }
            if (water != null && water.DryFountains > 0 && (pop == null || !pop.Trapped))
                Add(new Advice(water.DryFountains == 1 ? "A fountain is dry: join its aqueduct to a spring house" : $"{water.DryFountains} fountains are dry: join their aqueduct to a spring house", "Build", "Town services", true));

            // Hunger.
            var food = world.Food;
            if (food != null && people > 0)
            {
                if (food.ShortLastMonth > 0) Add(new Advice($"{food.ShortLastMonth} people went hungry: zone farmland by a farmhouse, or build fishing huts", "Build", "Farms & food", true));
                else if (food.MonthsOfFood < 3 && food.ForecastYear < people * GameDateMonths) Add(new Advice($"Food lasts only {food.MonthsOfFood} months: grow more", "Build", "Farms & food", true));
            }

            // Buildings without a road (D48).
            int cutOff = 0;
            foreach (var b in world.Buildings.All)
                if (BuildingInfo.NeedsRoad(b.Type) && !world.Roads.Touches(b)) cutOff++;
            if (cutOff > 0) Add(new Advice(cutOff == 1 ? "A building has no road, so it does nothing: draw one that touches it" : $"{cutOff} buildings have no road, so they do nothing: draw roads that touch them", "Build", "Roads", true));

            // Workplaces short of hands (D53): the class most short, food first.
            var jobs = world.Jobs;
            if (jobs != null && people > 0)
            {
                var shortBy = new int[Population.ClassCount];
                var places = new int[Population.ClassCount];
                bool foodShort = false;
                foreach (var b in world.Buildings.All)
                {
                    int need = jobs.JobsAt(b), have = jobs.Staffed(b);
                    if (need == 0 || have >= need || jobs.PriorityOf(b) == WorkPriority.Closed) continue;
                    var spec = Jobs.SpecOf(b.Type);
                    shortBy[(int)spec.Class]++;
                    places[(int)spec.Class] += need - have;
                    if (spec.Sector == WorkSector.Food) foodShort = true;
                }
                int worst = -1;
                for (int c = 0; c < Population.ClassCount; c++) if (shortBy[c] > 0 && (worst < 0 || places[c] > places[worst])) worst = c;
                if (worst >= 0)
                {
                    var sc = (SocialClass)worst;
                    string what = shortBy[worst] == 1 ? "A workplace is" : $"{shortBy[worst]} workplaces are";
                    Add(new Advice($"{what} short of {places[worst]} {Jobs.WorkerName(sc)}: zone {Jobs.HomesFor(sc)}", "Build", "Housing", foodShort));
                }
                else if (jobs.TotalIdle >= IdleWorth)
                    Add(new Advice($"{jobs.TotalIdle} people have no work: build quarries, mines or workshops", "Build", "Industry", false));
            }

            // Homes lacking needs (D47): the need most homes lack, service needs before goods.
            if (world.Services != null)
            {
                int bestNeed = -1, bestHomes = 0;
                var totals = new int[Services.NeedCount];
                for (int level = 1; level <= Housing.MaxLevel; level++)
                {
                    var c = world.Services.MissingByNeed(level);
                    for (int n = 0; n < Services.NeedCount; n++) totals[n] += c[n];
                }
                for (int n = 0; n < Services.NeedCount; n++)
                    if (totals[n] > bestHomes) { bestHomes = totals[n]; bestNeed = n; }
                if (bestNeed >= 0)
                {
                    var need = (Need)bestNeed;
                    bool goods = Services.IsGoods(need);
                    Add(new Advice($"{bestHomes} {(bestHomes == 1 ? "home lacks" : "homes lack")} {Services.Name(need).ToLowerInvariant()}: build {Services.Provider(need)}",
                        "Build", goods ? "Workshops" : "Town services", false));
                }
            }

            // People who want homes and have no zoned land.
            if (pop != null)
                for (int c = 0; c < Population.ClassCount; c++)
                    if (pop.NeedsZoning((SocialClass)c))
                    {
                        Add(new Advice($"{Population.ClassNames[c]} want homes: zone level {c + 1} housing by a road", "Build", "Housing", false));
                        break;
                    }

            // Taxes.
            if (world.Services != null && world.Services.TaxLastMonth == 0 && world.Services.TaxMissedLastMonth > 0)
                Add(new Advice("No taxes come in: build a forum or tax office near your homes", "Build", "Town services", false));

            // Full stores.
            if (world.Storage != null)
                foreach (var s in Storage.Kinds)
                    if (world.Storage.Used(s) > 0 && world.Storage.Free(s) == 0)
                    {
                        Add(new Advice($"The {Storage.Name(s).ToLowerInvariant()} store is full, so work stops: build {StoreFor(s)}", "Build", "Storage", true));
                        break;
                    }

            // Idle workshops.
            foreach (var b in world.Buildings.All)
            {
                var recipes = Workshops.RecipesFor(b.Type);
                if (recipes.Count == 0 || !world.Roads.Touches(b)) continue;
                if (!recipes.TrueForAll(r => world.Stockpile.Amount(r.Input) < r.InputPerBatch)) continue;
                Add(new Advice($"{BuildingInfo.Name(b.Type)} is idle: no {string.Join(" or ", recipes.ConvertAll(r => ResourceKinds.Name(r.Input).ToLowerInvariant()))}", "Resources", null, false));
                break;
            }
            return list;
        }

        private const int GameDateMonths = 12;
        /// <summary>People without work worth a word from the advisor.</summary>
        private const int IdleWorth = 10;

        private static bool HasHomes(World world)
        {
            if (world.Zones != null && world.Zones.ZonedCount > 0) return true;
            foreach (var b in world.Buildings.All) if (b.Type.IsHousing) return true;
            return false;
        }

        private static string StoreFor(StorageKind s) => s switch
        {
            StorageKind.Food => "a granary",
            StorageKind.Wood => "a woodyard",
            StorageKind.Stone => "a stoneyard",
            StorageKind.Metal => "a strongroom",
            _ => "a warehouse",
        };
    }
}
