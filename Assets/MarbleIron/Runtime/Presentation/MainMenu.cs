using MarbleIron.Sim;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// The main menu: shown at start and from the Menu button. New world with a random seed, or a typed
    /// seed to replay a map; Resume; Tutorial (D46). Pauses the clock while open. Dev-quality IMGUI until 1.10.
    /// </summary>
    public sealed class MainMenu : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;
        [SerializeField] private bool showOnStart = true;

        private bool _open, _firstTime = true;
        private GameSpeed _speedBefore = GameSpeed.Normal;
        private string _seedText = "";
        private string _error;
        private GUIStyle _title, _label, _button, _bigButton, _field, _errorStyle;

        public bool IsOpen => _open;

        /// <summary>True while any main menu is open, so other on-screen controls stand aside.</summary>
        public static bool AnyOpen { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => AnyOpen = false; // for Enter Play Mode without a domain reload

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
        }

        private void Start()
        {
            if (game != null) game.WorldReplaced += OnWorldReplaced;
            if (showOnStart) Open();
        }

        private void OnDestroy()
        {
            if (game != null) game.WorldReplaced -= OnWorldReplaced;
        }

        private void OnDisable()
        {
            PointerBlock.Clear(this);
            if (_open) AnyOpen = false;
        }

        public void Open()
        {
            _open = true;
            AnyOpen = true;
            if (game != null)
            {
                _speedBefore = game.Clock.Speed;
                game.Clock.Speed = GameSpeed.Paused;
            }
            _error = null;
            var tool = FindAnyObjectByType<BuildTool>();
            if (tool != null) tool.Cancel();
        }

        public void Close()
        {
            _open = false;
            AnyOpen = false;
            _firstTime = false;
            if (game != null) game.Clock.Speed = _speedBefore == GameSpeed.Paused ? GameSpeed.Normal : _speedBefore;
        }

        public void StartNewWorld(ulong seed = 0)
        {
            if (game == null) return;
            game.NewWorld(seed); // sets the clock to Normal
            _open = false;
            AnyOpen = false;
            _firstTime = false;
            _error = null;
        }

        private void OnWorldReplaced(Simulation sim)
        {
            var tool = FindAnyObjectByType<BuildTool>();
            if (tool != null) tool.Cancel();
            var trees = FindAnyObjectByType<TreesView>();
            if (trees != null) trees.Show(sim.World.Terrain);
            var terrain = FindAnyObjectByType<TerrainView>();
            if (terrain != null)
            {
                terrain.Show(sim.World.Terrain);
                terrain.FrameStartSite();
            }
        }

        private void EnsureStyles()
        {
            if (_title != null) return;
            _title = new GUIStyle(GUI.skin.label)
            {
                fontSize = 34, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(0.96f, 0.93f, 0.86f) }
            };
            _label = new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            _errorStyle = new GUIStyle(_label) { normal = { textColor = new Color(1f, 0.55f, 0.45f) } };
            _button = new GUIStyle(GUI.skin.button) { fontSize = 16 };
            _bigButton = new GUIStyle(GUI.skin.button) { fontSize = 18, fontStyle = FontStyle.Bold };
            _field = new GUIStyle(GUI.skin.textField) { fontSize = 18, alignment = TextAnchor.MiddleLeft };
        }

        private void OnGUI()
        {
            EnsureStyles();
            GUI.depth = -10;
            float scale = Mathf.Max(1f, Screen.dpi / 160f);
            Rect safe = Screen.safeArea;
            // GUI space has its origin top left; the safe area's top is Screen.height - yMax.
            float top = Screen.height - safe.yMax;
            GUI.matrix = Matrix4x4.TRS(new Vector3(safe.x, top, 0f), Quaternion.identity, new Vector3(scale, scale, 1f));
            float w = safe.width / scale, h = safe.height / scale;

            if (!_open)
            {
                var r = new Rect(w - 110f, Hud.Margin, 102f, 40f);   // top right of the HUD (D43)
                PointerBlock.Set(this, new Rect(safe.x + r.x * scale, safe.yMax - r.yMax * scale, r.width * scale, r.height * scale));
                if (GUI.Button(r, "Menu", _bigButton)) Open();
                return;
            }

            PointerBlock.Set(this, new Rect(0f, 0f, Screen.width, Screen.height));
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(-safe.x / scale, -top / scale, Screen.width / scale, Screen.height / scale), Texture2D.whiteTexture);
            GUI.color = old;

            float pw = Mathf.Min(420f, w - 24f), ph = 462f;
            var panel = new Rect((w - pw) * 0.5f, Mathf.Max(12f, (h - ph) * 0.5f), pw, ph);
            GUI.Box(panel, GUIContent.none);
            GUI.Box(panel, GUIContent.none);

            float x = panel.x + 16f, iw = pw - 32f, y = panel.y + 14f;
            GUI.Label(new Rect(x, y, iw, 48f), "Marble & Iron", _title); y += 52f;
            GUI.Label(new Rect(x, y, iw, 24f), $"Current world: seed {(game != null ? game.Seed : 0)}", _label); y += 32f;

            if (GUI.Button(new Rect(x, y, iw, 52f), "New world (random seed)", _bigButton)) StartNewWorld();
            y += 62f;

            GUI.Label(new Rect(x, y, iw, 24f), "Or type a seed to replay a map:", _label); y += 28f;
            string typed = GUI.TextField(new Rect(x, y, iw - 100f, 44f), _seedText, 19, _field);
            if (typed != _seedText) { _seedText = typed; _error = null; }   // the warning goes once they edit the seed
            if (GUI.Button(new Rect(x + iw - 92f, y, 92f, 44f), "Start", _button))
            {
                if (ulong.TryParse(_seedText.Trim(), out var s) && s > 0) StartNewWorld(s);
                else _error = "A seed is a whole number above 0";
            }
            y += 50f;
            if (!string.IsNullOrEmpty(_error)) GUI.Label(new Rect(x, y, iw, 24f), _error, _errorStyle);
            y += 30f;

            if (GUI.Button(new Rect(x, y, iw, 52f), _firstTime ? "Play this world" : "Resume", _bigButton)) Close();
            y += 62f;

            // The tutorial (D46): starts by itself the first time; this replays it in the current world.
            if (GUI.Button(new Rect(x, y, iw, 44f), "Tutorial", _button))
            {
                Close();
                var tutorial = FindAnyObjectByType<TutorialPanel>();
                if (tutorial != null) tutorial.Begin();
            }
        }
    }
}
