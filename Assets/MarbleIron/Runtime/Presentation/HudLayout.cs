using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Where the on-screen controls sit, in GUI units (pixels ÷ the DPI scale), so they never cover each other:
    /// the dev box and food panel in the top-left column, a column of buttons on the right (Menu, Population,
    /// Army, Court, Map), the resource bar between the two, windows below the resource bar and above the build
    /// bar. Only one window is open at a time (<see cref="OpenWindow"/>): IMGUI hands a click to whichever
    /// script handles it first, not to the one drawn on top, so two overlapping windows swallow each other's
    /// clicks.
    /// </summary>
    public static class HudLayout
    {
        /// <summary>The left column (dev box, food panel): its right edge, with a margin.</summary>
        public const float LeftColumnRight = 8f + 260f + 8f;
        /// <summary>The right column of buttons.</summary>
        public const float ButtonWidth = 150f, ButtonHeight = 44f, ButtonStep = 50f, RightMargin = 8f;
        /// <summary>Width the right column takes, margins included.</summary>
        public const float RightColumnWidth = ButtonWidth + 2 * RightMargin;
        /// <summary>Below the resource bar and its store strip.</summary>
        public const float WindowTop = 96f;
        /// <summary>Kept clear at the bottom for the build bar and an open tab's items.</summary>
        public const float BottomClear = 124f;

        /// <summary>The right-column button in slot <paramref name="slot"/> (0 = top: Menu).</summary>
        public static Rect RightButton(float screenWidth, int slot) =>
            new Rect(screenWidth - RightMargin - ButtonWidth, 8f + slot * ButtonStep, ButtonWidth, ButtonHeight);

        public const int MenuSlot = 0, PopulationSlot = 1, ArmySlot = 2, CourtSlot = 3, MapSlot = 4;

        /// <summary>A window panel: at most <paramref name="maxWidth"/> × <paramref name="maxHeight"/>, centred in the space between the columns, under the resource bar and above the build bar.</summary>
        public static Rect Window(float w, float h, float maxWidth, float maxHeight)
        {
            float left = Mathf.Min(LeftColumnRight, w * 0.1f), right = w - RightColumnWidth;
            if (right - left < 300f) { left = 8f; right = w - 8f; }       // narrow phone: use the full width
            float pw = Mathf.Min(maxWidth, right - left);
            float ph = Mathf.Max(160f, Mathf.Min(maxHeight, h - WindowTop - BottomClear));
            return new Rect(left + (right - left - pw) * 0.5f, WindowTop, pw, ph);
        }

        /// <summary>The window that is open, or null. Opening one closes the others.</summary>
        public static object OpenWindow { get; private set; }

        public static bool IsOpen(object window) => OpenWindow != null && ReferenceEquals(OpenWindow, window);

        public static void SetOpen(object window, bool open)
        {
            if (open) OpenWindow = window;
            else if (IsOpen(window)) OpenWindow = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => OpenWindow = null;   // for Enter Play Mode without a domain reload
    }
}
