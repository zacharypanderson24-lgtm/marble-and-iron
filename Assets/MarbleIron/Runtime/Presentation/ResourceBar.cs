using MarbleIron.Sim.Economy;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// The Resources window (D43), opened from the dock: every good the settlement holds, grouped (wood, metals
    /// and ore, stone and earth), with its amount and what it changed by yesterday (D27, D29, D30); how full each
    /// store is (D38); and the Show deposits switch (where stone, marble, clay and salt lie; ore stays hidden in
    /// the mountains). Food has its own window. Replaces the always-visible bar of counters.
    /// </summary>
    public sealed class ResourceBar : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;

        private static readonly (string title, ResourceKind[] kinds)[] Sections =
        {
            ("Wood", new[] { ResourceKind.Lumber, ResourceKind.Planks }),
            ("Metals and ore", new[] { ResourceKind.IronMetal, ResourceKind.CopperMetal, ResourceKind.GoldMetal, ResourceKind.Iron, ResourceKind.Copper, ResourceKind.Gold }),
            ("Stone and earth", new[] { ResourceKind.Stone, ResourceKind.Marble, ResourceKind.Clay, ResourceKind.Salt }),
            ("Household goods", new[] { ResourceKind.Pottery, ResourceKind.Cloth, ResourceKind.Wine, ResourceKind.OliveOil }),   // D47
        };

        private const float Row = 24f, StoreRow = 34f;
        private GUIStyle _title, _section, _label, _right, _button, _small;
        private Vector2 _scroll;

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
        }

        private void OnEnable() => Hud.Provide(HudPanel.Resources);

        private void OnDisable()
        {
            PointerBlock.Clear(this);
            Hud.Withdraw(HudPanel.Resources);
        }

        private void OnGUI()
        {
            var world = game != null && game.Simulation != null ? game.Simulation.World : null;
            if (world == null || !Hud.IsOpen(HudPanel.Resources) || MainMenu.AnyOpen || world.Battle != null) { PointerBlock.Clear(this); return; }
            if (_title == null)
            {
                _title = new GUIStyle(GUI.skin.label) { fontSize = 19, fontStyle = FontStyle.Bold };
                _title.normal.textColor = new Color(0.96f, 0.9f, 0.76f);
                _section = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold };
                _section.normal.textColor = new Color(0.8f, 0.68f, 0.45f);
                _label = new GUIStyle(GUI.skin.label) { fontSize = 15, richText = true };
                _label.normal.textColor = Color.white;
                _right = new GUIStyle(_label) { alignment = TextAnchor.UpperRight };
                _small = new GUIStyle(GUI.skin.label) { fontSize = 12 };
                _small.normal.textColor = new Color(0.85f, 0.85f, 0.85f);
                _button = new GUIStyle(GUI.skin.button) { fontSize = 15 };
            }
            float scale = Hud.Scale;
            var size = Hud.Begin(scale);
            int rows = 0;
            foreach (var s in Sections) rows += s.kinds.Length;
            float contentH = Sections.Length * 22f + rows * Row + (world.Storage != null ? 22f + Storage.Kinds.Length * StoreRow : 0f) + 50f;
            var panel = Hud.Window(size, 440f, 50f + contentH);
            PointerBlock.Set(this, Hud.ToScreen(panel, scale));
            Hud.Panel(panel);

            float x = panel.x + 14f, y = panel.y + 8f, iw = panel.width - 28f;
            GUI.Label(new Rect(x, y, iw - 50f, 28f), "Resources", _title);
            if (GUI.Button(new Rect(panel.xMax - 52f, panel.y + 8f, 44f, 34f), "X", _button)) { Hud.Close(); return; }
            y += 42f;

            var view = new Rect(x, y, iw, panel.yMax - y - 8f);
            bool scrolls = contentH > view.height;
            float w = scrolls ? iw - 18f : iw;
            _scroll = GUI.BeginScrollView(view, _scroll, new Rect(0, 0, w, contentH));
            float cy = 0f;
            var stock = world.Stockpile;
            foreach (var (title, kinds) in Sections)
            {
                GUI.Label(new Rect(0, cy, w, 20f), title.ToUpperInvariant(), _section);
                cy += 22f;
                foreach (var k in kinds)
                {
                    GUI.color = DepositsView.ColorFor(k);
                    GUI.DrawTexture(new Rect(0, cy + 4f, 10f, 15f), Texture2D.whiteTexture);
                    GUI.color = Color.white;
                    GUI.Label(new Rect(18f, cy, w * 0.5f, Row), ResourceKinds.Name(k), _label);
                    int today = NetToday(world, k);
                    string change = today == 0 ? "" : today > 0 ? $"  <color=#b8f0a0><size=12>+{today}/day</size></color>" : $"  <color=#ff9c80><size=12>{today}/day</size></color>";
                    GUI.Label(new Rect(w * 0.4f, cy, w * 0.6f, Row), HudDock.Short(stock.Amount(k)) + change, _right);
                    cy += Row;
                }
            }
            if (world.Storage != null)
            {
                GUI.Label(new Rect(0, cy, w, 20f), "STORES", _section);
                cy += 22f;
                foreach (var s in Storage.Kinds)
                {
                    int used = world.Storage.Used(s), cap = world.Storage.Capacity(s);
                    float fill = cap > 0 ? Mathf.Clamp01((float)used / cap) : 1f;
                    GUI.Label(new Rect(0, cy, w, 18f), $"{Storage.Name(s)}  {HudDock.Short(used)} / {HudDock.Short(cap)}", _small);
                    GUI.color = new Color(0, 0, 0, 0.5f);
                    GUI.DrawTexture(new Rect(0, cy + 18f, w, 10f), Texture2D.whiteTexture);
                    GUI.color = fill >= 0.95f ? new Color(0.85f, 0.3f, 0.25f, 0.9f) : new Color(0.45f, 0.6f, 0.35f, 0.9f);
                    GUI.DrawTexture(new Rect(0, cy + 18f, w * fill, 10f), Texture2D.whiteTexture);
                    GUI.color = Color.white;
                    cy += StoreRow;
                }
            }
            cy += 6f;
            GUI.color = DepositsView.Toggled ? Hud.Lit : Color.white;
            if (GUI.Button(new Rect(0, cy, 170f, 38f), DepositsView.Toggled ? "Hide deposits" : "Show deposits", _button)) DepositsView.Toggled = !DepositsView.Toggled;
            GUI.color = Color.white;
            GUI.EndScrollView();
        }

        /// <summary>What came in yesterday less what workshops used up.</summary>
        private static int NetToday(MarbleIron.Sim.World world, ResourceKind k)
        {
            int n = 0;
            if (world.Extraction != null) n += world.Extraction.LastDayOutput(k);
            if (world.Forestry != null) n += world.Forestry.LastDayOutput(k);
            if (world.Workshops != null) n += world.Workshops.LastDayOutput(k) - world.Workshops.LastDayInput(k);
            return n;
        }
    }
}
