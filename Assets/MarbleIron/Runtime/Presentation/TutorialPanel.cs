using System;
using MarbleIron.Sim;
using MarbleIron.Sim.Guide;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// The tutorial card (D46): one step of <see cref="Tutorial"/> at a time, on the right under Menu. It starts
    /// by itself the first time the player leaves the main menu, and again from Menu > Tutorial. Steps that ask
    /// for something in the world move on by themselves once it is done; the dock button a step needs pulses
    /// (<see cref="Hud.Hint"/>) and Show me opens it. Skip ends it, and the card folds down to a small button
    /// so it doesn't cover a phone screen. Mouse and touch alike: every control is a plain button.
    /// </summary>
    public sealed class TutorialPanel : MonoBehaviour
    {
        /// <summary>PlayerPrefs key: 1 once the tutorial was finished or skipped, so it doesn't start again by itself.</summary>
        public const string DoneKey = "MarbleIron.TutorialDone";

        [SerializeField] private GameBootstrap game;
        [SerializeField] private BuildTool buildTool;

        private readonly Tutorial _tutorial = new Tutorial();
        private bool _autoChecked, _folded;
        private World _practiceAskedOf;
        private GUIStyle _title, _small, _text, _button, _quiet;

        public Tutorial Tutorial => _tutorial;

        private World HomeWorld => game != null && game.Simulation != null ? game.Simulation.World : null;

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
            if (buildTool == null) buildTool = FindAnyObjectByType<BuildTool>();
        }

        private void Start()
        {
            if (game != null) game.WorldReplaced += OnWorldReplaced;
        }

        private void OnDestroy()
        {
            if (game != null) game.WorldReplaced -= OnWorldReplaced;
        }

        private void OnDisable()
        {
            PointerBlock.Clear(this);
            Hud.Hint = HudPanel.None;
        }

        private void OnWorldReplaced(Simulation sim) => _tutorial.Rebase(sim.World);

        /// <summary>Starts the tutorial from the first step (Menu > Tutorial).</summary>
        public void Begin()
        {
            _autoChecked = true;
            _folded = false;
            _tutorial.Start(HomeWorld);
        }

        private void End(bool skipped)
        {
            if (skipped) _tutorial.Stop();
            Hud.Hint = HudPanel.None;
            PointerBlock.Clear(this);
            PlayerPrefs.SetInt(DoneKey, 1);
            PlayerPrefs.Save();
        }

        private void Update()
        {
            var world = HomeWorld;
            if (world == null) return;
            // The first time the player leaves the main menu, start unless they finished or skipped it before.
            if (!_autoChecked && !MainMenu.AnyOpen)
            {
                _autoChecked = true;
                if (PlayerPrefs.GetInt(DoneKey, 0) == 0) Begin();
            }
            if (!_tutorial.Active) { Hud.Hint = HudPanel.None; return; }

            // The raid goes to a practice town close to home (D46), put on the map when the step needs it.
            // Once per world: the command waits for the next day, so don't queue it again every frame meanwhile.
            if (_tutorial.NeedsPracticeTown(world) && _practiceAskedOf != world)
            {
                _practiceAskedOf = world;
                game.Simulation.Submit(new PlacePracticeTownCommand());
            }

            string open = Hud.Open != HudPanel.None ? Hud.Open.ToString() : null;
            if (_tutorial.Update(world, open)) _folded = false;   // a new step unfolds the card
            if (!_tutorial.Active) { End(false); return; }

            var step = _tutorial.Current;
            Hud.Hint = PanelOf(step) is HudPanel p && !Hud.IsOpen(p) && !(buildTool != null && buildTool.Busy && p == HudPanel.Build)
                ? p : HudPanel.None;
        }

        private static HudPanel? PanelOf(TutorialStep step) =>
            step.Window != null && Enum.TryParse(step.Window, out HudPanel p) ? p : (HudPanel?)null;

        private void EnsureStyles()
        {
            if (_title != null) return;
            _title = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold, wordWrap = true };
            _title.normal.textColor = new Color(0.96f, 0.9f, 0.76f);
            _small = new GUIStyle(GUI.skin.label) { fontSize = 13 };
            _small.normal.textColor = new Color(0.8f, 0.8f, 0.8f);
            _text = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true };
            _text.normal.textColor = Color.white;
            _button = new GUIStyle(GUI.skin.button) { fontSize = 15, fontStyle = FontStyle.Bold };
            _quiet = new GUIStyle(GUI.skin.button) { fontSize = 13 };
        }

        private void OnGUI()
        {
            var world = HomeWorld;
            // Shown in battle too: the battle step explains the orders. Fold it if it covers the field.
            if (world == null || !_tutorial.Active || MainMenu.AnyOpen) { PointerBlock.Clear(this); return; }
            EnsureStyles();
            GUI.depth = -5;   // above the windows, below the main menu
            float scale = Hud.Scale;
            var size = Hud.Begin(scale);
            var step = _tutorial.Current;
            string body = Tutorial.TextFor(step, world);
            const float Pad = 10f, ButtonH = 44f;
            string counter = $"Tutorial {_tutorial.Index + 1} of {_tutorial.Count}";

            if (_folded)
            {
                var chip = new Rect(size.x - 170f - Hud.Margin, Hud.TopRow, 170f, ButtonH);
                PointerBlock.Set(this, Hud.ToScreen(chip, scale));
                GUI.color = Hud.HintColour;
                if (GUI.Button(chip, counter, _quiet)) _folded = false;
                GUI.color = Color.white;
                return;
            }

            float w = Mathf.Min(340f, size.x - 2 * Hud.Margin), iw = w - 2 * Pad;
            float titleH = _title.CalcHeight(new GUIContent(step.Title), iw - 40f);
            float textH = _text.CalcHeight(new GUIContent(body), iw);
            bool waits = step.Goal != TutorialGoal.Next;
            float h = Pad + 18f + titleH + 6f + textH + (waits ? 24f : 0f) + 8f + ButtonH + Pad;
            var card = new Rect(size.x - w - Hud.Margin, Hud.TopRow, w, h);
            PointerBlock.Set(this, Hud.ToScreen(card, scale));
            Hud.Panel(card);
            Hud.Panel(card);

            float x = card.x + Pad, y = card.y + Pad;
            GUI.Label(new Rect(x, y - 2f, iw - 40f, 18f), counter, _small);
            if (GUI.Button(new Rect(card.xMax - Pad - 36f, y - 2f, 36f, 30f), "–", _quiet)) _folded = true;
            y += 18f;
            GUI.Label(new Rect(x, y, iw - 40f, titleH), step.Title, _title);
            y += titleH + 6f;
            GUI.Label(new Rect(x, y, iw, textH), body, _text);
            y += textH;
            if (waits)
            {
                GUI.Label(new Rect(x, y + 2f, iw, 20f), "This moves on by itself once it's done.", _small);
                y += 24f;
            }
            y += 8f;

            float bw = (iw - Pad) * 0.5f;
            if (GUI.Button(new Rect(x, y, bw, ButtonH), "Skip tutorial", _quiet)) { End(true); return; }
            var right = new Rect(x + bw + Pad, y, bw, ButtonH);
            if (step.Goal == TutorialGoal.Next)
            {
                bool last = _tutorial.Index == _tutorial.Count - 1;
                if (GUI.Button(right, last ? "Finish" : "Next", _button))
                {
                    _tutorial.Next(world);
                    if (!_tutorial.Active) End(false);
                }
            }
            else if (PanelOf(step) is HudPanel panel && !(panel == HudPanel.Build && buildTool != null && buildTool.Busy))
            {
                if (GUI.Button(right, "Show me", _button)) ShowMe(step, panel);
            }
        }

        /// <summary>Opens what the step needs: the Build window at its group, or the dock window it names.</summary>
        private void ShowMe(TutorialStep step, HudPanel panel)
        {
            if (step.BuildGroup != null && buildTool != null && buildTool.ShowGroup(step.BuildGroup)) return;
            buildTool?.Cancel();
            Hud.Show(panel);
        }
    }
}
