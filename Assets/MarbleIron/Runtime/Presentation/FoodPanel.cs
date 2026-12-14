using MarbleIron.Sim;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Food;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Food reserves (D28): one total, always on screen at the top left under the date box, with how many
    /// months it lasts. Tapping it opens the food menu: every food with its store, last year's output and last
    /// month's meals, plus diet variety, the settlement stage, and the farm goods that aren't eaten (flax, wool,
    /// leather, horses). Read-only. Mouse and touch.
    /// </summary>
    public sealed class FoodPanel : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;

        private const float Left = 8f, Top = 204f, Width = 260f, ButtonHeight = 52f, PanelWidth = 380f;
        private bool _open;
        private Vector2 _scroll;
        private GUIStyle _big, _label, _small, _right, _title, _button;
        private readonly object _panelKey = new object();

        public bool Open { get => _open; set => _open = value; }

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
        }

        private void OnDisable()
        {
            PointerBlock.Clear(this);
            PointerBlock.Clear(_panelKey);
        }

        private void OnGUI()
        {
            var world = game != null && game.Simulation != null ? game.Simulation.World : null;
            var food = world?.Food;
            if (food == null || MainMenu.AnyOpen) { OnDisable(); return; }
            float scale = Mathf.Max(1f, Screen.dpi / 160f);
            if (_button == null)
            {
                _big = new GUIStyle(GUI.skin.button) { fontSize = 17, alignment = TextAnchor.MiddleLeft, richText = true };
                _title = new GUIStyle(GUI.skin.label) { fontSize = 19, fontStyle = FontStyle.Bold };
                _title.normal.textColor = new Color(0.96f, 0.9f, 0.76f);
                _label = new GUIStyle(GUI.skin.label) { fontSize = 14, richText = true };
                _label.normal.textColor = Color.white;
                _small = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true };
                _small.normal.textColor = new Color(0.82f, 0.82f, 0.82f);
                _right = new GUIStyle(_label) { alignment = TextAnchor.UpperRight };
                _button = new GUIStyle(GUI.skin.button) { fontSize = 16 };
            }
            var safe = Screen.safeArea;
            GUI.matrix = Matrix4x4.TRS(new Vector3(safe.x, Screen.height - safe.yMax, 0), Quaternion.identity, Vector3.one * scale);

            // The always-visible total.
            var br = new Rect(Left, Top, Width, ButtonHeight);
            PointerBlock.Set(this, ToScreen(br, safe, scale));
            int months = food.MonthsOfFood;
            string colour = food.ShortLastMonth > 0 || months < 2 ? "#ff8a70" : months < 6 ? "#ffd070" : "#b8f0a0";
            string lasts = months >= 99 ? "" : $"  <color={colour}>{months} mo</color>";
            GUI.color = _open ? new Color(1f, 0.85f, 0.4f) : Color.white;
            if (GUI.Button(br, $"  Food <b>{food.Total:N0}</b>{lasts}", _big)) _open = !_open;
            GUI.color = Color.white;
            if (!_open) { PointerBlock.Clear(_panelKey); return; }

            // The expanded food menu.
            float h = Mathf.Min(560f, safe.height / scale - Top - ButtonHeight - 120f);
            var panel = new Rect(Left, Top + ButtonHeight + 6, Mathf.Min(PanelWidth, safe.width / scale - 16), Mathf.Max(220f, h));
            PointerBlock.Set(_panelKey, ToScreen(panel, safe, scale));
            GUI.Box(panel, GUIContent.none);
            GUI.Box(panel, GUIContent.none);   // twice: the default skin's box is very light
            float x = panel.x + 12, iw = panel.width - 24, y = panel.y + 8;
            GUI.Label(new Rect(x, y, iw - 50, 26), "Food", _title);
            if (GUI.Button(new Rect(panel.xMax - 50, panel.y + 6, 42, 34), "X", _button)) { _open = false; return; }
            y += 30;
            int pop = world.Population != null ? world.Population.Total : 0;
            GUI.Label(new Rect(x, y, iw, 20), $"{Agriculture.StageName(food.Stage)} · {pop:N0} people · food for {food.PeopleFed:N0}", _small); y += 18;
            string fed = food.ShortLastMonth > 0 ? $"<color=#ff8a70>{food.ShortLastMonth:N0} went hungry last month</color>" : "Everyone ate last month";
            GUI.Label(new Rect(x, y, iw, 20), fed, _label); y += 20;
            GUI.Label(new Rect(x, y, iw, 20), $"Diet: <b>{FoodSupply.VarietyNames[food.VarietyLevel]}</b> ({food.GroupsEaten} of 6 groups) · happiness +{food.HappinessBonus}, health +{food.HealthBonus}", _label); y += 24;

            float listTop = y, listH = panel.yMax - 8 - listTop;
            var inner = new Rect(0, 0, iw - 18, 22 * (Agriculture.Foods.Length + 7) + 40);
            _scroll = GUI.BeginScrollView(new Rect(x, listTop, iw, listH), _scroll, inner);
            float ry = 0, c1 = inner.width * 0.40f, c2 = inner.width * 0.20f;
            Header(ref ry, inner.width, c1, c2, "Food", "Stored", "Last year", "Eaten/mo");
            foreach (var kind in Agriculture.Foods)
                Row(ref ry, inner.width, c1, c2, ResourceKinds.Name(kind), food.Amount(kind), food.ProducedLastYear(kind), food.EatenLastMonthOf(kind));
            ry += 8;
            Header(ref ry, inner.width, c1, c2, "Farm goods", "Stored", "Last year", "");
            foreach (var kind in Agriculture.Goods)
                if (!Agriculture.IsFood(kind))
                    Row(ref ry, inner.width, c1, c2, ResourceKinds.Name(kind), food.Amount(kind), food.ProducedLastYear(kind), -1);
            ry += 6;
            GUI.Label(new Rect(0, ry, inner.width, 40), NextUnlock(food.Stage), _small);
            GUI.EndScrollView();
        }

        private void Header(ref float y, float w, float c1, float c2, string a, string b, string c, string d)
        {
            GUI.Label(new Rect(0, y, c1, 20), $"<b>{a}</b>", _label);
            GUI.Label(new Rect(c1, y, c2, 20), b, _right);
            GUI.Label(new Rect(c1 + c2, y, c2, 20), c, _right);
            GUI.Label(new Rect(c1 + 2 * c2, y, c2, 20), d, _right);
            y += 22;
        }

        private void Row(ref float y, float w, float c1, float c2, string name, int stored, int year, int eaten)
        {
            bool none = stored == 0 && year == 0 && eaten <= 0;
            GUI.color = none ? new Color(1, 1, 1, 0.45f) : Color.white;
            GUI.Label(new Rect(0, y, c1, 20), name, _label);
            GUI.Label(new Rect(c1, y, c2, 20), stored.ToString("N0"), _right);
            GUI.Label(new Rect(c1 + c2, y, c2, 20), year.ToString("N0"), _right);
            if (eaten >= 0) GUI.Label(new Rect(c1 + 2 * c2, y, c2, 20), eaten.ToString("N0"), _right);
            GUI.color = Color.white;
            y += 22;
        }

        private static string NextUnlock(SettlementStage stage)
        {
            switch (stage)
            {
                case SettlementStage.EarlyVillage: return $"At {Agriculture.StagePopulation[1]} people: barley, cattle, pigs and sheep.";
                case SettlementStage.EstablishedVillage: return $"At {Agriculture.StagePopulation[2]} people (town): flax, olives and grapes.";
                case SettlementStage.Town: return $"At {Agriculture.StagePopulation[3]} people (prosperous city): horse breeding and +{FoodSupply.CityBonus}% field yields.";
                default: return "Everything is open. Wine and oil exports come with trade.";
            }
        }

        /// <summary>GUI rect (top-left origin, scaled) to an Input rect (bottom-left origin, pixels).</summary>
        private static Rect ToScreen(Rect r, Rect safe, float scale) =>
            new Rect(safe.x + r.x * scale, Screen.height - (Screen.height - safe.yMax) - r.yMax * scale, r.width * scale, r.height * scale);
    }
}
