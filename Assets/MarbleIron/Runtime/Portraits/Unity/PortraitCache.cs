using System.Collections.Generic;
using UnityEngine;

namespace MarbleIron.Portraits.Unity
{
    /// <summary>
    /// LRU cache of composed portrait textures, keyed by everything that affects the pixels.
    /// Portraits are composed once and reused by every screen (character cards, appointments,
    /// army and diplomacy panels) instead of being recomposed each frame.
    /// 256 portraits × 9 KB ≈ 2.3 MB of texture memory.
    /// </summary>
    public sealed class PortraitCache
    {
        private readonly PortraitComposer _composer;
        private readonly int _capacity;
        private readonly Dictionary<string, LinkedListNode<Entry>> _map = new Dictionary<string, LinkedListNode<Entry>>();
        private readonly LinkedList<Entry> _lru = new LinkedList<Entry>();

        private struct Entry { public string Key; public Texture2D Texture; }

        public PortraitCache(PortraitComposer composer, int capacity)
        {
            _composer = composer;
            _capacity = Mathf.Max(1, capacity);
        }

        public int Count => _map.Count;

        /// <summary>Returns the cached texture for this appearance, composing it on first use.</summary>
        public Texture2D Get(CharacterAppearance appearance)
        {
            var normalized = _composer.Rules.Normalize(appearance);
            string key = normalized.RenderKey();
            if (_map.TryGetValue(key, out var node))
            {
                _lru.Remove(node);
                _lru.AddFirst(node);
                if (node.Value.Texture != null) return node.Value.Texture;
                _map.Remove(key);
                _lru.Remove(node);
            }

            var tex = PortraitTextures.ToTexture(_composer.Compose(normalized, PortraitRenderOptions.Game));
            tex.name = "Portrait " + key;
            _map[key] = _lru.AddFirst(new Entry { Key = key, Texture = tex });

            while (_map.Count > _capacity)
            {
                var last = _lru.Last;
                _lru.RemoveLast();
                _map.Remove(last.Value.Key);
                Destroy(last.Value.Texture);
            }
            return tex;
        }

        public void Clear()
        {
            foreach (var e in _lru) Destroy(e.Texture);
            _lru.Clear();
            _map.Clear();
        }

        private static void Destroy(Texture2D t)
        {
            if (t == null) return;
            if (Application.isPlaying) Object.Destroy(t); else Object.DestroyImmediate(t);
        }
    }
}
