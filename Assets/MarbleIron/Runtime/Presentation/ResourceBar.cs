using MarbleIron.Sim.Economy;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Top-centre strip with the settlement's stores of lumber and planks (D29) and the seven dug resources (D27): a colour swatch,
    /// the amount, and what mines and quarries brought in on the last day. A Deposits button shows where
    /// stone, marble, clay and salt lie (ore stays hidden in the mountains). A dev-style IMGUI bar until the
    /// mobile HUD (1.10); sized for touch. Food has its own readout. Below it, how full each store is (D38).
    /// </summary>
    public sealed class ResourceBar : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;

        private const float Cell = 84, Height = 52, StoreHeight = 26, ButtonWidth = 96;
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
            var kinds = Shown;
            float width = kinds.Length * Cell + ButtonWidth + 16;
            // Shrink to fit narrow phone screens.
            var safe = Screen.safeArea;
            // Between the top-left column (dev box, food) and the right column of buttons (HudLayout);
            // on a screen too narrow for that, across the full width.
            float spanLeft = safe.x + HudLayout.LeftColumnRight * scale, spanRight = safe.xMax - HudLayout.RightColumnWidth * scale;
            if (spanRight - spanLeft < 400f) { spanLeft = safe.x + 8; spanRight = safe.xMax - 8; }
            scale = Mathf.Min(scale, (spanRight - spanLeft) / width);
            float left = spanLeft + (spanRight - spanLeft - width * scale) / 2, top = Screen.height - safe.yMax + 6;
            GUI.matrix = Matrix4x4.TRS(new Vector3(left, top, 0), Quaternion.identity, Vector3.one * scale);
            float total = world.Storage != null ? Height + StoreHeight : Height;
            PointerBlock.Set(this, new Rect(left, Screen.height - top - total * scale, width * scale, total * scale));

            GUI.Box(new Rect(0, 0, width, Height), GUIContent.none);
            var stock = world.Stockpile;
            for (int i = 0; i < kinds.Length; i++)
            {
                var k = kinds[i];
                float x = 8 + i * Cell;
                GUI.color = DepositsView.ColorFor(k);
                GUI.DrawTexture(new Rect(x, 8, 10, 36), _white);
                GUI.color = Color.white;
                GUI.Label(new Rect(x + 14, 2, Cell - 16, 20), ResourceKinds.Name(k), _rate);
                GUI.Label(new Rect(x + 14, 16, Cell - 16, 22), Format(stock.Amount(k)), _amount);
                int today = NetToday(world, k);
                if (today != 0) GUI.Label(new Rect(x + 14, 34, Cell - 16, 18), (today > 0 ? "+" : "") + today + "/day", _rate);
            }
            float bx = 8 + kinds.Length * Cell;
            GUI.color = DepositsView.Toggled ? new Color(1f, 0.85f, 0.4f) : Color.white;
            if (GUI.Button(new Rect(bx, 6, ButtonWidth, Height - 12), "Deposits", _button)) DepositsView.Toggled = !DepositsView.Toggled;
            GUI.color = Color.white;
            if (world.Storage != null) DrawStores(world.Storage, width);
        }

        /// <summary>A strip under the bar: how full each of the four stores is (D38), red when nearly full.</summary>
        private void DrawStores(Storage storage, float width)
        {
            GUI.Box(new Rect(0, Height, width, StoreHeight), GUIContent.none);
            float cell = (width - 16) / Storage.Kinds.Length;
            for (int i = 0; i < Storage.Kinds.Length; i++)
            {
                var s = Storage.Kinds[i];
                int used = storage.Used(s), cap = storage.Capacity(s);
                float x = 8 + i * cell, fill = cap > 0 ? Mathf.Clamp01((float)used / cap) : 1f;
                GUI.color = new Color(0, 0, 0, 0.5f);
                GUI.DrawTexture(new Rect(x, Height + 5, cell - 12, StoreHeight - 10), _white);
                GUI.color = fill >= 0.95f ? new Color(0.85f, 0.3f, 0.25f, 0.85f) : new Color(0.45f, 0.6f, 0.35f, 0.85f);
                GUI.DrawTexture(new Rect(x, Height + 5, (cell - 12) * fill, StoreHeight - 10), _white);
                GUI.color = Color.white;
                GUI.Label(new Rect(x + 6, Height + 4, cell - 18, StoreHeight - 8), $"{Storage.Name(s)}  {Format(used)} / {Format(cap)}", _rate);
            }
        }

        /// <summary>Wood first (D29), then metals (D30), then what mines and quarries dig.</summary>
        private static readonly ResourceKind[] Shown =
        {
            ResourceKind.Lumber, ResourceKind.Planks,
            ResourceKind.IronMetal, ResourceKind.CopperMetal, ResourceKind.GoldMetal,
            ResourceKind.Iron, ResourceKind.Copper, ResourceKind.Gold,
            ResourceKind.Stone, ResourceKind.Marble, ResourceKind.Clay, ResourceKind.Salt,
        };

        /// <summary>What came in yesterday less what workshops used up.</summary>
        private static int NetToday(MarbleIron.Sim.World world, ResourceKind k)
        {
            int n = 0;
            if (world.Extraction != null) n += world.Extraction.LastDayOutput(k);
            if (world.Forestry != null) n += world.Forestry.LastDayOutput(k);
            if (world.Workshops != null) n += world.Workshops.LastDayOutput(k) - world.Workshops.LastDayInput(k);
            return n;
        }

        private static string Format(int n) => n >= 100000 ? (n / 1000) + "k" : n >= 10000 ? (n / 1000f).ToString("0.0") + "k" : n.ToString();
    }
}
