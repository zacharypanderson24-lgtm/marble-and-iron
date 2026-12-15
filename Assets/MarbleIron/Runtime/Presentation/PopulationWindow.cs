using MarbleIron.Core;
using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// The population window (D26), opened from the Population button at the top right: a line graph of the
    /// population over time (total and each class, one point a month plus today), the people and beds of each
    /// class, and each class's housing demand. A class with demand gets new homes on land zoned for its level;
    /// when it has none, the window says which zoning it needs. The game keeps running while it is open.
    /// A dev-quality IMGUI window until the real UI (1.10); sized for touch.
    /// </summary>
    public sealed class PopulationWindow : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;

        private const int GraphW = 512, GraphH = 200;
        private static readonly Color TotalColor = new Color(0.97f, 0.95f, 0.9f);
        private static readonly Color[] ClassColors =
        {
            new Color(0.85f, 0.62f, 0.38f),   // common: terracotta
            new Color(0.45f, 0.78f, 0.42f),   // working citizens: olive green
            new Color(0.38f, 0.66f, 0.95f),   // merchants: sea blue
            new Color(0.78f, 0.48f, 0.9f),    // aristocracy: purple
        };
        private static readonly Color Background = new Color(0.1f, 0.1f, 0.12f, 1f), GridColor = new Color(0.26f, 0.26f, 0.3f, 1f);

        private bool _open { get => Hud.IsOpen(HudPanel.People); set { if (value) Hud.Show(HudPanel.People); else if (Hud.IsOpen(HudPanel.People)) Hud.Close(); } }
        private Texture2D _graph;
        private Color32[] _pixels;
        private long _drawnRevision = -1;
        private int _graphMax;
        private Simulation _drawnFor;
        private GUIStyle _title, _button, _label, _small, _right, _rich;
        private readonly object _panelKey = new object();

        public bool IsOpen => _open;

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
        }

        private void OnEnable() => Hud.Provide(HudPanel.People);

        private void OnDisable()
        {
            Hud.Withdraw(HudPanel.People);
            PointerBlock.Clear(this);
            PointerBlock.Clear(_panelKey);
        }

        private void OnDestroy()
        {
            if (_graph != null) Destroy(_graph);
        }

        public void Toggle() => _open = !_open;

        private void OnGUI()
        {
            if (game == null || game.Simulation == null) return;
            var world = game.Simulation.World;
            var pop = world.Population;
            if (pop == null || MainMenu.AnyOpen || world.Battle != null)
            {
                PointerBlock.Clear(this);
                PointerBlock.Clear(_panelKey);
                return;
            }
            float scale = Mathf.Max(1f, Screen.dpi / 160f);
            if (_button == null)
            {
                _title = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
                _title.normal.textColor = new Color(0.96f, 0.9f, 0.76f);
                _label = new GUIStyle(GUI.skin.label) { fontSize = 15 };
                _label.normal.textColor = Color.white;
                _small = new GUIStyle(GUI.skin.label) { fontSize = 12 };
                _small.normal.textColor = new Color(0.8f, 0.8f, 0.8f);
                _right = new GUIStyle(_small) { alignment = TextAnchor.UpperRight };
                _rich = new GUIStyle(_small) { richText = true };
                _button = new GUIStyle(GUI.skin.button) { fontSize = 16 };
            }
            var safe = Screen.safeArea;
            GUI.matrix = Matrix4x4.TRS(new Vector3(safe.x, Screen.height - safe.yMax, 0), Quaternion.identity, Vector3.one * scale);
            float w = safe.width / scale;

            // Opened from the dock (D43).
            if (!_open) { PointerBlock.Clear(_panelKey); return; }

            var panel = Hud.Window(new Vector2(w, safe.height / scale), GraphW + 40f, 610f);
            float pw = panel.width;
            PointerBlock.Set(_panelKey, ToScreen(panel, safe, scale));
            GUI.Box(panel, GUIContent.none);
            GUI.Box(panel, GUIContent.none);   // twice: the default skin's box is very light
            float x = panel.x + 16, y = panel.y + 10, iw = pw - 32;

            GUI.Label(new Rect(x, y, iw - 50, 28), $"Population {pop.Total}", _title);
            if (GUI.Button(new Rect(panel.xMax - 52, panel.y + 8, 44, 36), "X", _button)) { _open = false; return; }
            y += 34;

            // Graph.
            DrawGraph(game.Simulation);
            // The graph takes whatever height the panel has left after the fixed rows below it (title, legend,
            // four classes with notes and work, footer: about 420 px), so nothing spills over the build bar.
            float gh = Mathf.Clamp(panel.height - 472f, 60f, iw * GraphH / GraphW);
            var gr = new Rect(x, y + 14, iw, gh);
            GUI.Label(new Rect(x, y, iw, 16), _graphMax.ToString("N0"), _small);
            GUI.DrawTexture(gr, _graph, ScaleMode.StretchToFill);
            var hist = pop.History;
            string from = hist.Count > 0 ? ShortDate(hist[0].Day) : "";
            GUI.Label(new Rect(x, gr.yMax + 2, iw / 2, 16), "0 · " + from, _small);
            GUI.Label(new Rect(x + iw / 2, gr.yMax + 2, iw / 2, 16), ShortDate(world.Date.Day), _right);
            y = gr.yMax + 22;

            // Legend, counts and demand.
            GUI.color = TotalColor;
            GUI.DrawTexture(new Rect(x, y + 6, 14, 4), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(x + 20, y, iw, 20), $"Total {pop.Total:N0}   ·   food production feeds {pop.Food:N0}" + (world.Jobs != null ? $"   ·   jobs filled {world.Jobs.TotalFilled:N0} of {world.Jobs.TotalJobs:N0}" : ""), _small);
            y += 24;
            if (pop.Trapped)   // D50: shut in by a siege, nobody can leave; want of water or food kills
            {
                int thirst = pop.ThirstThisMonth, hunger = pop.HungerThisMonth;
                GUI.Label(new Rect(x + 20, y, iw - 20, 18), $"<color=#ff9c80>Under siege: nobody can leave. This month {thirst:N0} died of thirst, {hunger:N0} of hunger"
                    + (world.Water != null && world.Water.OnCisterns > 0 ? $" · cisterns hold about {world.Water.DaysLeft} days" : "") + "</color>", _rich);
                y += 20;
            }
            GUI.Label(new Rect(x + 20, y, 170, 18), "Class (housing level)", _small);
            GUI.Label(new Rect(x + 190, y, 90, 18), "People / beds", _small);
            GUI.Label(new Rect(x + 290, y, iw - 290, 18), "Housing demand", _small);
            y += 20;
            for (int c = 0; c < Population.ClassCount; c++)
            {
                var sc = (SocialClass)c;
                GUI.color = ClassColors[c];
                GUI.DrawTexture(new Rect(x, y + 9, 14, 4), Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(new Rect(x + 20, y, 170, 22), $"{Population.ClassNames[c]} (L{c + 1})", _label);
                GUI.Label(new Rect(x + 190, y, 100, 22), $"{pop.Count(sc):N0} / {pop.Capacity(sc):N0}", _label);
                DemandBar(new Rect(x + 290, y + 3, Mathf.Max(60f, iw - 290), 16), pop.Demand(sc));
                y += 22;
                string note = pop.NeedsZoning(sc) ? $"Wants homes: zone level {c + 1} houses or apartments by a road"
                    : !pop.FoodForMoreHomes && pop.Target(sc) >= pop.Capacity(sc) ? "No demand: not enough food for more homes (farms, herds, fishing, granaries)"
                    : pop.Demand(sc) > 0 ? "Homes are being built on its zones"
                    : pop.Target(sc) == 0 ? NoTargetReason(sc)
                    : "Enough homes";
                GUI.Label(new Rect(x + 20, y, iw - 20, 18), note, _small);
                y += 18;
                // D53: the jobs this class fills, and who is left without work.
                if (world.Jobs != null) GUI.Label(new Rect(x + 20, y, iw - 20, 18), WorkLine(world.Jobs, sc), _rich);
                y += 18;
                // D47: what this class's homes still lack; each missing need leaves beds empty.
                string lacks = Lacks(world, c + 1);
                if (lacks != null) GUI.Label(new Rect(x + 20, y, iw - 20, 18), "<color=#ffb090>" + lacks + "</color>", _rich);
                y += 18;
            }
            GUI.Label(new Rect(x, y + 2, iw, 34),
                "People come for work: labourers for farms, mines and quarries, craftsmen for workshops and services, merchants for trade; aristocrats with a civic building. Growth stops where food stops. Tap a building to see its staff.", _small);
        }

        /// <summary>"Homes lack water (4), temple (2): build them nearby", or null when every home has all it wants.</summary>
        private static string Lacks(World world, int level)
        {
            if (world.Services == null) return null;
            var counts = world.Services.MissingByNeed(level);
            var parts = new System.Collections.Generic.List<string>();
            for (int n = 0; n < counts.Length; n++)
                if (counts[n] > 0) parts.Add($"{Services.Name((Need)n).ToLowerInvariant()} ({counts[n]})");
            return parts.Count == 0 ? null : "Homes lack " + string.Join(", ", parts) + ": they hold fewer people until it is near";
        }

        /// <summary>"Work: 14 of 20 places filled (6 short) · 3 without work · 8 under arms" (D53).</summary>
        private static string WorkLine(Jobs jobs, SocialClass c)
        {
            if (c == SocialClass.Aristocracy) return "Hold offices and posts, not jobs";
            int places = jobs.JobsFor(c), filled = jobs.Filled(c), idle = jobs.Idle(c), arms = jobs.SoldiersFrom(c);
            string text = places == 0 ? $"No {Jobs.WorkerName(c)}' jobs yet" : $"Work: {filled:N0} of {places:N0} {Jobs.WorkerName(c)}' places filled";
            if (filled < places) text += $" <color=#ffb090>({places - filled:N0} short)</color>";
            if (idle > 0) text += $" · {idle:N0} without work";
            if (arms > 0) text += $" · {arms:N0} under arms";
            return text;
        }

        private static string ShortDate(int day)
        {
            var d = new GameDate(day);
            return $"Year {d.Year}, month {d.Month}";
        }

        private static string NoTargetReason(SocialClass c) => c switch
        {
            SocialClass.Common => "Needs food",
            SocialClass.Working => "Needs skilled jobs or more commons",
            SocialClass.Merchants => "Needs more commons and working citizens",
            _ => "Needs a civic building (forum, temple…) and a bigger town",
        };

        private static Rect ToScreen(Rect gui, Rect safe, float scale) =>
            new Rect(safe.x + gui.x * scale, safe.yMax - gui.yMax * scale, gui.width * scale, gui.height * scale);

        /// <summary>A bar from the middle: green to the right for demand, red to the left for too many homes.</summary>
        private void DemandBar(Rect r, int demand)
        {
            GUI.color = new Color(0.2f, 0.2f, 0.22f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            float mid = r.x + r.width / 2f, len = r.width / 2f * Mathf.Abs(demand) / 100f;
            GUI.color = demand >= 0 ? new Color(0.35f, 0.8f, 0.35f) : new Color(0.85f, 0.35f, 0.3f);
            GUI.DrawTexture(demand >= 0 ? new Rect(mid, r.y, len, r.height) : new Rect(mid - len, r.y, len, r.height), Texture2D.whiteTexture);
            GUI.color = new Color(1f, 1f, 1f, 0.6f);
            GUI.DrawTexture(new Rect(mid - 0.5f, r.y - 2, 1, r.height + 4), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(r.xMax - 40, r.y - 2, 40, r.height + 4), (demand > 0 ? "+" : "") + demand, _right);
        }

        // ---- The graph ----

        private void DrawGraph(Simulation sim)
        {
            if (_graph == null)
            {
                _graph = new Texture2D(GraphW, GraphH, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                _pixels = new Color32[GraphW * GraphH];
            }
            var world = sim.World;
            if (_drawnFor == sim && _drawnRevision == world.Revision) return;
            _drawnFor = sim;
            _drawnRevision = world.Revision;
            var pop = world.Population;
            var hist = pop.History;

            // Points: each monthly record, then today.
            int n = hist.Count + 1;
            var days = new int[n];
            var values = new int[Population.ClassCount + 1, n];
            for (int i = 0; i < n; i++)
            {
                bool today = i == hist.Count;
                days[i] = today ? world.Date.Day : hist[i].Day;
                int total = 0;
                for (int c = 0; c < Population.ClassCount; c++)
                {
                    int v = today ? pop.Count((SocialClass)c) : hist[i][(SocialClass)c];
                    values[c + 1, i] = v;
                    total += v;
                }
                values[0, i] = total;
            }
            int max = 10;
            for (int i = 0; i < n; i++) max = Mathf.Max(max, values[0, i]);
            _graphMax = NiceCeiling(max);
            int firstDay = days[0], span = Mathf.Max(1, days[n - 1] - firstDay);

            var bg = (Color32)Background;
            for (int i = 0; i < _pixels.Length; i++) _pixels[i] = bg;
            var grid = (Color32)GridColor;
            for (int g = 1; g < 4; g++) HLine(GraphH * g / 4, grid);

            for (int s = Population.ClassCount; s >= 0; s--)   // total on top
            {
                var col = (Color32)(s == 0 ? TotalColor : ClassColors[s - 1]);
                int px = 0, py = 0;
                for (int i = 0; i < n; i++)
                {
                    int x = (int)((long)(days[i] - firstDay) * (GraphW - 3) / span) + 1;
                    int y = (int)((long)values[s, i] * (GraphH - 3) / _graphMax) + 1;
                    if (i > 0) Line(px, py, x, y, col, s == 0 ? 2 : 1);
                    else Plot(x, y, col, 1);
                    px = x; py = y;
                }
            }
            _graph.SetPixels32(_pixels);
            _graph.Apply(false);
        }

        private static int NiceCeiling(int v)
        {
            int step = 1;
            while (step * 10 < v) step *= 10;
            foreach (int m in new[] { 1, 2, 5, 10 })
                if (step * m >= v) return step * m;
            return step * 10;
        }

        private void HLine(int y, Color32 c)
        {
            for (int x = 0; x < GraphW; x++) _pixels[y * GraphW + x] = c;
        }

        private void Plot(int x, int y, Color32 c, int r)
        {
            for (int dy = -r + 1; dy < r + 1; dy++)
                for (int dx = -r + 1; dx < r + 1; dx++)
                {
                    int px = x + dx, py = y + dy;
                    if (px >= 0 && py >= 0 && px < GraphW && py < GraphH) _pixels[py * GraphW + px] = c;
                }
        }

        private void Line(int x0, int y0, int x1, int y1, Color32 c, int r)
        {
            int dx = Mathf.Abs(x1 - x0), sx = x0 < x1 ? 1 : -1, dy = -Mathf.Abs(y1 - y0), sy = y0 < y1 ? 1 : -1, err = dx + dy;
            while (true)
            {
                Plot(x0, y0, c, r);
                if (x0 == x1 && y0 == y1) return;
                int e2 = 2 * err;
                if (e2 >= dy) { err += dy; x0 += sx; }
                if (e2 <= dx) { err += dx; y0 += sy; }
            }
        }
    }
}
