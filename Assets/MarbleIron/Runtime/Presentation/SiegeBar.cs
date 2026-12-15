using MarbleIron.Sim;
using MarbleIron.Sim.Combat;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// While your town is besieged (D44), a strip under the HUD's top row says who besieges it, how many men they
    /// have, how long their food lasts, when they next storm the walls and how much ground they hold (drawn red on
    /// the map by <see cref="ControlView"/>), with a Sally out button. When a siege ends it says why until dismissed.
    /// </summary>
    public sealed class SiegeBar : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;
        private GUIStyle _label, _button;
        private string _dismissed;
        private string _refusal;
        private float _refusalUntil;

        private void Awake() { if (game == null) game = FindAnyObjectByType<GameBootstrap>(); }

        private void OnDisable() => PointerBlock.Clear(this);

        private void OnGUI()
        {
            var world = game != null && game.Simulation != null ? game.Simulation.World : null;
            var siege = world?.Siege;
            string ended = world?.LastSiegeEnded;
            bool showEnded = siege == null && !string.IsNullOrEmpty(ended) && ended != _dismissed;
            if (world == null || (siege == null && !showEnded) || world.Battle != null || game.Shown != world
                || WorldMapWindow.AnyOpen || MainMenu.AnyOpen) { PointerBlock.Clear(this); return; }
            if (_label == null)
            {
                _label = new GUIStyle(GUI.skin.label) { fontSize = 15, alignment = TextAnchor.MiddleLeft, richText = true, wordWrap = true };
                _label.normal.textColor = Color.white;
                _button = new GUIStyle(GUI.skin.button) { fontSize = 15 };
            }
            float scale = Mathf.Max(1f, Screen.dpi / 160f);
            var safe = Screen.safeArea;
            GUI.matrix = Matrix4x4.TRS(new Vector3(safe.x, Screen.height - safe.yMax, 0), Quaternion.identity, Vector3.one * scale);
            float w = safe.width / scale;
            float bw = Mathf.Min(720f, w - 16);
            var r = new Rect((w - bw) / 2, Hud.TopRow + 4, bw, 58);   // just under the HUD's top row (D43)
            PointerBlock.Set(this, new Rect(safe.x + r.x * scale, safe.yMax - r.yMax * scale, r.width * scale, r.height * scale));
            GUI.Box(r, GUIContent.none);
            GUI.Box(r, GUIContent.none);
            var text = new Rect(r.x + 12, r.y + 4, r.width - 150, 50);
            var button = new Rect(r.xMax - 130, r.y + 10, 120, 38);
            if (siege != null)
            {
                string line = $"<b><color=#ff7766>Besieged by {siege.EnemyName}</color></b>: {siege.Men:N0} men, food for {siege.SuppliesLeft} days, " +
                              $"next assault in {siege.NextAssaultIn} days. They hold {world.Control.EnemyCount:N0} tiles (red): nothing can be built or worked there.";
                if (_refusal != null && Time.unscaledTime < _refusalUntil) line = $"<color=#ffbb66>{_refusal}</color>";
                GUI.Label(text, line, _label);
                if (GUI.Button(button, "Sally out", _button))
                {
                    var result = game.Simulation.Submit(new SallyCommand());
                    if (!result.Accepted) { _refusal = result.Reason; _refusalUntil = Time.unscaledTime + 4f; }
                }
            }
            else
            {
                GUI.Label(text, $"<b>The siege is over.</b> {ended}", _label);
                if (GUI.Button(button, "OK", _button)) _dismissed = ended;
            }
            GUI.matrix = Matrix4x4.identity;
        }
    }
}
