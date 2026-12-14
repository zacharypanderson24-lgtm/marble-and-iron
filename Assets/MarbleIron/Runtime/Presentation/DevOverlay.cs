using MarbleIron.Sim;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Developer overlay: date, speed buttons and tick timing. A dev tool until the mobile HUD
    /// (work package 1.10) replaces it; buttons are sized for touch.
    /// </summary>
    public sealed class DevOverlay : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;
        [SerializeField] private TerrainView terrain;
        private CameraController _camera;

        private static readonly string[] SpeedLabels = { "||", ">", ">>", ">>>" };
        private GUIStyle _label, _button;
        private float _fps;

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
        }

        private void OnGUI()
        {
            if (game == null || game.Simulation == null) return;
            float scale = Mathf.Max(1f, Screen.dpi / 160f);
            if (_label == null)
            {
                _label = new GUIStyle(GUI.skin.label) { fontSize = 14 };
                _label.normal.textColor = Color.white;
                _button = new GUIStyle(GUI.skin.button) { fontSize = 16 };
            }
            var safe = Screen.safeArea;
            GUI.matrix = Matrix4x4.TRS(new Vector3(safe.x + 8, Screen.height - safe.yMax + 8, 0), Quaternion.identity, Vector3.one * scale);

            if (_camera == null) _camera = FindAnyObjectByType<CameraController>();
            float boxHeight = terrain != null ? (_camera != null ? 188 : 142) : 96;
            // Tell the camera this area belongs to the buttons (Input coordinates: origin bottom left).
            float top = Screen.height - safe.yMax + 8;
            PointerBlock.Set(this, new Rect(safe.x + 8, Screen.height - top - boxHeight * scale, 260 * scale, boxHeight * scale));

            var world = game.Simulation.World;
            GUI.Box(new Rect(0, 0, 260, boxHeight), GUIContent.none);
            GUI.Label(new Rect(8, 4, 250, 22), world.Date.ToString(), _label);
            GUI.Label(new Rect(8, 24, 250, 22), $"{_fps:F0} fps · tick {game.AverageTickMs:F2} ms", _label);
            for (int i = 0; i < SpeedLabels.Length; i++)
            {
                var speed = (GameSpeed)i;
                bool on = game.Clock.Speed == speed;
                GUI.color = on ? new Color(1f, 0.85f, 0.4f) : Color.white;
                if (GUI.Button(new Rect(8 + i * 62, 50, 56, 40), SpeedLabels[i], _button)) game.Clock.Speed = speed;
            }
            GUI.color = Color.white;
            if (terrain != null && terrain.Map != null)
            {
                if (GUI.Button(new Rect(8, 96, 118, 40), "Start site", _button)) terrain.FrameStartSite();
                if (GUI.Button(new Rect(132, 96, 118, 40), "Whole map", _button)) terrain.FrameWholeMap();
                if (_camera != null)
                {
                    // Four preset views (D5). Keyboard: Q and E.
                    if (GUI.Button(new Rect(8, 142, 118, 40), "< Turn", _button)) _camera.Turn(-1);
                    if (GUI.Button(new Rect(132, 142, 118, 40), "Turn >", _button)) _camera.Turn(1);
                }
            }
        }
    }
}
