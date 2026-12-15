using System;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Military;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim.Combat
{
    public sealed partial class Battle
    {
        /// <summary>
        /// One step of the battle (about two seconds of fighting). In order: the AI gives its orders; every
        /// group shoots or fights (damage is gathered first and dealt together, so no one strikes first);
        /// losses, morale and routs; then groups that didn't fight move, batter gates and climb walls; last,
        /// whether one side has won.
        /// </summary>
        public void StepOnce()
        {
            if (Finished) return;
            if (Step % 8 == 0) RunAi();
            foreach (var g in _groups) { g.Fought = g.Shot = g.Bashing = false; g.Incoming = 0; }

            foreach (var g in _groups) if (!g.Gone && !g.Routed) Attack(g);
            Hazards();
            foreach (var g in _groups) TakeLosses(g);
            foreach (var g in _groups) if (!g.Gone) Move(g);
            Step++;
            Revision++;
            CheckEnd();
        }

        /// <summary>Runs steps until the battle ends or the limit passes. For auto-resolve and tests.</summary>
        public void RunToEnd(int maxSteps = StepLimit + 10)
        {
            for (int i = 0; i < maxSteps && !Finished; i++) StepOnce();
        }

        // ---- Fighting ----

        private void Attack(BattleGroup g)
        {
            var t = g.Type;
            // Melee with an adjacent enemy it can reach (not up a wall it isn't climbing).
            BattleGroup foe = null;
            for (int d = 0; d < 4; d++)
            {
                var e = GroupAt(g.Tile.X + DX[d], g.Tile.Y + DY[d]);
                if (e == null || e.Side == g.Side || e.Gone || !CanMelee(g, e)) continue;
                if (foe == null || e.Strength < foe.Strength) foe = e;
            }
            if (foe != null && g.Order != OrderKind.Retreat)
            {
                foe.Incoming += MeleeHundredths(g, foe);
                g.Fought = true;
                return;
            }
            // Engines.
            if (g.HasEngine && g.Strength >= MinCrew)
            {
                if (g.Reload > 0) g.Reload--;
                if (g.Reload > 0 && (g.Engine == SiegeEngine.StoneThrower || g.Engine == SiegeEngine.Ballista)) return;   // winding the arms
                if (g.Engine == SiegeEngine.StoneThrower && g.Order == OrderKind.Bombard && Dist2(g.Tile, g.Target) <= StoneThrowerRange * StoneThrowerRange)
                {
                    int i = Local(g.Target);
                    if (Intact(i)) DamageWall(i, StoneThrowerDamage);
                    else { var e = GroupAt(g.Target.X, g.Target.Y); if (e != null && e.Side != g.Side) e.Incoming += 60; }
                    g.Shot = true; g.ShotAt = g.Target; g.Reload = StoneThrowerReload;
                    return;
                }
                if (g.Engine == SiegeEngine.Ballista)
                {
                    var e = g.Order == OrderKind.Bombard ? GroupAt(g.Target.X, g.Target.Y) : null;
                    if (e == null || e.Side == g.Side || Dist2(g.Tile, e.Tile) > BallistaRange * BallistaRange) e = NearestEnemy(g, BallistaRange);
                    if (e != null) { e.Incoming += BallistaHundredths; g.Shot = true; g.ShotAt = e.Tile; g.Reload = BallistaReload; return; }
                }
            }
            // Bows, slings and javelins.
            int range = Range(g);
            if (t.Ranged > 0 && range > 0 && g.Order != OrderKind.Retreat)
            {
                var e = NearestEnemy(g, range);
                if (e != null)
                {
                    e.Incoming += MissileHundredths(g, e);
                    g.Shot = true; g.ShotAt = e.Tile;
                }
            }
            // Bolt-throwers on stone towers (D37 tower artillery).
            if (_towerArtillery && g.Side == Side.Defenders && _wall[Local(g.Tile)] == WallKind.StoneTower && Intact(Local(g.Tile)))
            {
                var e = NearestEnemy(g, TowerArtilleryRange);
                if (e != null) { e.Incoming += TowerArtilleryHundredths; g.Shot = true; g.ShotAt = e.Tile; }
            }
        }

        /// <summary>Boiling oil and stones from walls and gates, and stake pits in ditches.</summary>
        private void Hazards()
        {
            foreach (var g in _groups)
            {
                if (g.Gone || g.Side != Side.Attackers) continue;
                int i = Local(g.Tile);
                if (_lilia && _wall[i] == WallKind.Ditch) g.Incoming += LiliaHundredths;
                if (!_boilingOil) continue;
                // From the wall or gate beside or diagonally above them.
                for (int d = 0; d < 9; d++)
                {
                    int x = g.Tile.X + d % 3 - 1, y = g.Tile.Y + d / 3 - 1;
                    if (d == 4 || !InField(x, y) || !Intact(Local(x, y)) || WallMap.IsTower(_wall[Local(x, y)])) continue;
                    var e = GroupAt(x, y);
                    if (e != null && e.Side == Side.Defenders && e.Active && !IsRaised(g.Tile.X, g.Tile.Y)) { g.Incoming += BoilingOilHundredths; break; }
                }
            }
        }

        /// <summary>Whether <paramref name="a"/> can strike <paramref name="b"/>: men on a standing wall are reached only by men on the wall or climbing up to it, while they can strike down at anyone at its foot (at half power, unless climbing).</summary>
        private bool CanMelee(BattleGroup a, BattleGroup b)
        {
            bool ra = IsRaised(a.Tile.X, a.Tile.Y), rb = IsRaised(b.Tile.X, b.Tile.Y);
            if (ra == rb) return true;
            var low = ra ? b : a;
            var high = ra ? a : b;
            if (low.Climb > 0 && low.ClimbTile.Equals(high.Tile)) return true;
            // Attackers who got up on the wall can be fought from inside, below them.
            if (high.Side == Side.Attackers) return true;
            // Defenders on the wall strike down (spears, stones) at men at its foot, who can't strike back.
            return a == high;
        }

        private int Range(BattleGroup g)
        {
            int r = g.Kind switch
            {
                UnitKind.Slingers => 5,
                UnitKind.Archers => 7,
                UnitKind.LightCavalry => 3,
                UnitKind.HeavyInfantry => 2,
                _ => 0,
            };
            if (r > 0 && IsRaised(g.Tile.X, g.Tile.Y) && WallMap.IsTower(WallAt(g.Tile.X, g.Tile.Y))) r += TowerRangeBonus;
            return r;
        }

        private BattleGroup NearestEnemy(BattleGroup g, int range)
        {
            BattleGroup best = null;
            int bestD = range * range + 1;
            foreach (var e in _groups)
            {
                if (e.Side == g.Side || e.Gone) continue;
                int d = Dist2(g.Tile, e.Tile);
                if (d < bestD) { bestD = d; best = e; }
            }
            return best;
        }

        private static long Power(BattleGroup g, int stat) =>
            (long)g.Strength * stat * (100 + g.Experience / 2) / 100 * (50 + g.Morale / 2) / 100;

        private int MeleeHundredths(BattleGroup a, BattleGroup d)
        {
            long p = Power(a, a.Type.Melee) * 3;
            bool aCav = a.Type.Role == UnitRole.Cavalry, dCav = d.Type.Role == UnitRole.Cavalry;
            bool aSpear = a.Kind == UnitKind.Spearmen || a.Kind == UnitKind.Pikemen, dSpear = d.Kind == UnitKind.Spearmen || d.Kind == UnitKind.Pikemen;
            if (aCav && a.Moved) p *= 2;              // the charge
            if (aSpear && dCav) p *= 2;              // spears and pikes against horses
            if (aCav && dSpear) p /= 2;
            if (a.Climb > 0) p /= 2;                 // fighting off a ladder
            if (a.Side == Side.Defenders && IsRaised(a.Tile.X, a.Tile.Y) && !IsRaised(d.Tile.X, d.Tile.Y) && d.Climb == 0) p /= 2;   // stones and thrusts down from the parapet
            int def = d.Type.Defence + 1 + Cover(d, false);
            return (int)Math.Min(int.MaxValue / 4, p / def);
        }

        private int MissileHundredths(BattleGroup a, BattleGroup d)
        {
            long p = Power(a, a.Type.Ranged) * 2;
            int def = d.Type.Defence + 1 + Cover(d, true);
            return (int)Math.Min(int.MaxValue / 4, p / def);
        }

        private int Cover(BattleGroup g, bool missiles)
        {
            int c = 0;
            int i = Local(g.Tile);
            if (Intact(i)) c += WallMap.IsTower(_wall[i]) ? 3 : 2;
            if (missiles && g.HasEngine && (g.Engine == SiegeEngine.Mantlet || g.Engine == SiegeEngine.CoveredRam)) c += 3;
            if (missiles && g.Climb > 0) c -= 1;
            if (missiles && c == 0 && !IsOutside(g.Tile.X, g.Tile.Y) && BesideWall(g.Tile)) c += 1;   // shots over the wall land blind
            return Math.Max(0, c);
        }

        private bool BesideWall(TileCoord t)
        {
            for (int d = 0; d < 4; d++)
            {
                int x = t.X + DX[d], y = t.Y + DY[d];
                if (InField(x, y) && Intact(Local(x, y))) return true;
            }
            return false;
        }

        private void TakeLosses(BattleGroup g)
        {
            if (g.Gone) return;
            if (g.Incoming <= 0)
            {
                g.QuietSteps++;
                if (g.Routed)
                {
                    // Out of the fight for a while, they rally (and go back to guarding where they stand).
                    if (g.QuietSteps % 2 == 0) g.Morale++;
                    if (g.Morale >= RallyMorale && g.Strength * 100 >= g.StartStrength * RoutStrengthPercent && NoEnemyWithin(g, 5))
                    {
                        g.Routed = false;
                        SetOrder(g, g.Side == Side.Defenders ? OrderKind.Defend : OrderKind.Hold, g.Tile);
                    }
                }
                else if (g.QuietSteps % 5 == 0 && g.Morale < g.StartMorale) g.Morale++;
                return;
            }
            g.QuietSteps = 0;
            int total = g.Incoming + g.Carry;
            int killed = Math.Min(g.Strength, total / 100);
            g.Carry = total - killed * 100;
            g.Strength -= killed;
            CreditKills(g, killed);
            if (killed > 0)
            {
                int shock = Math.Max(1, killed * 100 / Math.Max(1, g.StartStrength));
                if (g.Side == Side.Defenders && IsRaised(g.Tile.X, g.Tile.Y)) shock = (shock + 1) / 2;   // steadier behind a parapet
                g.Morale -= shock;
            }
            int around = 0;
            for (int d = 0; d < 4; d++) { var e = GroupAt(g.Tile.X + DX[d], g.Tile.Y + DY[d]); if (e != null && e.Side != g.Side && !e.Gone) around++; }
            if (around >= 2) g.Morale -= 2;   // surrounded
            if (g.Morale < 0) g.Morale = 0;
            if (g.Strength <= 0) { Remove(g); return; }
            if (!g.Routed && (g.Morale < RoutMorale || g.Strength * 100 < g.StartStrength * RoutStrengthPercent))
            {
                g.Routed = true;
                SetOrder(g, OrderKind.Retreat, g.Side == Side.Attackers ? AttackerEntry : Heart);
            }
        }

        private int LostPercent(Side side)
        {
            long start = 0, now = 0;
            foreach (var g in _groups)
                if (g.Side == side) { start += g.StartStrength; if (!g.Gone) now += g.Strength; }
            return start == 0 ? 0 : (int)((start - now) * 100 / start);
        }

        private bool NoEnemyWithin(BattleGroup g, int range)
        {
            foreach (var e in _groups) if (e.Side != g.Side && e.Active && Dist2(g.Tile, e.Tile) <= range * range) return false;
            return true;
        }

        private void CreditKills(BattleGroup victim, int killed)
        {
            // Kills go to the enemies who fought or shot this step (to the first, for the record).
            if (killed <= 0) return;
            foreach (var e in _groups)
                if (e.Side != victim.Side && (e.Fought || e.Shot) && (e.ShotAt.Equals(victim.Tile) || Dist2(e.Tile, victim.Tile) <= 1)) { e.Kills += killed; return; }
        }

        private void Remove(BattleGroup g)
        {
            g.Gone = true;
            int i = Local(g.Tile);
            if (_occupant[i] == g.Id) _occupant[i] = 0;
        }

        private void DamageWall(int i, int amount)
        {
            if (!Intact(i)) return;
            _wallHp[i] = Math.Max(0, _wallHp[i] - amount);
            if (_wallHp[i] == 0)
            {
                _wallVersion++;   // a gate battered in or a breach: the ways round change
                // Anyone standing on a fallen wall is now on rubble.
            }
        }

        // ---- Moving ----

        private void Move(BattleGroup g)
        {
            g.Moved = false;
            if (g.Fought || (g.Shot && g.Order != OrderKind.Retreat)) { g.MovePoints = 0; return; }
            if (g.Order == OrderKind.Hold) { g.Climb = 0; return; }
            if (g.Order == OrderKind.Defend && Step % 8 != 0) Guard(g);   // keep the chase on a moving enemy
            if (g.Order == OrderKind.Bombard)
            {
                int r = g.Engine == SiegeEngine.StoneThrower ? StoneThrowerRange : BallistaRange;
                if (Dist2(g.Tile, g.Target) <= r * r) return;
            }
            int here = Local(g.Tile), target = Local(g.Target);
            if (here == target)
            {
                if (g.Order == OrderKind.Retreat && g.Side == Side.Attackers && (g.Routed || OnEdge(g.Tile))) Remove(g);   // fled the field
                return;
            }
            int ab = Abilities(g);
            // Close targets (chasing an enemy) use a small search; far ones, or near ones it can't reach, the full field.
            int[] field = null;
            if (Dist2(g.Tile, g.Target) <= NearRange * NearRange)
            {
                field = Field(target, g.Side, ab, near: true);
                if (field[here] >= Inf) field = null;
            }
            field ??= Field(target, g.Side, ab);
            if (field[here] >= Inf) return;   // no way there

            // Ram ordered at a wall: batter it when next to it.
            if ((g.Order == OrderKind.Advance || g.Order == OrderKind.Defend) && (ab & AbRam) != 0 && Intact(target) && !WallMap.IsGate(_wall[target]) && IsNeighbour(here, target))
            {
                DamageWall(target, RamWallDamage);
                g.Bashing = true;
                return;
            }

            // The best free neighbour on the way: the step cost plus the distance left from there.
            int next = -1, nextV = Inf, climbAt = -1;
            int hx = here % _w, hy = here / _w;
            for (int d = 0; d < 4; d++)
            {
                int nx = hx + DX[d], ny = hy + DY[d];
                if (nx < 0 || ny < 0 || nx >= _w || ny >= _h) continue;
                int j = ny * _w + nx;
                if (field[j] >= Inf) continue;
                int c = Cost(here, j, g.Side, ab);
                if (c >= Inf && j == target) c = 8;
                if (c >= Inf) continue;
                int v = c + field[j];
                if (v > field[here] || v >= nextV) continue;
                int occ = _occupant[j];
                if (occ != 0)
                {
                    // An enemy holding the wall it is climbing to: set the ladders against it and fight up.
                    var o = Find(occ);
                    if (o != null && o.Side != g.Side && g.Side == Side.Attackers && (ab & (AbLadders | AbTower)) != 0 && Intact(j)
                        && (_wall[j] == WallKind.Palisade || _wall[j] == WallKind.StoneWall))
                        climbAt = j;
                    continue;   // an enemy is the attack phase's business; a friend in the way means wait or go round
                }
                next = j; nextV = v;
            }
            if (next < 0 && climbAt < 0)
            {
                // Blocked by friends: step aside to a free tile no further from the goal (not back where it came from), so columns flow round each other.
                int sideD = field[here] + 24;
                for (int d = 0; d < 4; d++)
                {
                    int nx = hx + DX[d], ny = hy + DY[d];
                    if (nx < 0 || ny < 0 || nx >= _w || ny >= _h) continue;
                    int j = ny * _w + nx;
                    if (_occupant[j] != 0 || j == g.PrevTile || field[j] > sideD || Cost(here, j, g.Side, ab) >= Inf || Intact(j) && g.Side == Side.Attackers) continue;
                    if (next < 0 || field[j] < field[next]) next = j;
                }
            }
            if (next < 0)
            {
                if (climbAt >= 0)
                {
                    var ct = World(climbAt);
                    if (!g.ClimbTile.Equals(ct)) { g.ClimbTile = ct; g.Climb = 0; }
                    g.Climb = Math.Max(g.Climb, 1);
                }
                return;
            }

            // Things a group stops at the foot of: a building, a tower, a ditch it can't drag an engine over.
            if (_building[next]) return;
            if (_wall[next] == WallKind.Ditch && (ab & AbHeavy) != 0) return;
            // Obstacles for attackers: a closed gate to batter, a wall to climb.
            if (g.Side == Side.Attackers && Intact(next))
            {
                var k = _wall[next];
                if (WallMap.IsGate(k))
                {
                    int dmg;
                    if ((ab & AbRam) != 0) dmg = RamDamage;
                    else dmg = Math.Max(1, g.Strength * g.Type.Melee / (k == WallKind.StoneGate ? 64 : 16));
                    DamageWall(next, dmg);
                    g.Bashing = true;
                    return;
                }
                if (k == WallKind.Palisade || k == WallKind.StoneWall)
                {
                    if ((ab & (AbLadders | AbTower)) == 0) return;
                    var nt = World(next);
                    if (!g.ClimbTile.Equals(nt)) { g.ClimbTile = nt; g.Climb = 0; }
                    g.Climb += (ab & AbTower) != 0 ? 2 : 1;
                    if (g.Climb < ClimbSteps) return;
                    g.Climb = 0;
                    Place(g, next);
                    g.Moved = true;
                    return;
                }
                if (WallMap.IsTower(k)) return;
            }
            else if (g.Side == Side.Defenders && Intact(next) && (ab & AbHeavy) != 0) return;

            int cost = MoveCost(here, next, g.Side);
            g.MovePoints = Math.Min(48, g.MovePoints + StepPoints(g));
            if (g.MovePoints < cost) return;
            g.MovePoints -= cost;
            g.Climb = 0;
            Place(g, next);
            g.Moved = true;
        }

        /// <summary>The time a step takes once a gate is open or a wall is climbed: terrain, roads, ditch and rubble.</summary>
        private int MoveCost(int a, int b, Side side)
        {
            var ta = World(a);
            var tb = World(b);
            int c = Terrain.TerrainMovement.StepCost(_map, ta.X, ta.Y, tb.X, tb.Y);
            if (c == Terrain.TerrainMovement.Impassable) c = 8;
            if (Site.Roads != null && Site.Roads.Has(tb.X, tb.Y)) c = Math.Max(4, c - 2);
            var k = _wall[b];
            if (k == WallKind.Ditch) c += 24;
            else if (WallMap.IsBarrier(k)) c += _wallHp[b] <= 0 ? 16 : k == WallKind.Rampart && side == Side.Attackers ? 32 : 6;
            return c;
        }

        private void Place(BattleGroup g, int to)
        {
            int from = Local(g.Tile);
            g.PrevTile = from;
            if (_occupant[from] == g.Id) _occupant[from] = 0;
            _occupant[to] = g.Id;
            g.Tile = World(to);
        }

        private bool IsNeighbour(int a, int b)
        {
            int ax = a % _w, ay = a / _w, bx = b % _w, by = b / _w;
            return Math.Abs(ax - bx) + Math.Abs(ay - by) == 1;
        }

        private bool OnEdge(TileCoord t) => t.X == _ox || t.Y == _oy || t.X == _ox + _w - 1 || t.Y == _oy + _h - 1;

        // ---- The end ----

        private void CheckEnd()
        {
            if (ActiveCount(Side.Attackers) == 0) { Finish(BattleOutcome.DefendersWon, "The attackers were beaten off."); return; }
            if (ActiveCount(Side.Defenders) == 0) { Finish(BattleOutcome.AttackersWon, "The defenders broke."); return; }
            if ((Kind == BattleKind.Raid || Kind == BattleKind.Siege) && LostPercent(Side.Attackers) >= RaidGiveUpPercent) { Finish(BattleOutcome.DefendersWon, Kind == BattleKind.Siege ? "The assault faltered; the besiegers fell back to their lines." : "The raiders lost heart and withdrew."); return; }
            bool held = false;
            foreach (var g in _groups)
                if (g.Side == Side.Attackers && g.Active && Dist2(g.Tile, Heart) <= 2) { held = true; break; }
            if (held)
                foreach (var g in _groups)
                    if (g.Side == Side.Defenders && g.Active && Dist2(g.Tile, Heart) <= HeartGuardRange * HeartGuardRange) { held = false; break; }
            _heartHeld = held ? _heartHeld + 1 : 0;
            if (_heartHeld >= HoldHeartSteps) { Finish(BattleOutcome.AttackersWon, "The attackers took the heart of the town."); return; }
            if (Step >= StepLimit) Finish(BattleOutcome.DefendersWon, "The attackers ran out of time and supplies and withdrew.");
        }
    }
}
