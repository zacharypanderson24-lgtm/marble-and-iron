using MarbleIron.Sim.Geography;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// While another settlement's town is shown (from the world map's View town), a strip at the top says whose
    /// town it is and has Back to your city. The town is its generated street plan (the same one an expedition
    /// fights on); nothing can be built there. Small and self-contained so the UI overhaul can move it.
    /// </summary>
    public sealed class VisitBar : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;
        private GUIStyle _label, _button;

        private void Awake() { if (game == null) game = FindAnyObjectByType<GameBootstrap>(); }

        private void OnDisable() => PointerBlock.Clear(this);

        private void Update()
        {
            // Escape (or the Android back button) goes home too.
            if (game != null && game.Visiting != null && Input.GetKeyDown(KeyCode.Escape) && !WorldMapWindow.AnyOpen) game.EndVisit();
        }

        private void OnGUI()
        {
            var s = game != null ? game.VisitingSettlement : null;
            if (s == null || game.Simulation.World.Battle != null || WorldMapWindow.AnyOpen || MainMenu.AnyOpen) { PointerBlock.Clear(this); return; }
            if (_label == null)
            {
                _label = new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.MiddleLeft, richText = true };
                _label.normal.textColor = Color.white;
                _button = new GUIStyle(GUI.skin.button) { fontSize = 15 };
            }
            float scale = Mathf.Max(1f, Screen.dpi / 160f);
            var safe = Screen.safeArea;
            GUI.matrix = Matrix4x4.TRS(new Vector3(safe.x, Screen.height - safe.yMax, 0), Quaternion.identity, Vector3.one * scale);
            float w = safe.width / scale;
            float bw = Mathf.Min(560f, w - 16);
            var r = new Rect((w - bw) / 2, Hud.TopRow + 4, bw, 50);   // just under the HUD's top row (D43)
            PointerBlock.Set(this, new Rect(safe.x + r.x * scale, safe.yMax - r.yMax * scale, r.width * scale, r.height * scale));
            GUI.Box(r, GUIContent.none);
            GUI.Box(r, GUIContent.none);
            var p = game.Simulation.World.Politics;
            string rule = p == null ? "" : p.InPlayerRealm(s) ? " · in your realm" : s.IsIndependent ? " · free" : " · " + p.RealmName(p.RealmOf(s));
            GUI.Label(new Rect(r.x + 12, r.y + 4, r.width - 190, 42), $"<b>{s.Name}</b>, {MapSettlement.KindName(s.Kind).ToLowerInvariant()} of {s.Size:N0}{rule}", _label);
            if (GUI.Button(new Rect(r.xMax - 172, r.y + 6, 164, 38), "Back to your city", _button)) game.EndVisit();
            GUI.matrix = Matrix4x4.identity;
        }
    }
}
