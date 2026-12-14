using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// The isometric projection. An orthographic camera pitched <see cref="Pitch"/> and turned to one of four
    /// preset headings a quarter-turn apart (D5). The pitch is asin(83/128), so a tile shows as the 128×83
    /// diamond the building art was rendered at (D6, D19), and buildings are real 3D models seen from the
    /// same angle as their reference renders. <see cref="CameraController"/> moves the camera; this class
    /// only holds the maths.
    /// </summary>
    public static class IsoCamera
    {
        /// <summary>asin(83 / 128) in degrees: a 1×1 tile projects to a 128×83 diamond.</summary>
        public const float Pitch = 40.4208f;
        public const int ViewCount = 4;
        public const float Distance = 200f;

        /// <summary>Heading of preset view <paramref name="view"/> (any integer; wraps): 45°, 135°, 225°, 315°.</summary>
        public static float YawForView(int view) => 45f + 90f * (((view % ViewCount) + ViewCount) % ViewCount);

        public static Quaternion Rotation(float yaw) => Quaternion.Euler(Pitch, yaw, 0f);

        /// <summary>Points the camera at <paramref name="focus"/> from heading <paramref name="yaw"/> with the given orthographic half-height.</summary>
        public static void Place(Camera cam, Vector3 focus, float orthographicSize, float yaw)
        {
            var t = cam.transform;
            t.rotation = Rotation(yaw);
            cam.orthographic = true;
            cam.orthographicSize = orthographicSize;
            t.position = focus - t.forward * Distance;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = Distance * 2f;
        }

        /// <summary>Points the camera at <paramref name="target"/> from the first preset view.</summary>
        public static void Frame(Camera cam, Vector3 target, float orthographicSize) =>
            Place(cam, target, orthographicSize, YawForView(0));

        /// <summary>Orthographic size that fits a square map of <paramref name="tiles"/> tiles on screen, from any preset view.</summary>
        public static float FitMapSize(int tiles, float aspect)
        {
            float width = tiles * Mathf.Sqrt(2f);                             // the diamond's width in world units
            float height = width * Mathf.Sin(Pitch * Mathf.Deg2Rad) + 6f;   // its height, plus room for hills
            return Mathf.Max(height * 0.5f, width * 0.5f / Mathf.Max(0.1f, aspect)) * 1.04f;
        }
    }
}
