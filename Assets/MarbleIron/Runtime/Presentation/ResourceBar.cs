using MarbleIron.Sim.Economy;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Top-centre strip with the settlement's stores of the seven dug resources (D27): a colour swatch,
    /// the amount, and what mines and quarries brought in on the last day. A Deposits button shows where
    /// stone, marble, clay and salt lie (ore stays hidden in the mountains). A dev-style IMGUI bar until the
    /// mobile HUD (1.10); sized for touch. Food has its own readout.
    /// </summary>
    public sealed class ResourceBar : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;

        private const float Cell = 92, Height = 52, ButtonWidth = 96;
        private GUIStyle _amount, _rate, _button;
        private Texture2D _white;

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
        }

        private void OnDisable() => PointerBlock.Clear(this);

        private void OnGUI()
        {
            var world = game != null && game.Simulation != null ? game.Simulation.World : null;
            if (world == null) return;
            if (_amount == null)
            {
                _amount = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperLeft };
                _amount.normal.textColor = Color.white;
                _rate = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.UpperLeft };
                _rate.normal.textColor = new Color(0.75f, 0.9f, 0.7f);
                _button = new GUIStyle(GUI.skin.button) { fontSize = 14 };
                _white = Texture2D.whiteTexture;
            }

            float scale = Mathf.Max(1f, Screen.dpi / 160f);
            var kinds = ResourceKinds.Extracted;
            float width = kinds.Count * Cell + ButtonWidth + 16;
            // Shrink to fit narrow phone screens.
            var safe = Screen.safeArea;
            scale = Mathf.Min(scale, (safe.width - 16) / width);
            float left = safe.x + (safe.width - width * scale) / 2, top = Screen.height - safe.yMax + 6;
            GUI.matrix = Matrix4x4.TRS(new Vector3(left, top, 0), Quaternion.identity, Vector3.one * scale);
            PointerBlock.Set(this, new Rect(left, Screen.height - top - Height * scale, width * scale, Height * scale));

            GUI.Box(new Rect(0, 0, width, Height), GUIContent.none);
            var stock = world.Stockpile;
            for (int i = 0; i < kinds.Count; i++)
            {
                var k = kinds[i];
                float x = 8 + i * Cell;
                GUI.color = DepositsView.ColorFor(k);
                GUI.DrawTexture(new Rect(x, 8, 10, 36), _white);
                GUI.color = Color.white;
                GUI.Label(new Rect(x + 14, 2, Cell - 16, 20), ResourceKinds.Name(k), _rate);
                GUI.Label(new Rect(x + 14, 16, Cell - 16, 22), Format(stock.Amount(k)), _amount);
                int today = world.Extraction != null ? world.Extraction.LastDayOutput(k) : 0;
                if (today > 0) GUI.Label(new Rect(x + 14, 34, Cell - 16, 18), "+" + today + "/day", _rate);
            }
            float bx = 8 + kinds.Count * Cell;
            GUI.color = DepositsView.Toggled ? new Color(1f, 0.85f, 0.4f) : Color.white;
            if (GUI.Button(new Rect(bx, 6, ButtonWidth, Height - 12), "Deposits", _button)) DepositsView.Toggled = !DepositsView.Toggled;
            GUI.color = Color.white;
        }

        private static string Format(int n) => n >= 100000 ? (n / 1000) + "k" : n >= 10000 ? (n / 1000f).ToString("0.0") + "k" : n.ToString();
    }
}
