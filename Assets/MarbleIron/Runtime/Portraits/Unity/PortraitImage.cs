using UnityEngine;
using UnityEngine.UI;

namespace MarbleIron.Portraits.Unity
{
    /// <summary>
    /// Shows a character portrait in a uGUI RawImage at an exact integer scale (×1, ×2, ×3...),
    /// so pixels stay crisp. The frame is drawn by the surrounding UI, not baked into the portrait.
    /// </summary>
    [RequireComponent(typeof(RawImage))]
    [DisallowMultipleComponent]
    public sealed class PortraitImage : MonoBehaviour
    {
        [Tooltip("Whole-number scale of the 48×48 portrait.")]
        [Min(1)] public int pixelScale = 3;

        [Tooltip("Preview seed used when no appearance has been assigned (edit mode and testing).")]
        public long previewSeed = 1;
        public string previewArchetype = "aristocrat";

        private RawImage _image;
        private CharacterAppearance _appearance;

        public CharacterAppearance Appearance => _appearance;

        private void Awake()
        {
            _image = GetComponent<RawImage>();
            ApplySize();
        }

        private void Start()
        {
            if (_appearance == null)
                Show(PortraitLibrary.Generator.Create((ulong)previewSeed, previewArchetype));
        }

        public void Show(CharacterAppearance appearance)
        {
            _appearance = appearance;
            if (_image == null) _image = GetComponent<RawImage>();
            _image.texture = PortraitLibrary.Cache.Get(appearance);
            _image.uvRect = new Rect(0, 0, 1, 1);
            ApplySize();
        }

        private void ApplySize()
        {
            if (_image == null) return;
            var size = PortraitComposer.Size * Mathf.Max(1, pixelScale);
            _image.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, size);
            _image.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, size);
        }

        private void OnValidate() => ApplySize();
    }
}
