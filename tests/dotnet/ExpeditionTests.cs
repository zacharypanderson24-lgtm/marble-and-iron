using System.Collections.Generic;
using System.Linq;
using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Combat;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Geography;
using MarbleIron.Sim.Military;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Tests
{
    /// <summary>D39: expeditions against other settlements, baggage, plunder and conquest.</summary>
    public static class ExpeditionTests
    {
        [Test]
        public static void BaggageKindsFollowTheOwnersTable()
        {
            Assert.Equal(100, UnitTypes.Get(UnitKind.PackDonkey).Carry, "donkey");
            Assert.Equal(200, UnitTypes.Get(UnitKind.PackMule).Carry, "mule");
            Assert.Equal(500, UnitTypes.Get(UnitKind.OxCart).Carry, "ox cart");
            Assert.Equal(350, UnitTypes.Get(UnitKind.HorseWagon).Carry, "horse wagon");
            Assert.That(UnitTypes.Get(UnitKind.OxCart).MarchKm < UnitTypes.Get(UnitKind.PackDonkey).MarchKm, "oxen are slow");
            Assert.That(UnitTypes.Get(UnitKind.PackDonkey).MarchKm < UnitTypes.Get(UnitKind.PackMule).MarchKm, "donkeys moderate, mules fast");
            Assert.That(UnitTypes.Get(UnitKind.PackMule).SureFooted, "mules in the mountains");
            foreach (var t in UnitTypes.All) Assert.That(t.MarchKm > 0, t.Name + " marches");
            foreach (var t in UnitTypes.All) Assert.That(t.IsBaggage == (t.Carry > 0), t.Name + " carries only if baggage");
        }

        [Test]
        public static void MulesKeepTheirPaceInTheMountains()
        {
            var w = WorldFactory.Create(42);
            var map = w.Map;
            // Find a straight run of hills or mountains.
            TileCoord a = default, b = default;
            bool found = false;
            for (int y = 0; y < map.Height && !found; y++)
                for (int x = 0; x + 6 < map.Width && !found; x++)
                {
                    bool all = true;
                    for (int i = 0; i <= 6; i++) { var t = map.Terrain(x + i, y); if (t != MapTerrain.Hills && t != MapTerrain.Mountains) { all = false; break; } }
                    if (all) { a = new TileCoord(x, y); b = new TileCoord(x + 6, y); found = true; }
                }
            Assert.That(found, "a mountain range on the map");
            int mule = March.Days(map, a, b, new[] { UnitTypes.Get(UnitKind.PackMule) });
            int wagon = March.Days(map, a, b, new[] { UnitTypes.Get(UnitKind.HorseWagon) });
            Assert.That(mule < wagon, $"mules beat wagons over mountains: {mule} vs {wagon} days");
            int mixed = March.Days(map, a, b, new[] { UnitTypes.Get(UnitKind.PackMule), UnitTypes.Get(UnitKind.OxCart) });
            Assert.That(mixed >= wagon, "the slowest sets the pace");
        }

        [Test]
        public static void SettlementSitesAreGeneratedFromTheirSize()
        {
            var w = WorldFactory.Create(42);
            var p = w.Politics;
            var village = p.Settlements.First(s => s.Kind == SettlementKind.Village && !s.IsPlayerHome);
            var city = p.Settlements.First(s => s.Kind == SettlementKind.City && !s.IsPlayerHome);
            var v = SettlementSite.Build(w, village);
            var c = SettlementSite.Build(w, city);
            Assert.That(v.Buildings.All.Any(b => b.Type.Id == SettlementSite.ForumId), "village forum");
            Assert.That(c.Buildings.All.Any(b => b.Type.Id == SettlementSite.ForumId), "city forum");
            int vh = v.Buildings.All.Count(b => b.Type.IsHousing), ch = c.Buildings.All.Count(b => b.Type.IsHousing);
            Assert.That(vh > 3 && ch > vh, $"houses by size: village {vh}, city {ch}");
            Assert.Equal(0, v.Walls.Count, "villages have no walls");
            Assert.That(c.Walls.Count > 20, "cities are walled");
            bool gate = false;
            for (int y = 0; y < c.Terrain.Height; y++) for (int x = 0; x < c.Terrain.Width; x++) if (WallMap.IsGate(c.Walls.At(x, y))) gate = true;
            Assert.That(gate, "the city has gates");
            var again = SettlementSite.Build(w, city);
            Assert.Equal(c.Buildings.All.Count(), again.Buildings.All.Count(), "same town every time");
        }

        private static (Simulation sim, MapSettlement target) Ready(int soldiers)
        {
            var w = WorldFactory.Create(42);
            var sim = new Simulation(w);
            w.Army.PeopleOverride = soldiers * 5;
            w.Stockpile.Add(ResourceKind.GoldMetal, 3000);   // pay for the year
            var p = w.Politics;
            var home = p.PlayerHome;
            var target = p.Settlements
                .Where(s => s.Kind == SettlementKind.Village && !p.InPlayerRealm(s))
                .OrderBy(s => WorldPolitics.Distance2(s, home.Cell.X, home.Cell.Y)).First();
            return (sim, target);
        }

        private static void Fight(Battle b)
        {
            int step = 0;
            while (!b.Finished)
            {
                if (step++ % 20 == 0)
                    foreach (var g in b.Groups)
                        if (g.Side == Side.Attackers && g.Active) b.Command(g.Id, OrderKind.Advance, b.Heart);
                b.StepOnce();
            }
        }

        [Test]
        public static void AnExpeditionMarchesFightsConquersAndBringsLootHome()
        {
            var (sim, target) = Ready(400);
            var w = sim.World;
            for (int i = 0; i < 4; i++) Assert.That(sim.Submit(new RaiseFormationCommand(UnitKind.Militia)).Accepted, "militia");
            Assert.That(sim.Submit(new RaiseFormationCommand(UnitKind.PackDonkey)).Accepted, "donkeys");
            sim.RunDays(220);
            var ids = w.Army.Formations.Select(f => f.Id).ToList();
            Assert.That(w.Army.Formations.All(f => f.Strength > 0), "all raised");
            int capacity = w.Expeditions.Capacity(ids);
            Assert.That(capacity >= 1000, "the donkeys carry a thousand: " + capacity);

            Assert.That(sim.Submit(new LaunchExpeditionCommand(target.Id, ids)).Accepted, "launched");
            sim.Tick();
            var e = w.Expeditions.All[0];
            Assert.Equal(ExpeditionStage.Marching, e.Stage, "marching");
            Assert.That(w.Army.Formations.All(f => !f.AtHome), "everyone is away");
            Assert.That(!sim.Submit(new LaunchExpeditionCommand(target.Id, ids)).Accepted, "can't send them twice");

            int guard = 0;
            while (w.Battle == null && guard++ < 400) sim.Tick();
            Assert.That(w.Battle != null && w.Battle.IsAway, "a battle at the target");
            Assert.That(w.Battle.TargetName == target.Name, "fought at " + target.Name);
            Assert.That(w.Battle.Groups.All(g => g.Side == Side.Defenders || !UnitTypes.Get(g.Kind).IsBaggage), "baggage stays in camp");
            Assert.That(w.Battle.Site.Buildings.All.Any(b => b.Type.Id == SettlementSite.ForumId), "on their street plan");
            Fight(w.Battle);
            Assert.Equal(BattleOutcome.AttackersWon, w.Battle.Outcome, w.Battle.Summary);
            w.Battle.Close();

            Assert.Equal(ExpeditionStage.Holding, e.Stage, "holding the town");
            Assert.That(w.Politics.InPlayerRealm(target), "conquered");
            Assert.That(e.CargoTotal > 0 && e.CargoTotal <= w.Expeditions.Capacity(e.FormationIds), $"loaded within capacity: {e.CargoTotal}");
            int gold = w.Stockpile.Amount(ResourceKind.GoldMetal), wheat = w.Stockpile.Amount(ResourceKind.Wheat);
            int carriedGold = e.CargoOf(ResourceKind.GoldMetal);

            int garrison = e.FormationIds[0];
            Assert.That(sim.Submit(new SendExpeditionHomeCommand(e.Id, garrison)).Accepted, "home");
            sim.Tick();
            var back = w.Expeditions.All.First(x => x.Id != e.Id);
            Assert.Equal(ExpeditionStage.Returning, back.Stage, "coming home");
            guard = 0;
            while (back.Stage != ExpeditionStage.Home && guard++ < 400) sim.Tick();
            Assert.Equal(ExpeditionStage.Home, back.Stage, "home");
            Assert.That(carriedGold > 0 && w.Stockpile.Amount(ResourceKind.Wheat) > wheat, "plunder came home");
            Assert.That(w.Army.Find(garrison).AwayOn == e.Id, "the garrison stays");
            Assert.That(w.Army.Formations.Count(f => f.AtHome) == w.Army.Formations.Count - 1, "the rest are home");

            // A tributary now (D52): resentful at first, settling while held; squeezed and left alone, its people rise.
            var prov = w.Provinces.Of(target.Id);
            Assert.That(prov != null && prov.Conquered, "a conquered province");
            sim.RunDays(360);
            Assert.That(w.Politics.InPlayerRealm(target), "held by a garrison");
            Assert.That(prov.Contentment > Provinces.ConqueredContentment, "its people settled under the garrison: " + prov.Contentment);
            Assert.That(sim.Submit(new SendExpeditionHomeCommand(e.Id)).Accepted, "garrison recalled");
            Assert.That(sim.Submit(new SetProvinceOrderCommand(target.Id, ProvinceOrder.Tribute)).Accepted, "squeeze it");
            sim.Tick();
            prov.Contentment = 0;
            sim.RunDays(360 * 2);
            Assert.That(!w.Politics.InPlayerRealm(target), "without a garrison its people threw off your rule");
        }

        [Test]
        public static void ALostExpeditionComesHomeEmptyHanded()
        {
            var (sim, target) = Ready(400);
            var w = sim.World;
            Assert.That(sim.Submit(new RaiseFormationCommand(UnitKind.Slingers)).Accepted, "slingers");
            sim.RunDays(40);
            var ids = w.Army.Formations.Select(f => f.Id).ToList();
            Assert.That(sim.Submit(new LaunchExpeditionCommand(target.Id, ids)).Accepted, "launched");
            int guard = 0;
            while (w.Battle == null && guard++ < 400) sim.Tick();
            w.Battle.Concede();
            w.Battle.Close();
            var e = w.Expeditions.All[0];
            Assert.Equal(ExpeditionStage.Returning, e.Stage, "falling back");
            Assert.Equal(0, e.CargoTotal, "no loot");
            Assert.That(!w.Politics.InPlayerRealm(target), "not conquered");
        }
    }
}
