using System;
using System.Collections.Generic;
using MarbleIron.Core;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Economy;

namespace MarbleIron.Sim.Food
{
    /// <summary>
    /// Food for the settlement (D28). Fields are harvested once a year on the last day of the ripe season;
    /// herds, fishing huts, hunting lodges and gatherers bring food in every month. Everything goes into the
    /// shared <see cref="Stockpile"/>. Each month every person eats one unit, taken from all foods in proportion
    /// to what is stored, so a varied store gives a varied diet. Variety (how many food groups people ate)
    /// raises happiness and health a little but is never needed to survive. Reserves are shown as one total;
    /// the per-food numbers are for the expanded menu. Also tracks the settlement stage, which opens crops and
    /// herds (owner's progression table). PROVISIONAL: rates and thresholds are first guesses.
    /// </summary>
    public sealed class FoodSupply
    {
        /// <summary>Food in store when a new settlement is founded: a year for 60 people.</summary>
        public const int StartingWheat = 360, StartingVegetables = 180, StartingBerries = 180;
        /// <summary>A food group counts towards variety when it is at least this share (percent) of what people ate.</summary>
        public const int VarietyShare = 10;
        /// <summary>Most extra yield ploughing oxen (cattle pasture) give fields, percent.</summary>
        public const int MaxOxenBonus = 20;
        /// <summary>Extra field yield once the settlement is a prosperous city (large-scale agriculture), percent.</summary>
        public const int CityBonus = 20;

        private const int Kinds = 256;
        private readonly World _world;
        private readonly int[][] _producedByMonth = new int[GameDate.MonthsPerYear][];
        private readonly int[] _herdCarry = new int[Kinds];
        private readonly int[] _eatenLastMonth = new int[Kinds];
        private int _month;
        private int _forecastBuildingRev = -1, _forecastZoneRev = -1, _forecastRoadRev = -1, _forecastWaterRev = -1, _forecastControlRev = -1, _forecastJobsRev = -1;

        public Climate Climate { get; }
        /// <summary>Highest stage reached; never goes back.</summary>
        public SettlementStage Stage { get; private set; }
        /// <summary>Bumped whenever any number here changes, for the UI.</summary>
        public int Revision { get; private set; }

        /// <summary>Food units eaten last month (one per person).</summary>
        public int EatenLastMonth { get; private set; }
        /// <summary>People who went without food last month (0 when everyone ate).</summary>
        public int ShortLastMonth { get; private set; }
        /// <summary>The day the town last ate its monthly ration (when <see cref="ShortLastMonth"/> was set), or −1.</summary>
        public int LastMealDay { get; private set; } = -1;
        /// <summary>Food groups that made up at least 10% of last month's meals (or of the store, before anyone has eaten).</summary>
        public int GroupsEaten { get; private set; }
        /// <summary>0 plain, 1 some variety, 2 varied, 3 rich diet.</summary>
        public int VarietyLevel { get; private set; }
        /// <summary>Happiness from a varied diet, 0–10 points. Never negative: a plain diet costs nothing.</summary>
        public int HappinessBonus => VarietyBonus[VarietyLevel];
        /// <summary>Health from a varied diet, 0–10 points. Never negative.</summary>
        public int HealthBonus => VarietyBonus[VarietyLevel];
        private static readonly int[] VarietyBonus = { 0, 3, 6, 10 };
        public static readonly string[] VarietyNames = { "Plain", "Some variety", "Varied", "Rich" };

        /// <summary>Food units a year the current fields, herds and food buildings are expected to give.</summary>
        public int ForecastYear { get; private set; }
        /// <summary>The part of <see cref="ForecastYear"/> that comes from fields, all of it at the harvest; the rest comes in month by month.</summary>
        public int FieldForecastYear { get; private set; }

