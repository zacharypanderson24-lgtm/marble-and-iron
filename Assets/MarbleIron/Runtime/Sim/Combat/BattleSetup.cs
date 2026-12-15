using System;
using System.Collections.Generic;
using MarbleIron.Core;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Geography;
using MarbleIron.Sim.Military;
using MarbleIron.Sim.Tech;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim.Combat
{
    /// <summary>Which edge of the field attackers come in from.</summary>
    public enum Edge : byte { North = 0, East = 1, South = 2, West = 3 }

    public sealed partial class Battle
    {
        public const int RaiderMorale = 55, RaiderExperience = 10, CitizenMorale = 40, GarrisonMorale = 60;
        /// <summary>Armed citizens: one in this many people takes up arms when the town is raided.</summary>
        public const int CitizensShare = 10, CitizenGroup = 60;
        /// <summary>Share of the gold and food raiders carry off when they win, in hundredths.</summary>
        public const int LootPercent = 25;

        // ---- The two kinds of battle ----

        /// <summary>
        /// Raiders attack the settlement (D37). The player commands the defenders: their army's formations and the
        /// armed citizens; the raiders are sized to the town and come with ladders and a ram when it has walls
        /// and gates. Real consequences: losses, damaged walls, and gold and food carried off if the town falls.
        /// </summary>
        /// <param name="enemy">Who the raiders are (a rival realm, D51), or null for nameless raiders.</param>
        /// <param name="men">How many come; 0 sizes the band to the town.</param>
        public static Battle CreateRaid(World world, string enemy = null, int men = 0)
        {
            var heart = FindHeart(world);
            var b = new Battle(world, BattleKind.Raid, Side.Defenders, heart) { TargetName = enemy ?? "" };
            int people = world.Army?.People ?? 0;
            var rng = new Pcg32(StableHash.Combine(world.Seed, (ulong)world.Date.Day), RandomStreams.Combat);
            b.ChooseEntry(Edge.North, rng);
            b.Deploy(Side.Attackers, RaidForce(world, people, b, men), b.AttackerEntry);
            b.DeployDefenders(HomeDefenders(world));
            return b;
        }

        /// <summary>The town's formations at home and its armed citizens (one in ten people).</summary>
        private static List<GroupSpec> HomeDefenders(World world)
        {
            int people = world.Army?.People ?? 0;
            var defenders = new List<GroupSpec>();
            if (world.Army != null)
                foreach (var f in world.Army.Formations)
                    if (f.Strength > 0 && f.AtHome && !f.Type.IsBaggage) defenders.Add(new GroupSpec(f.Name, f.Kind, f.Strength, f.Morale, Led(world, f), f.Id));
            int citizens = Math.Max(10, people / CitizensShare), n = 1;
            while (citizens > 0)
            {
                int s = Math.Min(CitizenGroup, citizens);
                defenders.Add(new GroupSpec($"Armed citizens {n++}", UnitKind.Militia, s, CitizenMorale, 0));
                citizens -= s;
            }
            return defenders;
        }

        /// <summary>
        /// The player's army assaults a garrison holding the settlement's own layout, coming in from the chosen
        /// edge with its siege train (D37). A siege exercise until other towns have street maps: it teaches what
        /// works against which walls, and gives experience, but nobody dies for real and the walls are not hurt.
        /// </summary>
        public static Battle CreateAssault(World world, Edge edge)
        {
            var heart = FindHeart(world);
            var b = new Battle(world, BattleKind.Assault, Side.Attackers, heart);
            b.ChooseEntry(edge, null);
            b.Deploy(Side.Attackers, AssaultForce(world), b.AttackerEntry);
            b.DeployDefenders(GarrisonForce(world));
            return b;
        }

        /// <summary>
        /// An expedition reaches another settlement (D39): the battle is fought on a street plan made up for it
        /// (<see cref="SettlementSite"/>), the attackers come in from the side facing home, and taking the forum wins.
        /// Baggage stays in camp; the siege train the expedition brought goes to the groups that can work it.
        /// </summary>
        public static Battle CreateExpedition(World home, Expedition expedition, MapSettlement target)
        {
            var site = SettlementSite.Build(home, target);
            var heart = FindHeart(site);
            var b = new Battle(home, BattleKind.Expedition, Side.Attackers, heart, site) { Expedition = expedition, TargetName = target.Name };
            var homeCell = home.Politics.PlayerHome.Cell;
            int dx = homeCell.X - target.Cell.X, dy = homeCell.Y - target.Cell.Y;
            var edge = Math.Abs(dx) > Math.Abs(dy) ? (dx > 0 ? Edge.East : Edge.West) : (dy > 0 ? Edge.North : Edge.South);
            b.ChooseEntry(edge, null);
            var list = new List<GroupSpec>();
            foreach (int id in expedition.FormationIds)
            {
                var f = home.Army.Find(id);
                if (f == null || f.Strength == 0 || f.Type.IsBaggage) continue;
                list.Add(new GroupSpec(f.Name, f.Kind, f.Strength, f.Morale, f.Experience, f.Id));
            }
            var engines = new List<SiegeEngine>();
            if (expedition.Engines != null)
                for (int e = 0; e < expedition.Engines.Length; e++)
                    for (int n = 0; n < expedition.Engines[e]; n++) engines.Add((SiegeEngine)e);
            b.Deploy(Side.Attackers, GiveEngines(list, engines), b.AttackerEntry);
            b.DeployDefenders(SettlementSite.Defenders(target));
            return b;
        }

        /// <summary>The expedition this battle belongs to, if any.</summary>
        public Expedition Expedition { get; private set; }
        /// <summary>The settlement fought over on an expedition; empty for battles at home.</summary>
        public string TargetName { get; private set; } = "";

        /// <summary>The town's heart, which attackers must take: the headquarters, else a civic building, else the middle of the homes, else the founding site.</summary>
        public static TileCoord FindHeart(World world)
        {
            Building best = null;
            long sx = 0, sy = 0; int homes = 0;
            if (world.Buildings != null)
                foreach (var b in world.Buildings.All)
                {
                    if (b.Type.Id == Army.HeadquartersId) { best = b; break; }
                    if (b.Type.Category == "civic" && best == null) best = b;
                    if (b.Type.IsHousing) { sx += b.Origin.X; sy += b.Origin.Y; homes++; }
                }
            TileCoord c = best != null ? new TileCoord(best.Origin.X + best.Footprint / 2, best.Origin.Y + best.Footprint / 2)
                : homes > 0 ? new TileCoord((int)(sx / homes), (int)(sy / homes))
                : world.Terrain.StartSite;
            // The nearest open tile to it (a building's own tiles can't be stood on).
            var map = world.Terrain;
            for (int r = 0; r < 40; r++)
                for (int y = c.Y - r; y <= c.Y + r; y++)
                    for (int x = c.X - r; x <= c.X + r; x++)
                    {
                        if (Math.Max(Math.Abs(x - c.X), Math.Abs(y - c.Y)) != r) continue;
                        if (!TerrainMovement.IsPassable(map, x, y)) continue;
                        if (world.Buildings != null && world.Buildings.At(x, y) != null) continue;
                        if (world.Walls != null && world.Walls.Has(x, y)) continue;
                        return new TileCoord(x, y);
                    }
            return c;
        }

        // ---- Forces ----

        private static List<GroupSpec> RaidForce(World world, int people, Battle b, int menWanted = 0)
        {
            int men = menWanted > 0 ? menWanted : Math.Min(1200, 30 + people / 6);   // PROVISIONAL: a band sized to the prize
            var pattern = new List<UnitKind> { UnitKind.Militia, UnitKind.Slingers };
            if (people > 400) { pattern.Add(UnitKind.Spearmen); pattern.Add(UnitKind.Archers); }
            if (people > 800) pattern.Add(UnitKind.LightCavalry);
            if (people > 1200) pattern.Add(UnitKind.HeavyInfantry);
            var list = new List<GroupSpec>();
            int i = 0, ofKind = 0;
            while (men > 0)
            {
                var kind = pattern[i % pattern.Count];
                int size = Math.Min(men, UnitTypes.Get(kind).Size);
                if (size < 10 && list.Count > 0) break;
                list.Add(new GroupSpec($"Raiders {++ofKind}", kind, size, RaiderMorale, RaiderExperience));
                men -= size;
                i++;
            }
            // Kit for the town's defences.
            bool walls = false, gates = false, stoneOrPalisade = false;
            for (int y = 0; y < b._h; y++)
                for (int x = 0; x < b._w; x++)
                {
                    var k = b._wall[y * b._w + x];
                    if (WallMap.IsBarrier(k)) walls = true;
                    if (WallMap.IsGate(k)) gates = true;
                    if (k == WallKind.Palisade || k == WallKind.StoneWall) stoneOrPalisade = true;
                }
            var engines = new List<SiegeEngine>();
            if (gates) engines.Add(people > 1500 ? SiegeEngine.CoveredRam : SiegeEngine.Ram);
            if (stoneOrPalisade) { engines.Add(SiegeEngine.Ladders); engines.Add(SiegeEngine.Ladders); }
            if (stoneOrPalisade && people > 2000) engines.Add(SiegeEngine.SiegeTower);
            if (walls && people > 2500) engines.Add(SiegeEngine.StoneThrower);
            return GiveEngines(list, engines);
        }

        /// <summary>A formation's experience in battle: its own, plus what its general brings (D42).</summary>
        private static int Led(World world, Military.Formation f) =>
            System.Math.Min(100, f.Experience + (world.Court?.GeneralBattleExperience(f.Id) ?? 0));

        private static List<GroupSpec> AssaultForce(World world)
        {
            var list = new List<GroupSpec>();
            if (world.Army == null) return list;
            foreach (var f in world.Army.Formations)
                if (f.Strength > 0 && f.AtHome && !f.Type.IsBaggage) list.Add(new GroupSpec(f.Name, f.Kind, f.Strength, f.Morale, Led(world, f), f.Id));
            var engines = new List<SiegeEngine>();
            foreach (var e in SiegeEngines.All)
                for (int n = 0; n < world.Army.SiegeTrain(e.Engine); n++) engines.Add(e.Engine);
            return GiveEngines(list, engines);
        }

        /// <summary>A garrison like the town would have: one in six people, armed with what the town knows.</summary>
        private static List<GroupSpec> GarrisonForce(World world)
        {
            int people = world.Army?.People ?? 0;
            int men = Math.Max(40, people / 6);
            var r = world.Research;
            bool Knows(TechId t) => r != null && r.Knows(t);
            var pattern = new List<UnitKind> { Knows(TechId.BronzeArmour) ? UnitKind.Spearmen : UnitKind.Militia, Knows(TechId.Archery) ? UnitKind.Archers : UnitKind.Slingers };
            if (Knows(TechId.IronWeapons)) pattern.Add(UnitKind.HeavyInfantry);
            var list = new List<GroupSpec>();
            int i = 0;
            while (men >= 10)
            {
                var kind = pattern[i % pattern.Count];
                int size = Math.Min(men, UnitTypes.Get(kind).Size);
                list.Add(new GroupSpec($"Garrison {i + 1}", kind, size, GarrisonMorale, 20));
                men -= size;
                i++;
            }
            return list;
        }

        /// <summary>One engine a group: rams to the heaviest foot, towers and ladders to foot, artillery to engineers first.</summary>
        private static List<GroupSpec> GiveEngines(List<GroupSpec> groups, List<SiegeEngine> engines)
        {
            var given = new bool[groups.Count];
            var result = new List<GroupSpec>(groups);
            int Pick(Func<UnitKind, int> score)
            {
                int best = -1, bestS = 0;
                for (int i = 0; i < groups.Count; i++)
                {
                    if (given[i]) continue;
                    int s = score(groups[i].Kind);
                    if (s > bestS) { bestS = s; best = i; }
                }
                return best;
            }
            foreach (var e in engines)
            {
                int i = e switch
                {
                    SiegeEngine.Ram or SiegeEngine.CoveredRam => Pick(k => k == UnitKind.HeavyInfantry ? 5 : k == UnitKind.Spearmen ? 4 : k == UnitKind.Militia ? 3 : k == UnitKind.Pikemen ? 2 : k == UnitKind.Engineers ? 1 : 0),
                    SiegeEngine.Ballista or SiegeEngine.StoneThrower => Pick(k => k == UnitKind.Engineers ? 5 : k == UnitKind.Militia ? 2 : UnitTypes.Get(k).Role == UnitRole.Cavalry ? 0 : 1),
                    SiegeEngine.Mantlet => Pick(k => k == UnitKind.Archers ? 4 : k == UnitKind.Slingers ? 3 : UnitTypes.Get(k).Role == UnitRole.Cavalry ? 0 : 1),
                    _ => Pick(k => k == UnitKind.HeavyInfantry ? 5 : k == UnitKind.Militia ? 4 : k == UnitKind.Spearmen ? 3 : k == UnitKind.Pikemen ? 1 : 0),
                };
                if (i < 0) continue;   // more engines than groups to carry them: the rest stay in camp
                given[i] = true;
                var g = groups[i];
                result[i] = new GroupSpec(g.Name, g.Kind, g.Strength, g.Morale, g.Experience, g.FormationId, e);
            }
            return result;
        }

        // ---- Deployment ----

        /// <summary>Picks the attackers' way in: a tile on the field's edge from which the heart can be reached with ladders.</summary>
        private void ChooseEntry(Edge preferred, Pcg32 rng)
        {
            var field = Field(Local(Heart), Side.Attackers, AbLadders);
            var byEdge = new List<int>[4];
            for (int e = 0; e < 4; e++) byEdge[e] = new List<int>();
            for (int lx = 0; lx < _w; lx++)
            {
                AddIfReachable(byEdge[(int)Edge.South], lx, 0, field);
                AddIfReachable(byEdge[(int)Edge.North], lx, _h - 1, field);
            }
            for (int ly = 0; ly < _h; ly++)
            {
                AddIfReachable(byEdge[(int)Edge.West], 0, ly, field);
                AddIfReachable(byEdge[(int)Edge.East], _w - 1, ly, field);
            }
            int edge = (int)preferred;
            if (rng != null)
            {
                var open = new List<int>();
                for (int e = 0; e < 4; e++) if (byEdge[e].Count > 0) open.Add(e);
                if (open.Count > 0) edge = open[rng.NextInt(open.Count)];
            }
            if (byEdge[edge].Count == 0)
                for (int e = 0; e < 4; e++) if (byEdge[(edge + e) % 4].Count > 0) { edge = (edge + e) % 4; break; }
            var list = byEdge[edge];
            if (list.Count == 0) { AttackerEntry = new TileCoord(_ox, _oy); return; }
            // The tile with the shortest way in on that edge (a road or pass, usually); a raid picks one near it.
            int best = list[0];
            foreach (int i in list) if (field[i] < field[best]) best = i;
            if (rng != null)
            {
                var near = new List<int>();
                foreach (int i in list) if (field[i] <= field[best] + 400) near.Add(i);
                best = near[rng.NextInt(near.Count)];
            }
            AttackerEntry = World(best);
        }

        private void AddIfReachable(List<int> list, int lx, int ly, int[] field)
        {
            int i = ly * _w + lx;
            if (field[i] < Inf && !_building[i] && !WallMap.IsBarrier(_wall[i])) list.Add(i);
        }

        private void Deploy(Side side, List<GroupSpec> specs, TileCoord near)
        {
            foreach (var s in specs)
            {
                var g = Add(side, s, near);
                if (g != null) g.Post = g.Tile;
            }
        }

        /// <summary>
        /// Defenders take posts: archers and slingers on towers and the walls by the gates, the other foot just
        /// inside each gate, and the rest round the heart. Without walls, everyone stands round the heart.
        /// </summary>
        private void DeployDefenders(List<GroupSpec> specs)
        {
            var heartField = Field(Local(Heart), Side.Defenders, 0);
            var gates = new List<int>();
            var towers = new List<int>();
            var walls = new List<int>();
            for (int i = 0; i < _w * _h; i++)
            {
                if (!Intact(i) || heartField[i] >= Inf) continue;
                var k = _wall[i];
                if (WallMap.IsGate(k)) gates.Add(i);
                else if (WallMap.IsTower(k)) towers.Add(i);
                else if (k == WallKind.Palisade || k == WallKind.StoneWall || k == WallKind.Rampart) walls.Add(i);
            }
            // Walls nearest a gate first; then nearest the attackers' way in.
            int entry = Local(AttackerEntry);
            int GateDist(int i)
            {
                int best = int.MaxValue;
                foreach (int g in gates) best = Math.Min(best, Manhattan(i, g));
                return best == int.MaxValue ? Manhattan(i, entry) : best * 4 + Manhattan(i, entry) / 8;
            }
            walls.Sort((a, b) => { int c = GateDist(a).CompareTo(GateDist(b)); return c != 0 ? c : a.CompareTo(b); });
            towers.Sort((a, b) => { int c = Manhattan(a, entry).CompareTo(Manhattan(b, entry)); return c != 0 ? c : a.CompareTo(b); });
            var insideGates = new List<int>();
            foreach (int gt in gates)
            {
                int gx = gt % _w, gy = gt / _w, best = -1;
                for (int d = 0; d < 4; d++)
                {
                    int nx = gx + DX[d], ny = gy + DY[d];
                    if (nx < 0 || ny < 0 || nx >= _w || ny >= _h) continue;
                    int j = ny * _w + nx;
                    if (_building[j] || WallMap.IsBarrier(_wall[j]) || heartField[j] >= Inf) continue;
                    if (best < 0 || heartField[j] < heartField[best]) best = j;
                }
                if (best >= 0) insideGates.Add(best);
            }

            int towerI = 0, wallI = 0, gateI = 0;
            foreach (var s in specs)
            {
                bool shooter = UnitTypes.Get(s.Kind).Ranged >= 2;
                int post;
                if (shooter && towerI < towers.Count) post = towers[towerI++];
                else if (shooter && wallI < walls.Count) post = walls[wallI++];
                else if (!shooter && gateI < insideGates.Count) post = insideGates[gateI++];
                else post = Local(Heart);
                var g = Add(Side.Defenders, s, World(post));
                if (g != null) SetOrder(g, OrderKind.Defend, g.Tile);
            }
        }

        /// <summary>For an attacker outside a gate (standing or broken), the tile just inside it (where the reserve gathers); otherwise <paramref name="fallback"/>.</summary>
        private TileCoord BehindGate(TileCoord outside, TileCoord fallback)
        {
            for (int d = 0; d < 4; d++)
            {
                int gx = outside.X + DX[d], gy = outside.Y + DY[d];
                if (!InField(gx, gy) || !WallMap.IsGate(_wall[Local(gx, gy)])) continue;   // standing or broken
                int ix = gx + DX[d], iy = gy + DY[d];   // straight through
                if (InField(ix, iy) && !IsOutside(ix, iy) && !_building[Local(ix, iy)] && !WallMap.IsBarrier(_wall[Local(ix, iy)])) return new TileCoord(ix, iy);
            }
            return fallback;
        }

        private int Manhattan(int a, int b) => Math.Abs(a % _w - b % _w) + Math.Abs(a / _w - b / _w);

        // ---- The AI side ----

        /// <summary>Orders for the side the player doesn't command, and the guarding of every group told to defend, every few steps.</summary>
        private void RunAi()
        {
            var ai = PlayerSide == Side.Attackers ? Side.Defenders : Side.Attackers;
            foreach (var g in _groups)
            {
                if (!g.Active) continue;
                if (g.Side == ai && ai == Side.Attackers) AttackerAi(g);
                else if (g.Order == OrderKind.Defend) Guard(g);
            }
        }

        private void AttackerAi(BattleGroup g)
        {
            if (g.HasEngine && g.Engine == SiegeEngine.StoneThrower && g.Strength >= MinCrew)
            {
                // Batter the nearest standing wall, gate or tower.
                int best = -1, bestD = int.MaxValue;
                for (int i = 0; i < _w * _h; i++)
                {
                    if (!Intact(i) || _wall[i] == WallKind.Rampart) continue;
                    int d = Dist2(g.Tile, World(i));
                    if (d < bestD) { bestD = d; best = i; }
                }
                if (best >= 0) { if (g.Order != OrderKind.Bombard || !g.Target.Equals(World(best))) SetOrder(g, OrderKind.Bombard, World(best)); return; }
            }
            if (g.Order != OrderKind.Advance || !g.Target.Equals(Heart)) SetOrder(g, OrderKind.Advance, Heart);
        }

        /// <summary>
        /// Defend: shooters on a wall or tower stay and shoot; the rest go out to meet attackers who come within
        /// <see cref="GuardRange"/> tiles of their post (behind walls, <see cref="WallGuardRange"/>, and onto the wall to meet climbers), then go back to it. Behind walls they don't sally: they wait for the enemy inside
        /// (through a broken gate, a breach or over the wall) while the shooters and the walls do the work.
        /// </summary>
        private void Guard(BattleGroup g)
        {
            bool shooter = Range(g) > 0 || IsArtillery(g);
            if (shooter && IsRaised(g.Post.X, g.Post.Y) && g.Tile.Equals(g.Post)) { g.Target = g.Post; return; }
            BattleGroup threat = null;
            var threatAt = g.Post;
            int reach = IsOutside(g.Post.X, g.Post.Y) ? GuardRange : WallGuardRange;   // behind walls the reserve runs to any threatened stretch
            int bestD = reach * reach + 1;
            var fromPost = Field(Local(g.Post), g.Side, Abilities(g), near: true);
            foreach (var e in _groups)
            {
                if (e.Side == g.Side || e.Gone) continue;
                int d = Dist2(g.Post, e.Tile);
                if (d >= bestD) continue;
                // Men on ladders or a tower are met on the wall they are climbing to.
                var at = e.Climb > 0 && InField(e.ClimbTile.X, e.ClimbTile.Y) && Intact(Local(e.ClimbTile)) ? e.ClimbTile : e.Tile;
                if (at.Equals(e.Tile) && IsOutside(at.X, at.Y)) at = BehindGate(e.Tile, at);   // at a gate: wait behind it
                if (fromPost[Local(at)] >= Inf) continue;
                if (g.Side == Side.Defenders && !IsOutside(g.Post.X, g.Post.Y) && IsOutside(at.X, at.Y) && !IsRaised(at.X, at.Y) && !WallMap.IsBarrier(_wall[Local(at)])) continue;   // a breach or broken gate still counts
                bestD = d; threat = e; threatAt = at;
            }
            g.Target = threat != null && !shooter ? threatAt : g.Post;
        }
    }
}
