using System.Text;
using MarbleIron.Sim;
using MarbleIron.Sim.Combat;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Military;
using MarbleIron.Sim.Tech;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// The army window (D33, D34), opened from the Army button under the Menu button. Three tabs:
    /// Army (soldiers drawn from the population, what they cost in workers, gold and food, raising and disbanding
    /// formations), Technology (the military tech tree: troops and siege lines, one research at a time) and
    /// Siege (engines ordered from the engineers and the siege train). The game keeps running while it is open.
    /// A dev-quality IMGUI window until the real UI (1.10); sized for touch and mouse.
    /// </summary>
    public sealed class ArmyWindow : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;

        private enum Tab { Army, Technology, Siege }
        private static readonly string[] TabNames = { "Army", "Technology", "Siege" };

        private bool _open { get => Hud.IsOpen(HudPanel.Army); set { if (value) Hud.Show(HudPanel.Army); else if (Hud.IsOpen(HudPanel.Army)) Hud.Close(); } }
        private Tab _tab;
        private Vector2 _scroll;
        private string _message;
        private int _confirmDisband;
        private float _messageUntil;
        private GUIStyle _title, _button, _cardButton, _label, _small, _bold, _box;
        private readonly object _panelKey = new object();

        public bool IsOpen => _open;
        public void Toggle() => _open = !_open;

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
        }

        private void OnEnable() => Hud.Provide(HudPanel.Army);

        private void OnDisable()
        {
            Hud.Withdraw(HudPanel.Army);
            PointerBlock.Clear(this);
            PointerBlock.Clear(_panelKey);
        }

        private void OnGUI()
        {
            var sim = game != null ? game.Simulation : null;
            var army = sim?.World.Army;
            if (army == null || MainMenu.AnyOpen || sim.World.Battle != null) { PointerBlock.Clear(this); PointerBlock.Clear(_panelKey); return; }
            float scale = Mathf.Max(1f, Screen.dpi / 160f);
            if (_button == null)
            {
                _title = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
                _title.normal.textColor = new Color(0.96f, 0.9f, 0.76f);
                _label = new GUIStyle(GUI.skin.label) { fontSize = 15, richText = true };
                _label.normal.textColor = Color.white;
                _bold = new GUIStyle(_label) { fontStyle = FontStyle.Bold };
                _small = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true, richText = true };
                _small.normal.textColor = new Color(0.82f, 0.82f, 0.82f);
                _button = new GUIStyle(GUI.skin.button) { fontSize = 16 };
                _cardButton = new GUIStyle(GUI.skin.button) { fontSize = 13, clipping = TextClipping.Clip };
                _box = new GUIStyle(GUI.skin.box);
            }
            var safe = Screen.safeArea;
            GUI.matrix = Matrix4x4.TRS(new Vector3(safe.x, Screen.height - safe.yMax, 0), Quaternion.identity, Vector3.one * scale);
            float w = safe.width / scale, h = safe.height / scale;

            // Opened from the dock (D43).
            if (!_open) { PointerBlock.Clear(_panelKey); return; }

            var panel = Hud.Window(new Vector2(w, h), 680f, 620f);
            float pw = panel.width, ph = panel.height;
            PointerBlock.Set(_panelKey, ToScreen(panel, safe, scale));
            GUI.Box(panel, GUIContent.none);
            GUI.Box(panel, GUIContent.none);   // twice: the default skin's box is very light
            float x = panel.x + 14, y = panel.y + 10, iw = pw - 28;

            if (GUI.Button(new Rect(panel.xMax - 52, panel.y + 8, 44, 36), "X", _button)) { _open = false; return; }
            for (int i = 0; i < TabNames.Length; i++)
            {
                GUI.color = (int)_tab == i ? new Color(1f, 0.85f, 0.4f) : Color.white;
                if (GUI.Button(new Rect(x + i * 128, y, 120, 38), TabNames[i], _button)) { _tab = (Tab)i; _scroll = Vector2.zero; }
            }
            GUI.color = Color.white;
            y += 46;

            if (_message != null && Time.unscaledTime < _messageUntil)
            {
                GUI.Label(new Rect(x, y, iw, 20), _message, _small);
            }
            y += 22;

            var view = new Rect(x, y, iw, panel.yMax - y - 10);
            float contentH = _tab == Tab.Army ? 518 + UnitTypes.All.Count * 46 + army.Formations.Count * 46 + ExpeditionRows(sim.World) * 76
                : _tab == Tab.Technology ? 140 + 8 * 96
                : 220 + SiegeEngines.All.Count * 46;
            _scroll = GUI.BeginScrollView(view, _scroll, new Rect(0, 0, iw - 20, contentH));
            float cw = iw - 20;
            switch (_tab)
            {
                case Tab.Army: DrawArmy(sim, cw); break;
                case Tab.Technology: DrawTech(sim, cw); break;
                default: DrawSiege(sim, cw); break;
            }
            GUI.EndScrollView();
        }

        // ---- Army tab ----

        private void DrawArmy(Simulation sim, float w)
        {
            var world = sim.World;
            var army = world.Army;
            float y = 0;
            int gold = world.Stockpile.Amount(ResourceKind.GoldMetal);
            GUI.Label(new Rect(0, y, w, 26), $"<b>Soldiers {army.Soldiers}</b> of at most {army.MaxSoldiers} (one in {Army.MaxShare} people)", _label); y += 26;
            if (world.Jobs != null)   // D53: soldiers leave their jobs, common people first
                GUI.Label(new Rect(0, y, w, 22), $"Soldiers leave their jobs: {world.Jobs.Vacancies} places in town now empty, {world.Jobs.TotalIdle} people without work", _label);
            else GUI.Label(new Rect(0, y, w, 22), $"Work still done: {army.StaffingPercent}% (soldiers are taken from the workforce)", _label);
            y += 22;
            GUI.Label(new Rect(0, y, w, 22), $"Pay: {army.MonthlyPay} gold a month · {gold} gold in store" +
                (army.UnpaidLastMonth > 0 ? "  <color=#ff7766>· unpaid last month!</color>" : ""), _label); y += 22;
            GUI.Label(new Rect(0, y, w, 22), $"Food: soldiers eat {Army.RationPercent}% rations, {army.ExtraRations} more units a month" +
                (army.HungryLastMonth ? "  <color=#ff7766>· hungry last month!</color>" : ""), _label); y += 22;
            GUI.Label(new Rect(0, y, w, 22), $"Training: {army.TrainingPerDay} recruits a day · headquarters {army.Headquarters} · armory {(army.HasArmory ? "yes" : "no")}", _label); y += 30;

            // Battles on the town's own map (D37).
            GUI.Label(new Rect(0, y, w, 24), "Battles", _title); y += 28;
            bool paused = game.Clock.Speed == GameSpeed.Paused;
            if (GUI.Button(new Rect(0, y, 200, 38), "Raid on the town now", _button))
                Report(sim.Submit(new StartRaidCommand()), paused ? "Raiders come when the game is unpaused" : "Raiders are coming!");
            GUI.Label(new Rect(210, y, w - 210, 40), "Raiders attack your layout; you command your formations and the armed citizens. Losses, damage and loot are real.", _small);
            y += 44;
            GUI.Label(new Rect(0, y, w, 20), "Siege exercise: your army and siege train assault a garrison on your own walls, from", _small);
            y += 22;
            var edges = new[] { (Edge.North, "North"), (Edge.East, "East"), (Edge.South, "South"), (Edge.West, "West") };
            for (int i = 0; i < edges.Length; i++)
                if (GUI.Button(new Rect(i * 104, y, 98, 36), edges[i].Item2, _button))
                    Report(sim.Submit(new StartAssaultCommand(edges[i].Item1)), paused ? "The exercise starts when the game is unpaused" : "To the walls!");
            y += 48;
            // A siege (D45): the enemy camps outside and takes ground; normally another realm starts one.
            var siege = sim.World.Siege;
            if (siege == null)
            {
                if (GUI.Button(new Rect(0, y, 200, 38), "Be besieged now", _button))
                    Report(sim.Submit(new StartSiegeCommand()), "An enemy army camps outside the town");
                GUI.Label(new Rect(210, y, w - 210, 40), "An army camps outside and takes ground bit by bit. Nothing can be done on ground they hold.", _small);
            }
            else
            {
                if (GUI.Button(new Rect(0, y, 200, 38), "Sally out", _button))
                    Report(sim.Submit(new SallyCommand()), paused ? "The sally starts when the game is unpaused" : "Sally! Take their camp");
                GUI.Label(new Rect(210, y, w - 210, 40), $"{siege.EnemyName} besieges the town: {siege.Men:N0} men, food for {siege.SuppliesLeft} days. Take their camp to break the siege.", _small);
            }
            y += 48;

            // Expeditions against other settlements (D39).
            GUI.Label(new Rect(0, y, w, 24), "Expeditions", _title); y += 28;
            GUI.Label(new Rect(0, y, w, 36), "To attack another settlement, open the Map, pick it and choose Send an army. Take its forum to conquer it; pack animals and carts carry off its stores.", _small);
            y += 40;
            var ex = sim.World.Expeditions;
            if (ex != null)
            {
                SendExpeditionHomeCommand home = null;
                int shown = 0;
                for (int i = ex.All.Count - 1; i >= 0 && shown < MaxExpeditionRows; i--)
                {
                    var e = ex.All[i];
                    shown++;
                    string stage = e.Stage switch
                    {
                        ExpeditionStage.Marching => $"marching on {e.TargetName}, {e.DaysLeft} days to go",
                        ExpeditionStage.Fighting => $"fighting at {e.TargetName}",
                        ExpeditionStage.Holding => $"holding {e.TargetName}",
                        ExpeditionStage.Returning => $"coming home from {e.TargetName}, {e.DaysLeft} days",
                        _ => $"back from {e.TargetName}",
                    };
                    GUI.Label(new Rect(0, y, w - 200, 22), $"<b>{stage}</b> · {e.FormationIds.Count} formation{(e.FormationIds.Count == 1 ? "" : "s")}" + (e.CargoTotal > 0 ? $" · carrying {e.CargoTotal:N0} goods" : ""), _label);
                    GUI.Label(new Rect(0, y + 22, w - 200, 50), e.Report, _small);
                    if (e.Stage == ExpeditionStage.Holding)
                    {
                        if (GUI.Button(new Rect(w - 196, y, 196, 34), "Bring them home", _button)) home = new SendExpeditionHomeCommand(e.Id);
                        int keep = GarrisonPick(army, e);
                        if (keep != 0 && e.FormationIds.Count > 1 && GUI.Button(new Rect(w - 196, y + 38, 196, 34), "Home, leave " + army.Find(keep).Name, _button))
                            home = new SendExpeditionHomeCommand(e.Id, keep);
                    }
                    y += 76;
                }
                if (home != null) Report(sim.Submit(home), home.GarrisonFormationId != 0 ? "A garrison stays; the rest march home" : "The army marches home");
                if (shown == 0) { GUI.Label(new Rect(0, y, w, 22), "None.", _small); y += 24; }
            }
            y += 6;

            GUI.Label(new Rect(0, y, w, 24), "Formations", _title); y += 28;
            if (army.Formations.Count == 0) { GUI.Label(new Rect(0, y, w, 22), "None yet. Raise one below.", _small); y += 24; }
            Formation disband = null;
            foreach (var f in army.Formations)
            {
                GUI.Label(new Rect(0, y, 200, 22), f.Name, _bold);
                GUI.Label(new Rect(200, y, w - 300, 22), f.Type.IsBaggage
                    ? $"{f.Strength}/{f.Type.Size} {(f.Type.Carry >= 350 ? "carts" : "beasts")} · carries {f.Strength * f.Type.Carry:N0}"
                    : $"{f.Strength}/{f.Type.Size} men · morale {f.Morale} · experience {f.Experience}", _label);
                bool confirming = _confirmDisband == f.Id;
                if (GUI.Button(new Rect(w - 92, y, 92, 36), confirming ? "Sure?" : "Disband", _button))
                {
                    if (confirming) disband = f;
                    _confirmDisband = confirming ? 0 : f.Id;   // a second tap sends them home
                }
                GUI.Label(new Rect(0, y + 21, w - 100, 20), (f.AtHome ? Army.HoldText(f) : "Away with an expedition") + (f.Deserted > 0 ? $" · {f.Deserted} deserted" : ""), _small);
                y += 46;
            }
            if (disband != null) Report(sim.Submit(new DisbandFormationCommand(disband.Id)), disband.Name + " sent home");

            y += 6;
            GUI.Label(new Rect(0, y, w, 24), "Raise a formation", _title); y += 28;
            foreach (var t in UnitTypes.All)
            {
                var can = army.CanRaise(t.Kind);
                GUI.Label(new Rect(0, y, 170, 22), t.Name, _bold);
                GUI.Label(new Rect(170, y, w - 270, 22), t.IsBaggage
                    ? $"{t.Size} {(t.Carry >= 350 ? "carts" : "beasts")} with drivers · carry {t.Carry} each · {t.MarchKm} km a day · {KitText(t)}"
                    : $"{t.Size} men · {t.PayPerTen} gold/10 a month · {KitText(t)}", _small);
                GUI.Label(new Rect(0, y + 20, w - 100, 22), can.Accepted ? t.Purpose : $"<color=#ffbb77>{can.Reason}</color>", _small);
                GUI.enabled = can.Accepted;
                if (GUI.Button(new Rect(w - 92, y, 92, 38), "Raise", _button)) Report(sim.Submit(new RaiseFormationCommand(t.Kind)), "Raising " + t.Name.ToLowerInvariant());
                GUI.enabled = true;
                y += 46;
            }
        }

        private const int MaxExpeditionRows = 6;

        private static int ExpeditionRows(MarbleIron.Sim.World world) =>
            world.Expeditions == null ? 1 : Mathf.Clamp(world.Expeditions.All.Count, 1, MaxExpeditionRows);

        /// <summary>The garrison to offer: the smallest fighting formation of the expedition.</summary>
        private static int GarrisonPick(Army army, Expedition e)
        {
            int best = 0, size = int.MaxValue;
            foreach (int id in e.FormationIds)
            {
                var f = army.Find(id);
                if (f == null || f.Type.IsBaggage || f.Strength == 0) continue;
                if (f.Strength < size) { size = f.Strength; best = id; }
            }
            return best;
        }

        private static string KitText(UnitType t)
        {
            if (t.Kit.Count == 0) return "own kit";
            var sb = new StringBuilder("each needs ");
            for (int i = 0; i < t.Kit.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(t.Kit[i].Units).Append(' ').Append(ResourceKinds.Name(t.Kit[i].Kind).ToLowerInvariant());
            }
            return sb.ToString();
        }

        // ---- Technology tab ----

        private void DrawTech(Simulation sim, float w)
        {
            var r = sim.World.Research;
            float y = 0;
            if (r.Current != TechId.None)
            {
                var cur = TechTree.Get(r.Current);
                GUI.Label(new Rect(0, y, w - 110, 24), $"Researching <b>{cur.Name}</b>: {r.Progress}/{cur.Points} · {r.DaysLeft} days left", _label);
                if (GUI.Button(new Rect(w - 100, y, 100, 34), "Abandon", _button)) Report(sim.Submit(new AbandonResearchCommand()), "Research abandoned");
                y += 28;
                Bar(new Rect(0, y, w - 110, 10), r.Progress / (float)cur.Points);
                y += 18;
            }
            else { GUI.Label(new Rect(0, y, w, 24), "Nothing being researched. Pick a technology.", _label); y += 28; }
            GUI.Label(new Rect(0, y, w, 36), $"{r.PointsPerDay} research points a day (more with merchants and aristocrats). Starting a technology pays its gold.", _small);
            y += 40;

            float colW = (w - 16) / 3;
            string[] lineNames = { "Troops", "Siege", "Defence" };
            string[] startKnown = { "Known from the start: militia, slingers", "Known from the start: scaling ladders", "Known from the start: palisades, timber gates" };
            for (int line = 0; line < 3; line++)
            {
                float cx = line * (colW + 8), cy = y;
                GUI.Label(new Rect(cx, cy, colW, 24), lineNames[line], _title);
                cy += 28;
                GUI.Label(new Rect(cx, cy, colW, 34), startKnown[line], _small);
                cy += 36;
                foreach (var t in TechTree.All)
                {
                    if ((int)t.Line != line) continue;
                    DrawTechCard(sim, t, new Rect(cx, cy, colW, 104));
                    cy += 110;
                }
            }
        }

        private void DrawTechCard(Simulation sim, Technology t, Rect r)
        {
            var research = sim.World.Research;
            bool known = research.Knows(t.Id), current = research.Current == t.Id;
            GUI.color = known ? new Color(0.6f, 1f, 0.6f) : current ? new Color(1f, 0.9f, 0.5f) : Color.white;
            GUI.Box(r, GUIContent.none, _box);
            GUI.color = Color.white;
            GUI.Label(new Rect(r.x + 6, r.y + 2, r.width - 12, 22), $"<b>{t.Name}</b>  <size=11>tier {t.Tier}</size>", _label);
            GUI.Label(new Rect(r.x + 6, r.y + 22, r.width - 12, 32), "Opens: " + t.Unlocks, _small);
            string needs = "";
            foreach (var q in t.Requires) needs += (needs.Length > 0 ? ", " : "Needs ") + TechTree.Get(q).Name;
            GUI.Label(new Rect(r.x + 6, r.y + 54, r.width - 12, 18), needs.Length > 0 ? needs : "No prerequisites", _small);
            var b = new Rect(r.x + 6, r.yMax - 30, r.width - 12, 26);
            if (known) GUI.Label(b, "Known", _bold);
            else if (current) GUI.Label(b, $"Researching… {research.DaysLeft} days left", _label);
            else
            {
                var can = research.CanResearch(t.Id) && research.Current == TechId.None;
                GUI.enabled = can;
                if (GUI.Button(b, $"Research: {t.Points} pts, {research.Fee(t.Id)}g", _cardButton))
                    Report(sim.Submit(new StartResearchCommand(t.Id)), "Researching " + t.Name);
                GUI.enabled = true;
            }
        }

        // ---- Siege tab ----

        private void DrawSiege(Simulation sim, float w)
        {
            var army = sim.World.Army;
            float y = 0;
            GUI.Label(new Rect(0, y, w, 24), "Siege train", _title); y += 28;
            var train = new StringBuilder();
            foreach (var e in SiegeEngines.All)
            {
                int n = army.SiegeTrain(e.Engine);
                if (n > 0) train.Append(train.Length > 0 ? " · " : "").Append(n).Append(' ').Append(e.Name.ToLowerInvariant());
            }
            GUI.Label(new Rect(0, y, w, 22), train.Length > 0 ? train.ToString() : "Empty", _label); y += 26;
            if (army.SiegeQueue.Count > 0)
            {
                var first = SiegeEngines.Get(army.SiegeQueue[0]);
                string waiting = first.NeedsEngineers && !army.HasEngineers ? " (waiting for engineers)" : "";
                GUI.Label(new Rect(0, y, w, 22), $"Building {first.Name.ToLowerInvariant()}: day {army.SiegeProgress} of {first.Days}{waiting}" +
                    (army.SiegeQueue.Count > 1 ? $" · {army.SiegeQueue.Count - 1} more ordered" : ""), _label);
                y += 22;
                Bar(new Rect(0, y, w, 10), army.SiegeProgress / (float)first.Days);
                y += 16;
            }
            GUI.Label(new Rect(0, y, w, 36), "Engineers build engines for sieges (Milestone 5). Materials are taken when you order one.", _small);
            y += 40;
            foreach (var e in SiegeEngines.All)
            {
                var can = army.CanBuild(e.Engine);
                GUI.Label(new Rect(0, y, 170, 22), e.Name, _bold);
                GUI.Label(new Rect(170, y, w - 270, 22), $"{e.Days} days · {CostText(e)}", _small);
                GUI.Label(new Rect(0, y + 20, w - 100, 22), can.Accepted ? e.Purpose : $"<color=#ffbb77>{can.Reason}</color>", _small);
                GUI.enabled = can.Accepted;
                if (GUI.Button(new Rect(w - 92, y, 92, 38), "Build", _button)) Report(sim.Submit(new BuildSiegeEngineCommand(e.Engine)), e.Name + " ordered");
                GUI.enabled = true;
                y += 46;
            }
        }

        private static string CostText(SiegeEngineType e)
        {
            var sb = new StringBuilder();
            foreach (var k in e.Cost)
            {
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(k.Units).Append(' ').Append(ResourceKinds.Name(k.Kind).ToLowerInvariant());
            }
            return sb.ToString();
        }

        // ---- Helpers ----

        private void Report(CommandResult result, string ok)
        {
            _message = result.Accepted ? ok : result.Reason;
            _messageUntil = Time.unscaledTime + 4f;
        }

        private static void Bar(Rect r, float t)
        {
            GUI.color = new Color(0.2f, 0.2f, 0.22f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = new Color(0.95f, 0.75f, 0.3f);
            GUI.DrawTexture(new Rect(r.x, r.y, r.width * Mathf.Clamp01(t), r.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        private static Rect ToScreen(Rect gui, Rect safe, float scale) =>
            new Rect(safe.x + gui.x * scale, safe.yMax - gui.yMax * scale, gui.width * scale, gui.height * scale);
    }
}
