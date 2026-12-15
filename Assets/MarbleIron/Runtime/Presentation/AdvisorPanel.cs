using System;
using System.Collections.Generic;
using MarbleIron.Sim;
using MarbleIron.Sim.Guide;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// The advisor (D49): under the time panel, up to three lines saying what holds the town back, most pressing
    /// first (<see cref="Advisor"/>). Each line is a button that opens the window or Build group that fixes it, so
    /// the player never has to hunt through the menus. It folds to one small button, and steps aside while a window
    /// is open, a building is selected or a tool is in hand.
    /// </summary>
    public sealed class AdvisorPanel : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;
        [SerializeField] private BuildTool buildTool;
        [SerializeField] private BuildingPanel buildingPanel;

        private const float Width = 300f, LineHeight = 46f, Pad = 6f;
        private GUIStyle _head, _item, _urgent;
        private List<Advice> _advice = new List<Advice>();
        private float _nextRefresh;
        private bool _folded;

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
            if (buildTool == null) buildTool = FindAnyObjectByType<BuildTool>();
            if (buildingPanel == null) buildingPanel = FindAnyObjectByType<BuildingPanel>();
        }

        private void OnDisable() => PointerBlock.Clear(this);

        private void OnGUI()
        {
            var world = game != null && game.Simulation != null ? game.Simulation.World : null;
            if (buildTool == null) buildTool = FindAnyObjectByType<BuildTool>();
            if (buildingPanel == null) buildingPanel = FindAnyObjectByType<BuildingPanel>();
            bool hidden = world == null || MainMenu.AnyOpen || world.Battle != null || game.Visiting != null
                          || Hud.Open != HudPanel.None || (buildTool != null && buildTool.Busy)
                          || (buildingPanel != null && buildingPanel.Selected != null);
            if (hidden) { PointerBlock.Clear(this); return; }

            if (Time.unscaledTime >= _nextRefresh)
            {
                _advice = Advisor.For(world, 3);
                _nextRefresh = Time.unscaledTime + 1f;
            }
            if (_advice.Count == 0) { PointerBlock.Clear(this); return; }
            if (_head == null)
            {
                _head = new GUIStyle(GUI.skin.button) { fontSize = 13, alignment = TextAnchor.MiddleLeft };
                _item = new GUIStyle(GUI.skin.button) { fontSize = 13, wordWrap = true, alignment = TextAnchor.MiddleLeft };
                _urgent = new GUIStyle(_item);
                _urgent.normal.textColor = _urgent.hover.textColor = new Color(1f, 0.7f, 0.58f);
            }

            float scale = Hud.Scale;
            var size = Hud.Begin(scale);
            float w = Mathf.Min(Width, size.x - 2 * Hud.Margin);
            float headH = 28f;
            float h = _folded ? headH + 2 * Pad : headH + 3 * Pad + _advice.Count * (LineHeight + 4f) - 4f;
            var box = new Rect(Hud.Margin, Hud.TopRow + 4f, w, h);
            PointerBlock.Set(this, Hud.ToScreen(box, scale));
            Hud.Panel(box);
            float x = box.x + Pad, y = box.y + Pad, iw = w - 2 * Pad;
            bool anyUrgent = false;
            foreach (var a in _advice) anyUrgent |= a.Urgent;
            string head = _folded ? $"Advisor ({_advice.Count})  ▸" : "Advisor: tap a line to fix it  ▾";
            if (GUI.Button(new Rect(x, y, iw, headH), head, anyUrgent && _folded ? _urgent : _head)) _folded = !_folded;
            if (_folded) return;
            y += headH + Pad;
            foreach (var a in _advice)
            {
                if (GUI.Button(new Rect(x, y, iw, LineHeight), a.Text, a.Urgent ? _urgent : _item)) Follow(a);
                y += LineHeight + 4f;
            }
        }

        /// <summary>Opens the place where the advice is acted on.</summary>
        private void Follow(Advice a)
        {
            if (a.Window == "Build" && buildTool != null)
            {
                if (a.BuildGroup == null || !buildTool.ShowGroup(a.BuildGroup)) { buildTool.Cancel(); Hud.Show(HudPanel.Build); }
                return;
            }
            if (a.Window != null && Enum.TryParse(a.Window, out HudPanel panel) && Hud.IsProvided(panel))
            {
                buildTool?.Cancel();
                Hud.Show(panel);
            }
        }
    }
}
