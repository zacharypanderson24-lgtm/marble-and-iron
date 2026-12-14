using System.Collections.Generic;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Screen areas covered by on-screen controls. A press that starts inside one belongs to the control,
    /// so the camera ignores it. Rects are in Input coordinates (pixels, origin bottom left).
    /// </summary>
    public static class PointerBlock
    {
        private static readonly Dictionary<object, Rect> Areas = new Dictionary<object, Rect>();

        public static void Set(object owner, Rect screenRect) => Areas[owner] = screenRect;
        public static void Clear(object owner) => Areas.Remove(owner);

        public static bool Contains(Vector2 screenPosition)
        {
            foreach (var r in Areas.Values)
                if (r.Contains(screenPosition)) return true;
            return false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => Areas.Clear(); // for Enter Play Mode without a domain reload
    }
}
