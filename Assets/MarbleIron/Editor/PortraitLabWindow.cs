using MarbleIron.Portraits;
using MarbleIron.Portraits.Unity;
using UnityEditor;
using UnityEngine;

namespace MarbleIron.Editor
{
    /// <summary>
    /// Development tool for checking portrait combinations: a grid of generated characters,
    /// role changes and aging for the same seeds, and the V63 golden parity check.
    /// Menu: Marble &amp; Iron → Portrait Lab.
    /// </summary>
    public sealed class PortraitLabWindow : EditorWindow
    {
        private static readonly string[] RoleOptions = { "(random)", "aristocrat", "military", "merchant", "religious", "diplomat" };
        private static readonly string[] AgeOptions = { "(random)", "young", "adult", "middle_aged", "elderly", "venerable" };

        private int _firstSeed = 1;
        private int _columns = 8;
        private int _rows = 4;
        private int _scale = 2;
        private int _role;
        private int _age;
        private bool _randomizeEyes;
        private Vector2 _scroll;
        private string _parity = "Not run yet.";
        private CharacterAppearance _selected;

        [MenuItem("Marble & Iron/Portrait Lab")]
        public static void Open() => GetWindow<PortraitLabWindow>("Portrait Lab");

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Generated characters", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                _firstSeed = EditorGUILayout.IntField("First seed", _firstSeed);
                if (GUILayout.Button("◀", GUILayout.Width(28))) _firstSeed = Mathf.Max(1, _firstSeed - _columns * _rows);
                if (GUILayout.Button("▶", GUILayout.Width(28))) _firstSeed += _columns * _rows;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                _role = EditorGUILayout.Popup("Role", _role, RoleOptions);
                _age = EditorGUILayout.Popup("Age stage", _age, AgeOptions);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                _columns = EditorGUILayout.IntSlider("Columns", _columns, 1, 16);
                _rows = EditorGUILayout.IntSlider("Rows", _rows, 1, 16);
                _scale = EditorGUILayout.IntSlider("Scale", _scale, 1, 6);
            }
            _randomizeEyes = EditorGUILayout.Toggle(new GUIContent("Randomize eyes (not V63)", "V63 keeps the default eyes; pending design decision."), _randomizeEyes);

            var gen = new AppearanceGenerator(PortraitLibrary.Data) { RandomizeEyes = _randomizeEyes };
            string role = _role == 0 ? null : RoleOptions[_role];
            string age = _age == 0 ? null : AgeOptions[_age];

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            int size = PortraitComposer.Size * _scale;
            for (int r = 0; r < _rows; r++)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    for (int c = 0; c < _columns; c++)
                    {
                        ulong seed = (ulong)(_firstSeed + r * _columns + c);
                        var appearance = gen.Create(seed, role, age);
                        var rect = GUILayoutUtility.GetRect(size + 4, size + 4, GUILayout.Width(size + 4), GUILayout.Height(size + 4));
                        var inner = new Rect(rect.x + 2, rect.y + 2, size, size);
                        EditorGUI.DrawRect(rect, new Color32(0x30, 0x24, 0x2a, 255));
                        EditorGUI.DrawRect(inner, new Color32(0x4c, 0x51, 0x6e, 255));
                        GUI.DrawTexture(inner, PortraitLibrary.Cache.Get(appearance), ScaleMode.StretchToFill, true);
                        if (Event.current.type == EventType.MouseDown && rect.Contains(Event.current.mousePosition))
                        {
                            _selected = appearance;
                            Repaint();
                        }
                    }
                }
            }
            EditorGUILayout.EndScrollView();

            if (_selected != null) DrawSelected(gen);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("V63 parity", EditorStyles.boldLabel);
            if (GUILayout.Button("Compare with V63 goldens"))
            {
                var result = PortraitParityCheck.Run();
                _parity = result.ToString();
                if (result.Passed) Debug.Log("Marble & Iron: " + _parity); else Debug.LogError("Marble & Iron: " + _parity);
            }
            EditorGUILayout.HelpBox(_parity, MessageType.None);
        }

        private void DrawSelected(AppearanceGenerator gen)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField($"Seed {_selected.Seed}: same person across roles and ages", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                foreach (var role in new[] { "aristocrat", "military", "merchant", "religious", "diplomat" })
                {
                    var a = _selected.Clone();
                    gen.AssignRole(a, role, keepColor: false);
                    DrawSmall(a, role);
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                foreach (var stage in new[] { "young", "adult", "middle_aged", "elderly", "venerable" })
                {
                    var a = _selected.Clone();
                    a.Age = stage;
                    DrawSmall(a, stage);
                }
            }
            EditorGUILayout.SelectableLabel(_selected.ToV63Json(), EditorStyles.textArea, GUILayout.Height(80));
        }

        private void DrawSmall(CharacterAppearance a, string caption)
        {
            using (new EditorGUILayout.VerticalScope(GUILayout.Width(100)))
            {
                var rect = GUILayoutUtility.GetRect(96, 96, GUILayout.Width(96), GUILayout.Height(96));
                EditorGUI.DrawRect(rect, new Color32(0x4c, 0x51, 0x6e, 255));
                GUI.DrawTexture(rect, PortraitLibrary.Cache.Get(a), ScaleMode.StretchToFill, true);
                EditorGUILayout.LabelField(caption, EditorStyles.miniLabel);
            }
        }
    }
}
