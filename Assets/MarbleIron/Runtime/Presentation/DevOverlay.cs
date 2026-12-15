using MarbleIron.Sim;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// The time panel in the top left of the simplified HUD (D43): the date, the four speeds, and a View button
    /// that opens the camera shortcuts (start site, whole map, turn left or right). F3 shows frame and tick
    /// timing for development. Buttons are sized for touch.
    /// </summary>
    public sealed class DevOverlay : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;
        [SerializeField] private TerrainView terrain;
        private CameraController _camera;

        /// <summary>The panel's width in GUI units, so the key numbers can keep clear of it.</summary>
        public const float Width = 380f;
        private const float RowHeight = 40f;

        private static readonly string[] SpeedLabels = { "||", ">", ">>", ">>>" };
        private GUIStyle _label, _button, _small;
        private float _fps;
        private bool _view, _timing;

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
            if (terrain == null) terrain = FindAnyObjectByType<TerrainView>();
        }

        private void OnDisable() => PointerBlock.Clear(this);

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt > 0) _fps = _fps == 0 ? 1 / dt : _fps * 0.95f + (1 / dt) * 0.05f;
            if (Input.GetKeyDown(KeyCode.F3)) _timing = !_timing;
            if (Input.GetKeyDown(KeyCode.Space) && game != null && !MainMenu.AnyOpen)
                game.Clock.Speed = game.Clock.Speed == GameSpeed.Paused ? GameSpeed.Normal : GameSpeed.Paused;
        }

        private void OnGUI()
        {
            if (game == null || game.Simulation == null) return;
            var world = game.Simulation.World;
            if (MainMenu.AnyOpen || world.Battle != null) { OnDisable(); return; }   // the battle has its own speeds
            if (_label == null)
            {
                _label = new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.MiddleLeft };
                _label.normal.textColor = Color.white;
                _small = new GUIStyle(_label) { fontSize = 12 };
                _small.normal.textColor = new Color(0.82f, 0.82f, 0.82f);
                _button = new GUIStyle(GUI.skin.button) { fontSize = 15 };
            }
            float scale = Hud.Scale;
            Hud.Begin(scale);
            if (_camera == null) _camera = FindAnyObjectByType<CameraController>();
            bool canView = terrain != null && terrain.Map != null;
            if (Hud.Open != HudPanel.None) _view = false;   // the shortcuts fold away under an open window

            float rows = 1 + (_view && canView ? 1 : 0);
            float height = 8 + rows * (RowHeight + 6) + (_timing ? 20 : 0);
            var box = new Rect(Hud.Margin, Hud.Margin, Width, height);
            PointerBlock.Set(this, Hud.ToScreen(box, scale));
            Hud.Panel(box);

            float x = box.x + 8, y = box.y + 6;
            var date = world.Date;
            GUI.Label(new Rect(x, y - 2, 110, 22), $"Year {date.Year}", _label);
            GUI.Label(new Rect(x, y + 17, 110, 22), $"Month {date.Month}, day {date.DayOfMonth}", _small);
            x += 112;
            for (int i = 0; i < SpeedLabels.Length; i++)
            {
                var speed = (GameSpeed)i;
                GUI.color = game.Clock.Speed == speed ? Hud.Lit : Color.white;
                if (GUI.Button(new Rect(x, y, 42, RowHeight), SpeedLabels[i], _button)) game.Clock.Speed = speed;
                x += 46;
            }
            GUI.color = _view ? Hud.Lit : Color.white;
            if (canView && GUI.Button(new Rect(x + 4, y, box.xMax - x - 12, RowHeight), "View", _button)) _view = !_view;
            GUI.color = Color.white;
            y += RowHeight + 6;

            if (_view && canView)
            {
                // Camera shortcuts. Keyboard: Q and E turn (D5).
                float bw = (Width - 16 - 3 * 4) / 4f;
                x = box.x + 8;
                if (GUI.Button(new Rect(x, y, bw, RowHeight), "Start", _button)) terrain.FrameStartSite();
                if (GUI.Button(new Rect(x + bw + 4, y, bw, RowHeight), "Whole", _button)) terrain.FrameWholeMap();
                if (_camera != null)
                {
                    if (GUI.Button(new Rect(x + 2 * (bw + 4), y, bw, RowHeight), "< Turn", _button)) _camera.Turn(-1);
                    if (GUI.Button(new Rect(x + 3 * (bw + 4), y, bw, RowHeight), "Turn >", _button)) _camera.Turn(1);
                }
                y += RowHeight + 6;
            }
            if (_timing) GUI.Label(new Rect(box.x + 8, y - 2, Width - 16, 20), $"{_fps:F0} fps · tick {game.AverageTickMs:F2} ms · F3 hides", _small);
        }
    }
}