        /// <summary>
        /// How many people the settlement can feed (read by Population): the larger of a year's expected food
        /// spread over the year and the food in store spread over a year. Stable through the harvest cycle:
        /// just after harvest the store carries it, just before harvest the forecast does.
        /// </summary>
        public int PeopleFed => Math.Max(ForecastYear, Total) / GameDate.MonthsPerYear;

        public FoodSupply(World world)
        {
            _world = world ?? throw new ArgumentNullException(nameof(world));
            for (int m = 0; m < _producedByMonth.Length; m++) _producedByMonth[m] = new int[Kinds];
            if (world.Terrain != null) Climate = new Climate(world.Terrain);
            var store = world.Stockpile;
            store.Add(ResourceKind.Wheat, StartingWheat);
            store.Add(ResourceKind.Vegetables, StartingVegetables);
            store.Add(ResourceKind.Berries, StartingBerries);
            UpdateVariety(null);
        }

        public static void Register(Simulation sim)
        {
            if (sim.World.Food == null || sim.World.Terrain == null) return;
            sim.Scheduler.Daily("food outlook", w => w.Food.Daily());
            sim.Scheduler.Yearly("harvest", w => w.Food.Harvest(), GameDate.DaysPerYear - 1);
            sim.Scheduler.Monthly("food", w => w.Food.Monthly());
        }

        // ---- Reading ----

        /// <summary>All food in store, in units (one feeds one person for a month).</summary>
        public int Total => _world.Stockpile.Total(Agriculture.Foods);

        public int Amount(ResourceKind kind) => _world.Stockpile.Amount(kind);

        /// <summary>Months the store lasts at the current population (99 when nobody is eating).</summary>
        public int MonthsOfFood { get { int pop = Population; return pop <= 0 ? 99 : Math.Min(99, Total / pop); } }

        /// <summary>Units of this good brought in over the last 12 months.</summary>
        public int ProducedLastYear(ResourceKind kind)
        {
            int sum = 0;
            foreach (var month in _producedByMonth) sum += month[(int)kind];
            return sum;
        }

        public int EatenLastMonthOf(ResourceKind kind) => _eatenLastMonth[(int)kind];

        private int Population => _world.Population != null ? _world.Population.Total : 0;

        // ---- Daily ----

        internal void Daily()
        {
            int pop = Population;
            while (Stage < SettlementStage.ProsperousCity && pop >= Agriculture.StagePopulation[(int)Stage + 1])
            {
                Stage++;
                Revision++;
            }
            _world.Water?.Refresh();
            int waterRev = _world.Water?.Revision ?? 0, controlRev = _world.Control?.Revision ?? 0, jobsRev = _world.Jobs?.Revision ?? 0;
            if (_forecastJobsRev != jobsRev || _forecastBuildingRev != _world.Buildings.Revision || _forecastZoneRev != _world.Zones.Revision || _forecastRoadRev != _world.Roads.Revision
                || _forecastWaterRev != waterRev || _forecastControlRev != controlRev)
            {
                _forecastWaterRev = waterRev;
                _forecastJobsRev = jobsRev;
                _forecastControlRev = controlRev;
                _forecastBuildingRev = _world.Buildings.Revision;
                _forecastZoneRev = _world.Zones.Revision;
                _forecastRoadRev = _world.Roads.Revision;
                int f = Forecast();
                if (f != ForecastYear) { ForecastYear = f; Revision++; }
            }
        }

