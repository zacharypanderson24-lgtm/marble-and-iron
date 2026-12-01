using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// The fixed isometric view (D5: no rotation). An orthographic camera pitched 30° and turned 45°
    /// shows a square tile as a 2:1 diamond, the standard pixel-art isometric projection, so the terrain
    /// can be real 3D geometry with correct depth while still lining up with 64×32 tile art (D6).
    /// Pan, pinch and pixel-exact zoom steps arrive with work package 1.2.
    /// </summary>
    public static class IsoCamera
    {
        public const float Pitch = 30f, Yaw = 45f;
        private const float Distance = 200f;

        public static void ApplyFixedView(Transform t) => t.rotation = Quaternion.Euler(Pitch, Yaw, 0f);

        /// <summary>Points the camera at <paramref name="target"/> with the given orthographic half-height.</summary>
        public static void Frame(Camera cam, Vector3 target, float orthographicSize)
        {
            ApplyFixedView(cam.transform);
            cam.orthographic = true;
            cam.orthographicSize = orthographicSize;
            cam.transform.position = target - cam.transform.forward * Distance;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = Distance * 2f;
        }

        /// <summary>Orthographic size that fits a square map of <paramref name="tiles"/> tiles on screen.</summary>
        public static float FitMapSize(int tiles, float aspect)
        {
            float width = tiles * Mathf.Sqrt(2f);   // the diamond's width in world units
            float height = width * 0.5f + 6f;       // its height, plus room for hills
            return Mathf.Max(height * 0.5f, width * 0.5f / Mathf.Max(0.1f, aspect)) * 1.04f;
        }
    }
}
