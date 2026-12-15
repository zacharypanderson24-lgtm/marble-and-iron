using System.Collections.Generic;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>The panels the dock opens. Only one is open at a time.</summary>
    public enum HudPanel { None, Build, Resources, People, Food, Army, Court, Trade, Map }

    /// <summary>
    /// The shared layout of the simplified HUD (D43): a slim top row (time and speed on the left, three key
    /// numbers in the middle, Menu on the right), one dock along the bottom, and at most one window open
    /// between them. Windows ask here whether they are open and where they go, so nothing overlaps.
    /// All sizes are GUI units: pixels divided by <see cref="Scale"/>, origin at the safe area's top left.
    /// </summary>
    public static class Hud
    {
        /// <summary>Height kept free at the top for the time, the key numbers and Menu.</summary>
        public const float TopRow = 62f;
        /// <summary>Height of the dock along the bottom, with its margin.</summary>
        public const float DockSpace = 86f;
        public const float Margin = 8f;

        public static readonly Color Lit = new Color(1f, 0.85f, 0.4f);

        public static HudPanel Open { get; private set; }

        /// <summary>The dock button the tutorial points at (D46), which pulses; None for none.</summary>
        public static HudPanel Hint { get; set; }

        /// <summary>The hint colour for this frame: a slow pulse between white and <see cref="Lit"/>.</summary>
        public static Color HintColour => Color.Lerp(Color.white, new Color(0.55f, 1f, 0.55f), 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5f));

        private static readonly HashSet<HudPanel> Provided = new HashSet<HudPanel>();

        /// <summary>Opens <paramref name="panel"/> (closing whatever else was open), or closes it if it was open.</summary>
        public static void Toggle(HudPanel panel) => Show(Open == panel ? HudPanel.None : panel);

        public static void Show(HudPanel panel) => Open = panel;

        public static void Close() => Open = HudPanel.None;

        public static bool IsOpen(HudPanel panel) => Open == panel && panel != HudPanel.None;

        /// <summary>A window says it exists, so the dock shows its button.</summary>
        public static void Provide(HudPanel panel) => Provided.Add(panel);
        public static void Withdraw(HudPanel panel) { Provided.Remove(panel); if (Open == panel) Open = HudPanel.None; }
        public static bool IsProvided(HudPanel panel) => Provided.Contains(panel);

        /// <summary>GUI units per pixel's inverse: 1 on a desktop monitor, about 2.5 on a phone.</summary>
        public static float Scale => Mathf.Max(1f, Screen.dpi / 160f);

        /// <summary>Puts GUI space at the safe area's top left, at <see cref="Scale"/>; returns its size in GUI units.</summary>
        public static Vector2 Begin(float scale)
        {
            var safe = Screen.safeArea;
            GUI.matrix = Matrix4x4.TRS(new Vector3(safe.x, Screen.height - safe.yMax, 0), Quaternion.identity, Vector3.one * scale);
            return new Vector2(safe.width / scale, safe.height / scale);
        }

        /// <summary>A GUI-space rect (from <see cref="Begin"/>) as Input coordinates, for <see cref="PointerBlock"/>.</summary>
        public static Rect ToScreen(Rect gui, float scale)
        {
            var safe = Screen.safeArea;
            return new Rect(safe.x + gui.x * scale, safe.yMax - gui.yMax * scale, gui.width * scale, gui.height * scale);
        }

        /// <summary>
        /// Where a window goes: centred between the top row and the dock, at most
        /// <paramref name="maxWidth"/> × <paramref name="maxHeight"/>, never under either.
        /// </summary>
        public static Rect Window(Vector2 size, float maxWidth, float maxHeight)
        {
            float pw = Mathf.Min(maxWidth, size.x - 2 * Margin);
            float room = size.y - TopRow - DockSpace - Margin;
            float ph = Mathf.Max(160f, Mathf.Min(maxHeight, room));
            return new Rect((size.x - pw) * 0.5f, TopRow, pw, ph);
        }

        /// <summary>The area for a full-size window (the world map): everything between the top row and the dock.</summary>
        public static Rect Full(Vector2 size) =>
            new Rect(4f, TopRow, size.x - 8f, Mathf.Max(160f, size.y - TopRow - DockSpace - 4f));

        /// <summary>A dark panel (two boxes: the default skin's box is very light).</summary>
        public static void Panel(Rect r)
        {
            GUI.Box(r, GUIContent.none);
            GUI.Box(r, GUIContent.none);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() { Open = HudPanel.None; Hint = HudPanel.None; Provided.Clear(); }
    }
}