        private int Forecast()
        {
            int food = 0, fields = 0;
            int bonus = FieldBonus();
            foreach (var b in _world.Buildings.All)
            {
                if ((Farmland.IsField(b.Type) || Farmland.IsPasture(b.Type)) && Lost(b)) continue;   // D50: lost ground grows nothing for you
                if (Farmland.IsField(b.Type))
                {
                    var crop = _world.Farmland.CropAt(b.Origin.X, b.Origin.Y);
                    if (Agriculture.IsFood(Agriculture.Produce(crop))) fields += Hands(b, FieldYield(crop, b.Origin.X, b.Origin.Y, bonus + Irrigation(b)));
                }
                else if (Farmland.IsPasture(b.Type))
                {
                    var animal = HerdAt(b);
                    foreach (var o in Agriculture.Outputs(animal))
                        if (Agriculture.IsFood(o.Kind)) food += Hands(b, o.PerTileYear * Climate.Grazing(animal, b.Origin.X, b.Origin.Y) / 100);
                }
                else if (FoodBuildings.Gathers(b.Type) != ResourceKind.None)
                    food += FoodBuildings.MonthlyCatch(_world, b) * GameDate.MonthsPerYear;
            }
            FieldForecastYear = fields;
            return food + fields;
        }

        // ---- Harvest ----

        /// <summary>Extra field yield, percent: ploughing oxen (one point per two cattle pasture tiles, up to 20) and the city bonus.</summary>
        public int FieldBonus()
        {
            int cattle = 0;
            foreach (var b in _world.Buildings.All)
                if (Farmland.IsPasture(b.Type) && HerdAt(b) == Livestock.Cattle) cattle++;
            return Math.Min(MaxOxenBonus, cattle / 2) + (Stage == SettlementStage.ProsperousCity ? CityBonus : 0);
        }

        /// <summary>What one field of <paramref name="crop"/> on (x, y) gives at harvest.</summary>
        public int FieldYield(Crop crop, int x, int y, int bonusPercent) =>
            Agriculture.YieldPerField(crop) * Climate.Suitability(crop, x, y) / 100 * (100 + bonusPercent) / 100;

        /// <summary>A field or pasture on ground the besiegers hold: it gives you nothing until retaken (D50).</summary>
        private bool Lost(Building b) => _world.Control != null && _world.Control.EnemyHeld(b.Origin.X, b.Origin.Y);

        /// <summary>A field's or pasture's yield cut to its farm's staffing (D53): half the hands, half the harvest.</summary>
        private int Hands(Building fieldOrPasture, int amount) =>
            _world.Jobs == null ? amount : (int)((long)amount * _world.Jobs.FieldPercent(fieldOrPasture) / 100);

        /// <summary>Extra yield of a field watered from a flowing aqueduct, percent (D50).</summary>
        public int Irrigation(Building field) =>
            _world.Water != null && _world.Water.Irrigated(field.Origin.X, field.Origin.Y) ? WaterSupply.IrrigationBonus : 0;

        internal void Harvest()
        {
            int bonus = FieldBonus();
            var produced = _producedByMonth[_month];
            foreach (var b in _world.Buildings.All)
            {
                if (!Farmland.IsField(b.Type) || Lost(b) || !_world.Farmland.Served(ZoneKind.Farmland, b.Origin.X, b.Origin.Y)) continue;
                var crop = _world.Farmland.CropAt(b.Origin.X, b.Origin.Y);
                int units = Hands(b, FieldYield(crop, b.Origin.X, b.Origin.Y, bonus + Irrigation(b)));   // brought in as far as the farm has hands (D53)
                var kind = Agriculture.Produce(crop);
                _world.Stockpile.Add(kind, units);
                produced[(int)kind] += units;
            }
            Revision++;
        }

        // ---- Monthly ----

        private Livestock HerdAt(Building pasture)
        {
            var a = (Livestock)_world.Zones.ChoiceAt(pasture.Origin.X, pasture.Origin.Y);
            return _world.Zones.At(pasture.Origin.X, pasture.Origin.Y) != ZoneKind.Pasture ? Livestock.None : a == Livestock.None ? Livestock.Chickens : a;
        }

