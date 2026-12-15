using System;
using System.Collections.Generic;
using System.Text;
using MarbleIron.Sim.Economy;

namespace MarbleIron.Sim.Buildings
{
    /// <summary>
    /// Plain-language names, purposes and status lines for buildings (D47, D48), shared by the Build menu and the
    /// building panel so both say the same thing. Engine-free, so the wording is tested without Unity.
    /// </summary>
    public static class BuildingInfo
    {
        /// <summary>"ind_2x2_WinePress" → "Wine press"; "civ_3x3_Forum" → "Forum"; "res_2x2_L3_B_LCourt" → "Home".</summary>
        public static string Name(BuildingType t)
        {
            if (t == null) return "";
            if (t.IsHousing) return t.Density == HousingDensity.Dense ? "Apartments" : "House";
            if (Farmland.IsField(t)) return "Field";
            if (Farmland.IsPasture(t)) return "Pasture";
            var p = t.Id.Split('_');
            string last = p[p.Length - 1];
            if (last == "MineExterior") return "Mine";
            if (last == "Principia") return "Headquarters";
            var sb = new StringBuilder(last.Length + 4);
            for (int i = 0; i < last.Length; i++)
            {
                char c = last[i];
                if (i > 0 && char.IsUpper(c) && !char.IsUpper(last[i - 1])) { sb.Append(' '); sb.Append(char.ToLowerInvariant(c)); }
                else sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>Whether the building is placed by the player, and so needs a road beside it (D48). Homes, fields and pastures grow by themselves.</summary>
        public static bool NeedsRoad(BuildingType t) => t != null && !t.IsHousing && !Farmland.IsGrown(t);

        /// <summary>One short line on what the building does, for the Build menu.</summary>
        public static string Purpose(BuildingType t)
        {
            if (t == null) return "";
            var service = Services.TypeOf(t);
            if (service != null)
                return service.CollectsTaxes ? $"Collects taxes within {service.Reach}"
                    : $"{Services.Name(service.Gives.Value)} for homes within {service.Reach}" + (WaterSupply.IsFountain(t) ? "; stands on an aqueduct" : "");
            if (WaterSupply.IsSpring(t)) return "Water source: by a river or the mountains";
            if (WaterSupply.IsCistern(t)) return "Stores water on the aqueduct, for sieges";
            var recipes = Workshops.RecipesFor(t);
            if (recipes.Count > 0)
            {
                var parts = new List<string>();
                foreach (var r in recipes) parts.Add($"{ResourceKinds.Name(r.Input)} → {ResourceKinds.Name(r.Output)}".ToLowerInvariant());
                return Capital(string.Join(", ", parts));
            }
            int store = Storage.BuildingCapacity(t, out var kind);
            if (store > 0) return $"Stores {store} {Storage.Name(kind).ToLowerInvariant()}";
            if (Farmland.IsFarmhouse(t)) return "Works farmland zoned round it";
            if (Farmland.IsLivestockFarm(t)) return "Works pasture zoned round it";
            if (Farmland.IsQuarry(t)) return "Digs quarry ground zoned round it";
            if (Extraction.IsMine(t)) return "Digs ore from the mountain";
            if (Forestry.IsLumberyard(t)) return "Fells trees round it";
            if (Food.FoodBuildings.IsFishingHut(t)) return "Fish, on the shore";
            if (Food.FoodBuildings.IsHuntingLodge(t)) return "Game from the woods";
            if (Food.FoodBuildings.IsGathererHut(t)) return "Berries from the land";
            switch (t.Id)
            {
                case Trade.TradeSystem.CaravanseraiId: return "Caravans for land trade";
                case Trade.TradeSystem.HarbourId: return "Ships for sea trade";
                case Trade.TradeSystem.ShipyardId: return "Builds ships";
                case Military.Army.HeadquartersId: return "Trains soldiers";
                case Military.Army.ArmoryId: return "Arms heavier troops";
            }
            return "";
        }

        /// <summary>
        /// What the building panel says about a building now, one line each: road, then what it does for the town.
        /// Lines starting with "!" are problems (shown in red).
        /// </summary>
        public static List<string> Status(World world, Building b)
        {
            var lines = new List<string>();
            var t = b.Type;
            if (NeedsRoad(t))
                lines.Add(world.Roads.Touches(b) ? "Connected to a road" : "!No road: draw a road that touches it, or it does nothing");
            if (world.Control != null && world.Control.EnemyHeld(b.Origin.X, b.Origin.Y)) lines.Add("!Held by the besiegers");
            if (t.IsHousing && world.Services != null && world.Population != null)
            {
                int beds = Population.HomeCapacity(b), now = world.Services.Beds(b);
                lines.Add($"{Population.ClassNames[(int)Population.ClassOfLevel(b.Level)]}, level {b.Level}: {b.Residents} people, room for {now} of {beds}");
                int want = Services.Required(b.Level), met = world.Services.Met(b);
                var have = new List<string>();
                for (int n = 0; n < Services.NeedCount; n++)
                {
                    var need = (Need)n;
                    if ((want & Services.Bit(need)) == 0) continue;
                    if ((met & Services.Bit(need)) != 0) have.Add(Services.Name(need));
                    else lines.Add($"!Wants {Services.Name(need).ToLowerInvariant()}: build {Services.Provider(need)} nearby");
                }
                if (have.Count > 0) lines.Add("Has " + string.Join(", ", have).ToLowerInvariant());
                lines.Add(b.Taxed ? "Pays taxes" : "Pays no taxes: no forum or tax office in reach");
                return lines;
            }
            var service = Services.TypeOf(t);
            if (service != null && world.Services != null)
            {
                int reach = world.Services.ReachOf(b);
                lines.Add((service.CollectsTaxes ? $"Collects taxes within {reach}" : $"{Services.Name(service.Gives.Value)} for homes within {reach}")
                          + $": reaches {world.Services.HomesReached(b)} homes");
            }
            else
            {
                string purpose = Purpose(t);
                if (purpose.Length > 0) lines.Add(purpose);
            }
            JobLines(world, b, lines);
            if (world.Water != null && WaterSupply.IsWaterworks(t)) WaterLines(world, b, lines);
            var recipes = Workshops.RecipesFor(t);
            if (recipes.Count > 0 && recipes.TrueForAll(r => world.Stockpile.Amount(r.Input) < r.InputPerBatch))
                lines.Add("!Idle: no " + string.Join(" or ", recipes.ConvertAll(r => ResourceKinds.Name(r.Input).ToLowerInvariant())) + " in the stores");
            return lines;
        }

        /// <summary>Who works here (D53): staff and class, and what is short. Fields and pastures say which farm works them.</summary>
        private static void JobLines(World world, Building b, List<string> lines)
        {
            var jobs = world.Jobs;
            if (jobs == null) return;
            var t = b.Type;
            if (Farmland.IsGrown(t))
            {
                var farm = jobs.FarmOf(b);
                if (farm == null) lines.Add(Farmland.IsField(t) ? "!No farmhouse works this field" : "!No livestock farm works this pasture");
                else lines.Add($"Worked from the {Name(farm.Type).ToLowerInvariant()}: {jobs.Percent(farm)}% of the yield comes in");
                return;
            }
            var spec = Jobs.SpecOf(t);
            if (!spec.Any) return;
            if (jobs.PriorityOf(b) == WorkPriority.Closed) { lines.Add("!Closed: its people work elsewhere"); return; }
            int need = jobs.JobsAt(b), have = jobs.Staffed(b);
            if (need == 0) return;   // no road or on lost ground: said above
            string who = Jobs.WorkerName(spec.Class);
            string high = jobs.PriorityOf(b) == WorkPriority.High ? " (high priority)" : "";
            if (have >= need) lines.Add($"Workers: {have} of {need} {who}{high}");
            else if (have == 0) lines.Add($"!No workers: needs {need} {who}. Zone {Jobs.HomesFor(spec.Class)}, or set it to high priority");
            else lines.Add($"!Short of hands: {have} of {need} {who}{high}, so it works at {jobs.Percent(b)}%. Zone {Jobs.HomesFor(spec.Class)}");
        }

        /// <summary>Spring houses, cisterns and fountains: whether water reaches them (D50).</summary>
        private static void WaterLines(World world, Building b, List<string> lines)
        {
            var water = world.Water;
            var t = b.Type;
            if (WaterSupply.IsSpring(t))
            {
                if (!world.Aqueducts.Touches(b)) lines.Add("!No aqueduct yet: press Aqueduct and drag from here to your homes");
                else if (water.SpringWorks(b)) lines.Add("Sends water down the aqueduct");
                return;
            }
            bool flows = water.OnFlowingChannel(b);
            if (WaterSupply.IsCistern(t))
            {
                int stored = water.Stored(b);
                lines.Add($"Holds water for {stored:N0} person-days ({stored * 100 / WaterSupply.CisternCapacity}% full)");
                lines.Add(flows ? "Filling from the aqueduct" : "!Not filling: no spring house feeds this aqueduct");
                return;
            }
            if (!water.Supplies(b)) lines.Add("!Dry: no spring house feeds this aqueduct and its cisterns are empty");
            else if (!flows) lines.Add($"!Running on cistern water: about {water.DaysLeft} days left");
        }

        private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
    }
}
