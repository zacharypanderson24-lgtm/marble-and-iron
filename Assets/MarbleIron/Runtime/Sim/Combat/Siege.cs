using System;
using System.Collections.Generic;
using MarbleIron.Core;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Military;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim.Combat
{
    /// <summary>
    /// An army besieging the settlement (D45, owner 2026-12-14: parts of the settlement map become controlled by
    /// the besieging army; you can't do anything there, and it must be clear what is still yours). It camps at
    /// the edge of the map and holds the ground round its camp (<see cref="ControlMap"/>). Each week it pushes
    /// its lines forward across open ground; walls stop it. Every few weeks it storms the town: that battle is
    /// fought like a raid, and afterwards each tile goes to whichever side's surviving men are nearer (walls
    /// count). You can sally out against its camp at any time: take the camp and the siege is broken. If its
    /// men fall below a third, or its supplies run out, it marches away and the ground is yours again. If it takes
    /// the heart of the town it sacks it and leaves. Every number is PROVISIONAL.
    /// </summary>
    public sealed class Siege
    {
        public const int StartSupplies = 120, AssaultEvery = 30, CreepEvery = 7, CreepTiles = 2, MaxReach = 40, CampRadius = 8;
        /// <summary>The besiegers give up when fewer than this share of their men are left.</summary>
        public const int BreakPercent = 35;

        internal readonly List<GroupSpec> Force = new List<GroupSpec>();
        public string EnemyName { get; }
        public TileCoord Camp { get; internal set; }
        public int StartMen { get; }
        public int Men { get { int n = 0; foreach (var g in Force) n += g.Strength; return n; } }
        public int SuppliesLeft { get; internal set; } = StartSupplies;
        public int NextAssaultIn { get; internal set; } = AssaultEvery;
        public int DaysSoFar { get; internal set; }
        /// <summary>What happened last, for the screen.</summary>
        public string News { get; internal set; } = "";
        /// <summary>Once over (lifted, broken or the town sacked), why; the world's <see cref="World.Siege"/> is then null.</summary>
        public string Ended { get; internal set; }
        public int Revision { get; private set; }

        internal Siege(string enemy, List<GroupSpec> force, TileCoord camp)
        {
            EnemyName = enemy;
            Force.AddRange(force);
            StartMen = Men;
            Camp = camp;
        }

        internal void Touch() => Revision++;

        /// <summary>The last siege that ended, and why (for the message after it).</summary>
        public static string LastEnded(World w) => w.LastSiegeEnded;

        public static void Register(Simulation sim)
        {
            if (sim.World.Control == null) return;
            sim.Scheduler.Daily("siege", w => w.Siege?.Daily(w));
        }

        // ---- Starting ----

        public static CommandResult CanStart(World world)
        {
            if (world.Terrain == null || world.Control == null) return CommandResult.Reject("This world has no map");
            if (world.Siege != null) return CommandResult.Reject("The town is already under siege");
            if (world.Battle != null) return CommandResult.Reject("A battle is being fought");
            return CommandResult.Ok;
        }

        /// <summary>True once the besiegers took the heart of the town and sacked it.</summary>
        public bool Sacked { get; private set; }

        /// <param name="men">How many besiegers come (a rival realm's army, D51); 0 sizes them to the town.</param>
        internal static Siege Start(World world, string enemy, int men = 0)
        {
            var probe = Battle.CreateSiegeProbe(world, out var force, men);
            var s = new Siege(enemy, force, probe.AttackerEntry);
            world.Siege = s;
            s.HoldCamp(world);
            s.News = $"{enemy} has camped at the edge of your land with {s.Men} men.";
            s.Touch();
            return s;
        }

        private void HoldCamp(World world)
        {
            foreach (int i in Reach(world, new List<TileCoord> { Camp }, CampRadius)) world.Control.Set(i % world.Terrain.Width, i / world.Terrain.Width, true);
        }

        // ---- Each day ----

        internal void Daily(World world)
        {
            DaysSoFar++;
            if (SuppliesLeft > 0) SuppliesLeft--;
            if (SuppliesLeft == 0) { End(world, $"{EnemyName} ran out of supplies and marched away."); return; }
            if (DaysSoFar % CreepEvery == 0) Creep(world);
            if (NextAssaultIn > 0) NextAssaultIn--;
            if (NextAssaultIn == 0 && world.Battle == null)
            {
                NextAssaultIn = AssaultEvery;
                world.Battle = Battle.CreateSiegeAssault(world, this);
                News = $"{EnemyName} storms the town!";
                Touch();
            }
        }

        /// <summary>The siege lines move forward: every tile within a couple of steps of enemy ground, across open country (not through walls), up to a limit from the camp.</summary>
        private void Creep(World world)
        {
            var control = world.Control;
            var map = world.Terrain;
            var front = new List<TileCoord>();
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                    if (control.EnemyHeld(x, y)) front.Add(new TileCoord(x, y));
            if (front.Count == 0) front.Add(Camp);
            int before = control.EnemyCount;
            foreach (int i in Reach(world, front, CreepTiles))
            {
                int x = i % map.Width, y = i / map.Width;
                if (Math.Max(Math.Abs(x - Camp.X), Math.Abs(y - Camp.Y)) > MaxReach) continue;
                control.Set(x, y, true);
            }
            if (control.EnemyCount > before) { News = $"{EnemyName} pushes the siege lines forward: they hold {control.EnemyCount:N0} tiles."; Touch(); }
        }

        /// <summary>Tiles within <paramref name="steps"/> 4-neighbour steps of the sources over passable ground, not through standing walls or gates.</summary>
        private static List<int> Reach(World world, List<TileCoord> sources, int steps)
        {
            var map = world.Terrain;
            int w = map.Width, h = map.Height;
            var depth = new Dictionary<int, int>();
            var queue = new Queue<int>();
            foreach (var s in sources)
            {
                if (!map.InBounds(s.X, s.Y)) continue;
                int i = s.Y * w + s.X;
                if (depth.ContainsKey(i)) continue;
                depth[i] = 0;
                queue.Enqueue(i);
            }
            int[] dx = { 1, 0, -1, 0 }, dy = { 0, 1, 0, -1 };
            while (queue.Count > 0)
            {
                int u = queue.Dequeue(), d = depth[u];
                if (d >= steps) continue;
                int ux = u % w, uy = u / w;
                for (int k = 0; k < 4; k++)
                {
                    int vx = ux + dx[k], vy = uy + dy[k];
                    if (vx < 0 || vy < 0 || vx >= w || vy >= h) continue;
                    int v = vy * w + vx;
                    if (depth.ContainsKey(v)) continue;
                    if (TerrainMovement.StepCost(map, ux, uy, vx, vy) == TerrainMovement.Impassable) continue;
                    if (world.Walls != null && WallMap.IsBarrier(world.Walls.At(vx, vy)) && world.Walls.Hp(vx, vy) > 0) continue;
                    depth[v] = d + 1;
                    queue.Enqueue(v);
                }
            }
            return new List<int>(depth.Keys);
        }

        // ---- After a battle ----

        /// <summary>Called by an assault or a sally when it is over: losses, then who holds what, then whether the siege goes on.</summary>
        internal void AfterBattle(World world, Battle b, Side enemySide)
        {
            // The besiegers' groups keep their losses (matched by name; the fallen and fled are gone).
            var left = new Dictionary<string, int>();
            foreach (var g in b.Groups)
                if (g.Side == enemySide) left[g.Name] = g.Gone ? 0 : g.Strength;
            for (int i = Force.Count - 1; i >= 0; i--)
            {
                var f = Force[i];
                if (!left.TryGetValue(f.Name, out int men)) continue;   // stayed in camp
                if (men <= 0) { Force.RemoveAt(i); continue; }
                Force[i] = new GroupSpec(f.Name, f.Kind, men, Math.Max(20, f.Morale - 5), f.Experience + 2, 0, f.HasEngine ? f.Engine : (SiegeEngine?)null);
            }
            bool enemyWon = b.Outcome == (enemySide == Side.Attackers ? BattleOutcome.AttackersWon : BattleOutcome.DefendersWon);
            if (b.Kind == BattleKind.Sally && !enemyWon) { End(world, $"You took {EnemyName}'s camp: the siege is broken."); return; }
            if (b.Kind == BattleKind.Siege && enemyWon) { Sacked = true; End(world, $"{EnemyName} took the town, sacked it and left."); return; }
            if (Men * 100 < StartMen * BreakPercent) { End(world, $"{EnemyName} has lost too many men and lifts the siege."); return; }
            b.RedrawControl(world.Control, enemySide);
            News = b.Kind == BattleKind.Sally
                ? $"The sally was thrown back. {EnemyName} holds {world.Control.EnemyCount:N0} tiles with {Men} men."
                : $"The assault was beaten off. {EnemyName} holds {world.Control.EnemyCount:N0} tiles with {Men} men.";
            Touch();
        }

        private void End(World world, string why)
        {
            Ended = why;
            News = why;
            world.Control.Clear();
            world.Siege = null;
            world.LastSiegeEnded = why;
            Touch();
        }
    }

    /// <summary>An enemy army lays siege to the town now (D45). For trying sieges; enemy realms will do it with campaigns.</summary>
    public sealed class StartSiegeCommand : ICommand
    {
        public string Enemy { get; }
        public StartSiegeCommand(string enemy = null) { Enemy = enemy; }

        public CommandResult Validate(World world) => Siege.CanStart(world);

        public void Apply(World world)
        {
            string name = Enemy;
            if (string.IsNullOrEmpty(name) && world.Politics != null)
            {
                // The nearest settlement outside your realm.
                var p = world.Politics;
                var home = p.PlayerHome;
                Geography.MapSettlement best = null;
                int bestD = int.MaxValue;
                foreach (var s in p.Settlements)
                {
                    if (p.InPlayerRealm(s)) continue;
                    int d = Geography.WorldPolitics.Distance2(s, home.Cell.X, home.Cell.Y);
                    if (d < bestD) { bestD = d; best = s; }
                }
                name = best != null ? "The army of " + best.Name : null;
            }
            Siege.Start(world, name ?? "An enemy army");
        }
    }

    /// <summary>Your army sallies out against the besiegers' camp (D45). Take the camp and the siege is broken.</summary>
    public sealed class SallyCommand : ICommand
    {
        public CommandResult Validate(World world)
        {
            if (world.Siege == null) return CommandResult.Reject("Nobody is besieging the town");
            if (world.Battle != null) return CommandResult.Reject("A battle is being fought");
            if (world.Army == null) return CommandResult.Reject("No army");
            foreach (var f in world.Army.Formations) if (f.AtHome && f.Strength > 0 && !f.Type.IsBaggage) return CommandResult.Ok;
            return CommandResult.Reject("Raise some troops first");
        }

        public void Apply(World world) => world.Battle = Battle.CreateSally(world, world.Siege);
    }
}