        internal void Monthly()
        {
            // A new month's slot in the 12-month record. (The harvest, on the year's last day, counts in the month it falls in.)
            _month = (_world.Date.Month - 1) % GameDate.MonthsPerYear;
            var produced = _producedByMonth[_month];
            Array.Clear(produced, 0, produced.Length);

            // Herds: yearly output per pasture tile, paid out a twelfth a month (remainders carried, nothing lost).
            var yearly = new int[Kinds];
            foreach (var b in _world.Buildings.All)
            {
                if (!Farmland.IsPasture(b.Type) || Lost(b) || !_world.Farmland.Served(ZoneKind.Pasture, b.Origin.X, b.Origin.Y)) continue;
                var animal = HerdAt(b);
                foreach (var o in Agriculture.Outputs(animal))
                    yearly[(int)o.Kind] += Hands(b, o.PerTileYear * Climate.Grazing(animal, b.Origin.X, b.Origin.Y) / 100);
            }
            foreach (var kind in Agriculture.Goods)
            {
                int k = (int)kind;
                _herdCarry[k] += yearly[k];
                int units = _herdCarry[k] / GameDate.MonthsPerYear;
                _herdCarry[k] -= units * GameDate.MonthsPerYear;
                if (units > 0) { _world.Stockpile.Add(kind, units); produced[k] += units; }
            }

            // Fishing, hunting, gathering.
            foreach (var b in _world.Buildings.All)
            {
                var kind = FoodBuildings.Gathers(b.Type);
                if (kind == ResourceKind.None) continue;
                int units = FoodBuildings.MonthlyCatch(_world, b);
                if (units > 0) { _world.Stockpile.Add(kind, units); produced[(int)kind] += units; }
            }

            Eat(Population + (_world.Army != null ? _world.Army.ExtraRations : 0));   // soldiers eat a ration and a half (D33)
            Revision++;
        }

        /// <summary>Everyone eats one unit, taken from every food in proportion to its stock (remainders in menu order).</summary>
        private void Eat(int people)
        {
            Array.Clear(_eatenLastMonth, 0, _eatenLastMonth.Length);
            var store = _world.Stockpile;
            long total = Total;
            int need = people;
            if (need <= 0)
            {
                EatenLastMonth = 0; ShortLastMonth = 0;
                UpdateVariety(null);
                return;
            }
            int eaten = 0;
            if (total <= need)
            {
                foreach (var kind in Agriculture.Foods)
                {
                    int a = store.Amount(kind);
                    if (a > 0 && store.TryTake(kind, a)) { _eatenLastMonth[(int)kind] = a; eaten += a; }
                }
            }
            else
            {
                foreach (var kind in Agriculture.Foods)
                {
                    int take = (int)(store.Amount(kind) * (long)need / total);
                    if (take > 0 && store.TryTake(kind, take)) { _eatenLastMonth[(int)kind] += take; eaten += take; }
                }
                while (eaten < need)
                {
                    bool any = false;
                    foreach (var kind in Agriculture.Foods)
                    {
                        if (eaten >= need) break;
                        if (store.TryTake(kind, 1)) { _eatenLastMonth[(int)kind]++; eaten++; any = true; }
                    }
                    if (!any) break;
                }
            }
            EatenLastMonth = eaten;
            ShortLastMonth = need - eaten;
            LastMealDay = _world.Date.Day;
            UpdateVariety(_eatenLastMonth);
        }

        private void UpdateVariety(int[] eaten)
        {
            var share = new int[Agriculture.Groups.Length + 1];
            int total = 0;
            foreach (var kind in Agriculture.Foods)
            {
                int n = eaten != null ? eaten[(int)kind] : _world.Stockpile.Amount(kind);
                share[(int)Agriculture.GroupOf(kind)] += n;
                total += n;
            }
            int groups = 0;
            if (total > 0)
                foreach (var g in Agriculture.Groups)
                    if (share[(int)g] * 100 >= total * VarietyShare) groups++;
            GroupsEaten = groups;
            VarietyLevel = groups <= 1 ? 0 : groups == 2 ? 1 : groups <= 4 ? 2 : 3;
        }
    }
}
