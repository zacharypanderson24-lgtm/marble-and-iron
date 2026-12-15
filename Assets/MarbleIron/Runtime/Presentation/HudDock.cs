using MarbleIron.Sim.Economy;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// The simplified HUD's fixed parts (D43): three key numbers at the top (people, food and how long it
    /// lasts, gold; each opens its window) and the dock along the bottom, which opens every window: Build and
    /// Demolish, then Resources, People, Food, Army, Court, Trade and Map. Only one window is open at a time
    /// (<see cref="Hud"/>); Esc closes it. Mouse and touch alike: every control is a plain button.
    /// </summary>
    public sealed class HudDock : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;
        [SerializeField] private BuildTool buildTool;

        private static readonly (HudPanel panel, string label)[] Windows =
        {
            (HudPanel.Resources, "Resources"), (HudPanel.People, "People"), (HudPanel.Food, "Food"),
            (HudPanel.Army, "Army"), (HudPanel.Court, "Court"), (HudPanel.Trade, "Trade"), (HudPanel.Map, "Map"),
        };

        private const float ButtonWidth = 92f, ButtonHeight = 58f, Gap = 6f, StatHeight = 40f;
        private GUIStyle _button, _stat;
        private readonly object _topKey = new object();

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
            if (buildTool == null) buildTool = FindAnyObjectByType<BuildTool>();
        }

        private void OnDisable()
        {
            PointerBlock.Clear(this);
            PointerBlock.Clear(_topKey);
        }

        private void Update()
        {
            // Esc closes the open window. The Build window is BuildTool's: Esc there first puts the tool away.
            if (Input.GetKeyDown(KeyCode.Escape) && Hud.Open != HudPanel.None && Hud.Open != HudPanel.Build && !MainMenu.AnyOpen)
                Hud.Close();
            // Desktop shortcuts for the two tools: B opens Build, X (or Delete) starts demolishing.
            if (MainMenu.AnyOpen || game == null || game.Simulation == null || game.Simulation.World.Battle != null) return;
            if (Input.GetKeyDown(KeyCode.B))
            {
                buildTool?.Cancel();
                Hud.Toggle(HudPanel.Build);
            }
            else if ((Input.GetKeyDown(KeyCode.X) || Input.GetKeyDown(KeyCode.Delete)) && buildTool != null)
            {
                if (buildTool.Demolishing) buildTool.Cancel();
                else { Hud.Close(); buildTool.StartDemolish(); }
            }
        }

        private void OnGUI()
        {
            var world = game != null && game.Simulation != null ? game.Simulation.World : null;
            if (world == null || MainMenu.AnyOpen || world.Battle != null) { OnDisable(); return; }
            if (buildTool == null) buildTool = FindAnyObjectByType<BuildTool>();
            if (_button == null)
            {
                _button = new GUIStyle(GUI.skin.button) { fontSize = 15, wordWrap = true, richText = true };
                _stat = new GUIStyle(GUI.skin.button) { fontSize = 16, richText = true };
            }

            // The dock: count what it holds, then shrink to fit a narrow screen.
            int n = 2;
            foreach (var (panel, _) in Windows) if (Hud.IsProvided(panel)) n++;
            float wanted = n * (ButtonWidth + Gap) + Gap + 10f;
            float scale = Hud.Scale;
            scale = Mathf.Min(scale, Screen.safeArea.width / wanted);
            var size = Hud.Begin(scale);

            float dw = n * (ButtonWidth + Gap) + Gap + 10f;
            var dock = new Rect((size.x - dw) * 0.5f, size.y - Hud.DockSpace + 6f, dw, ButtonHeight + 2 * Gap);
            PointerBlock.Set(this, Hud.ToScreen(dock, scale));
            Hud.Panel(dock);
            float x = dock.x + Gap, y = dock.y + Gap;
            bool building = Hud.IsOpen(HudPanel.Build) || (buildTool != null && buildTool.Busy && !buildTool.Demolishing);
            if (DockButton(ref x, y, Input.mousePresent ? "Build\n<size=11>(B)</size>" : "Build", building, hint: HudPanel.Build))
            {
                if (building) { buildTool?.Cancel(); Hud.Close(); }
                else { buildTool?.Cancel(); Hud.Show(HudPanel.Build); }
            }
            bool demolishing = buildTool != null && buildTool.Demolishing;
            if (DockButton(ref x, y, Input.mousePresent ? "Demolish\n<size=11>(X)</size>" : "Demolish", demolishing, new Color(1f, 0.5f, 0.4f)))
            {
                if (demolishing) buildTool.Cancel();
                else if (buildTool != null) { Hud.Close(); buildTool.StartDemolish(); }
            }
            x += 10f;   // a gap between the tools and the windows
            foreach (var (panel, label) in Windows)
            {
                if (!Hud.IsProvided(panel)) continue;
                if (DockButton(ref x, y, label, Hud.IsOpen(panel), hint: panel))
                {
                    buildTool?.Cancel();
                    Hud.Toggle(panel);
                }
            }
            GUI.color = Color.white;

            DrawKeyNumbers(world, Hud.Scale);
        }

        private bool DockButton(ref float x, float y, string label, bool lit, Color? litColour = null, HudPanel hint = HudPanel.None)
        {
            GUI.color = lit ? litColour ?? Hud.Lit : hint != HudPanel.None && Hud.Hint == hint ? Hud.HintColour : Color.white;
            bool pressed = GUI.Button(new Rect(x, y, ButtonWidth, ButtonHeight), label, _button);
            x += ButtonWidth + Gap;
            return pressed;
        }

        /// <summary>People, food (and how many months it lasts) and gold, centred at the top. Each opens its window.</summary>
        private void DrawKeyNumbers(MarbleIron.Sim.World world, float scale)
        {
            var size = Hud.Begin(scale);
            var food = world.Food;
            int people = world.Population != null ? world.Population.Total : 0;
            int gold = world.Stockpile.Amount(ResourceKind.GoldMetal);
            string foodText = "Food —";
            if (food != null)
            {
                int months = food.MonthsOfFood;
                string colour = food.ShortLastMonth > 0 || months < 2 ? "#ff8a70" : months < 6 ? "#ffd070" : "#b8f0a0";
                foodText = $"Food <b>{Short(food.Total)}</b>" + (months >= 99 ? "" : $" <color={colour}>{months} mo</color>");
            }
            float pw = 128f, fw = 178f, gw = 118f, total = pw + fw + gw + 2 * Gap;
            // Centred, but clear of the time panel on the left and Menu on the right.
            float x = Mathf.Clamp((size.x - total) * 0.5f, DevOverlay.Width + 2 * Hud.Margin, Mathf.Max(DevOverlay.Width + 2 * Hud.Margin, size.x - 118f - total));
            float y = Hud.Margin;
            PointerBlock.Set(_topKey, Hud.ToScreen(new Rect(x, y, total, StatHeight), scale));
            GUI.color = Hud.IsOpen(HudPanel.People) ? Hud.Lit : Color.white;
            if (GUI.Button(new Rect(x, y, pw, StatHeight), $"People <b>{Short(people)}</b>", _stat)) Hud.Toggle(HudPanel.People);
            x += pw + Gap;
            GUI.color = Hud.IsOpen(HudPanel.Food) ? Hud.Lit : Color.white;
            if (GUI.Button(new Rect(x, y, fw, StatHeight), foodText, _stat)) Hud.Toggle(HudPanel.Food);
            x += fw + Gap;
            GUI.color = Hud.IsOpen(HudPanel.Resources) ? Hud.Lit : Color.white;
            if (GUI.Button(new Rect(x, y, gw, StatHeight), $"Gold <b>{Short(gold)}</b>", _stat)) Hud.Toggle(HudPanel.Resources);
            GUI.color = Color.white;
        }

        /// <summary>1,234 · 12.3k · 123k.</summary>
        public static string Short(int n) =>
            n >= 100000 ? (n / 1000) + "k" : n >= 10000 ? (n / 1000f).ToString("0.0") + "k" : n.ToString("N0");
    }
}
