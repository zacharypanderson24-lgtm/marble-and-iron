using System;
using System.Text;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Military;

namespace MarbleIron.Sim.Combat
{
    public sealed partial class Battle
    {
        /// <summary>Gold and food the raiders carried off (when they won a raid).</summary>
        public int LootedGold { get; private set; }
        public int LootedFood { get; private set; }
        public int CitizensKilled { get; private set; }
        public bool Applied { get; private set; }

        /// <summary>
        /// Writes the battle back into the world, once (SIEGE.md: the city is persistent). A raid: formations keep
        /// their losses and gain experience, armed citizens who fell are gone from their homes, wall damage stays
        /// until repaired, engines that were lost are gone, and a lost raid costs a quarter of the gold and food.
        /// An assault (the siege exercise) only gives experience.
        /// </summary>
        private void ApplyResult()
        {
            if (Applied) return;
            Applied = true;
            bool playerWon = (Outcome == BattleOutcome.AttackersWon) == (PlayerSide == Side.Attackers);
            var army = _world.Army;
            var sb = new StringBuilder(Summary);
            int lost = 0, killed = 0;
            foreach (var g in _groups)
            {
                if (g.Side == PlayerSide) lost += g.StartStrength - g.Strength;
                else killed += g.StartStrength - g.Strength;
            }
            sb.Append($" Your losses: {lost}. Enemy losses: {killed}.");

            if (army != null)
                foreach (var g in _groups)
                {
                    if (g.FormationId == 0 || g.Side != PlayerSide) continue;
                    var f = army.Find(g.FormationId);
                    if (f == null) continue;
                    f.Experience = Math.Min(100, f.Experience + (Kind == BattleKind.Assault ? 3 : playerWon ? 8 : 4));
                    if (Kind == BattleKind.Assault) continue;
                    f.Strength = Math.Max(0, f.Strength - (g.StartStrength - g.Strength));
                    f.Morale = Math.Max(0, Math.Min(100, f.Morale + (playerWon ? 10 : -15)));
                }

            if (Kind == BattleKind.Raid || Kind == BattleKind.Siege)
            {
                // Armed citizens who fell.
                int dead = 0;
                foreach (var g in _groups) if (g.Side == Side.Defenders && g.FormationId == 0) dead += g.StartStrength - g.Strength;
                CitizensKilled = RemoveResidents(dead);
                // Walls keep their damage.
                if (_world.Walls != null)
                    for (int i = 0; i < _w * _h; i++)
                    {
                        if (_wallHpStart[i] <= _wallHp[i]) continue;
                        var t = World(i);
                        int scale = _world.Walls.Hp(t.X, t.Y) > 0 && _wallHpStart[i] > _world.Walls.Hp(t.X, t.Y) ? 2 : 1;   // iron-bound gates had double
                        _world.Walls.Damage(t.X, t.Y, (_wallHpStart[i] - _wallHp[i]) / scale);
                    }
                if (!playerWon) Loot(sb);
            }
            else if (Kind == BattleKind.Assault) sb.Append(" A siege exercise: nobody really died and the walls are untouched.");
            Summary = sb.ToString();
            if (Kind == BattleKind.Expedition && Expedition != null) _world.Expeditions?.BattleOver(Expedition, playerWon, Summary);
            if ((Kind == BattleKind.Siege || Kind == BattleKind.Sally) && _world.Siege != null)
            {
                _world.Siege.AfterBattle(_world, this, Kind == BattleKind.Siege ? Side.Attackers : Side.Defenders);
                Summary += " " + (_world.Siege?.News ?? _world.LastSiegeEnded);
            }
        }

        private int RemoveResidents(int dead)
        {
            if (dead <= 0 || _world.Buildings == null) return 0;
            int left = dead;
            foreach (var b in _world.Buildings.All)
            {
                if (left == 0) break;
                if (!b.Type.IsHousing || b.Residents == 0) continue;
                int n = Math.Min(b.Residents, left);
                b.Residents -= n;
                left -= n;
            }
            return dead - left;
        }

        private void Loot(StringBuilder sb)
        {
            var store = _world.Stockpile;
            int gold = store.Amount(ResourceKind.GoldMetal) * LootPercent / 100;
            if (gold > 0) store.TryTake(ResourceKind.GoldMetal, gold);
            int food = 0;
            foreach (var k in Food.Agriculture.Foods)
            {
                int n = store.Amount(k) * LootPercent / 100;
                if (n > 0 && store.TryTake(k, n)) food += n;
            }
            LootedGold = gold;
            LootedFood = food;
            sb.Append($" The raiders carried off {gold} gold and {food} food.");
        }

        /// <summary>Leaves the battle screen once it is over; the city's days start again.</summary>
        public void Close()
        {
            if (!Finished) Concede();
            if (_world.Battle == this) _world.Battle = null;
        }
    }

    /// <summary>Raiders attack the town now (D37). The player defends. For testing walls; raids from other realms come with campaigns.</summary>
    public sealed class StartRaidCommand : ICommand
    {
        public CommandResult Validate(World world)
        {
            if (world.Terrain == null) return CommandResult.Reject("This world has no map");
            if (world.Battle != null) return CommandResult.Reject("A battle is already being fought");
            return CommandResult.Ok;
        }

        public void Apply(World world) => world.Battle = Battle.CreateRaid(world);
    }

    /// <summary>The player's army assaults a garrison on the town's own layout from one edge (the siege exercise, D37).</summary>
    public sealed class StartAssaultCommand : ICommand
    {
        public Edge From { get; }
        public StartAssaultCommand(Edge from) { From = from; }

        public CommandResult Validate(World world)
        {
            if (world.Terrain == null) return CommandResult.Reject("This world has no map");
            if (world.Battle != null) return CommandResult.Reject("A battle is already being fought");
            if (world.Army == null || world.Army.Soldiers == 0) return CommandResult.Reject("Raise some troops first");
            return CommandResult.Ok;
        }

        public void Apply(World world) => world.Battle = Battle.CreateAssault(world, From);
    }
}
