using MarbleIron.Sim;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Food;
using MarbleIron.Sim.Terrain;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// While the zoning brush paints farmland or pasture (D28), a panel on the right picks the crop or herd.
    /// Crops and herds the settlement hasn't reached yet are shown greyed with the stage that opens them.
    /// Each button also says how well that crop or herd does on the tile under the pointer (climate and
    /// fertility), so the player can see which parts of the map favour which crop. Mouse and touch.
    /// </summary>
    public sealed class FarmZonePicker : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;
        [SerializeField] private ZoneTool zoneTool;

        private const float PanelWidth = 210f, Row = 46f, Pad = 6f;
        private GUIStyle _button, _title, _small;
        private TileCoord _lastHover;
        private bool _hasHover;

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
        }

        private void OnDisable() => PointerBlock.Clear(this);

        private void Update()
        {
            if (zoneTool == null) zoneTool = FindAnyObjectByType<ZoneTool>();
            if (zoneTool != null && zoneTool.TryHover(out var t)) { _lastHover = t; _hasHover = true; }
        }

        private void OnGUI()
        {
            var world = game != null && game.Simulation != null ? game.Simulation.World : null;
            bool show = world?.Food != null && zoneTool != null && zoneTool.Active && !MainMenu.AnyOpen
                && (zoneTool.Zone == ZoneKind.Farmland || zoneTool.Zone == ZoneKind.Pasture);
            if (!show) { PointerBlock.Clear(this); _hasHover = false; return; }
            float scale = Mathf.Max(1f, Screen.dpi / 160f);
            if (_button == null)
            {
                _button = new GUIStyle(GUI.skin.button) { fontSize = 15, richText = true, alignment = TextAnchor.MiddleLeft };
                _title = new GUIStyle(GUI.skin.label) { fontSize = 17, fontStyle = FontStyle.Bold };
                _title.normal.textColor = new Color(0.96f, 0.9f, 0.76f);
                _small = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true };
                _small.normal.textColor = new Color(0.85f, 0.85f, 0.85f);
            }
            var safe = Screen.safeArea;
            GUI.matrix = Matrix4x4.TRS(new Vector3(safe.x, Screen.height - safe.yMax, 0), Quaternion.identity, Vector3.one * scale);
            float w = safe.width / scale, hgt = safe.height / scale;

            var food = world.Food;
            bool crops = zoneTool.Zone == ZoneKind.Farmland;
            int count = crops ? Agriculture.Crops.Length : Agriculture.Animals.Length;
            float ph = 34 + count * (Row + Pad) + 40;
            var panel = new Rect(w - PanelWidth - 8, Mathf.Max(64f, (hgt - ph) * 0.4f), PanelWidth, ph);
            PointerBlock.Set(this, new Rect(safe.x + panel.x * scale, Screen.height - (Screen.height - safe.yMax) - panel.yMax * scale, panel.width * scale, panel.height * scale));
            GUI.Box(panel, GUIContent.none);
            GUI.Box(panel, GUIContent.none);
            GUI.Label(new Rect(panel.x + 10, panel.y + 6, panel.width - 20, 26), crops ? "Crop" : "Herd", _title);
            float y = panel.y + 34;
            var climate = food.Climate;
            bool hover = _hasHover && world.Terrain.InBounds(_lastHover.X, _lastHover.Y) && !world.Terrain.IsWater(_lastHover.X, _lastHover.Y);
            for (int i = 0; i < count; i++)
            {
                byte value; string name; SettlementStage opens; int suit;
                if (crops)
                {
                    var c = Agriculture.Crops[i];
                    value = (byte)c; name = Agriculture.Name(c); opens = Agriculture.Unlocks(c);
                    suit = hover ? climate.Suitability(c, _lastHover.X, _lastHover.Y) : -1;
                }
                else
                {
                    var a = Agriculture.Animals[i];
                    value = (byte)a; name = Agriculture.Name(a); opens = Agriculture.Unlocks(a);
                    suit = hover ? climate.Grazing(a, _lastHover.X, _lastHover.Y) : -1;
                }
                bool open = opens <= food.Stage;
                bool on = zoneTool.Choice == value;
                var r = new Rect(panel.x + 8, y, panel.width - 16, Row);
                GUI.enabled = open;
                GUI.color = on ? new Color(1f, 0.85f, 0.4f) : (Color)ColorFor(zoneTool.Zone, value) * 0.45f + Color.white * 0.55f;
                string detail = !open ? $"<size=11>  {Agriculture.StageName(opens)}</size>"
                    : suit >= 0 ? $"<size=12>  {Climate.Describe(suit)} {suit}%</size>" : "";
                if (GUI.Button(r, " " + name + detail, _button)) zoneTool.Choice = value;
                GUI.enabled = true;
                y += Row + Pad;
            }
            GUI.color = Color.white;
            GUI.Label(new Rect(panel.x + 10, y, panel.width - 20, 40),
                hover ? "Percent: expected yield on the tile under the pointer." : (crops ? "Within 16×16 of a farmhouse with a road." : "Within 16×16 of a livestock farm with a road."), _small);
        }

        // ---- Colours shared with the zone markers and the brush ----

        private static readonly Color32[] CropColors =
        {
            new Color32(226, 204, 96, 255),   // none (wheat)
            new Color32(226, 204, 96, 255),   // wheat
            new Color32(196, 170, 120, 255),  // barley
            new Color32(120, 190, 90, 255),   // vegetables
            new Color32(150, 92, 160, 255),   // grapes
            new Color32(128, 148, 78, 255),   // olives
            new Color32(120, 150, 220, 255),  // flax
        };
        public static readonly Color32 PastureColor = new Color32(140, 205, 185, 255);

        /// <summary>The marker colour for a farmland crop or pasture herd; other zones use <see cref="ZoneTool.ColorFor"/>.</summary>
        public static Color32 ColorFor(ZoneKind zone, byte choice) =>
            zone == ZoneKind.Farmland ? CropColors[Mathf.Clamp(choice, 0, CropColors.Length - 1)] : PastureColor;
    }
}
