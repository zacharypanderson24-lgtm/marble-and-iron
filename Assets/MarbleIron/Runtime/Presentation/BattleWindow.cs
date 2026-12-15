using MarbleIron.Sim;
using MarbleIron.Sim.Combat;
using MarbleIron.Sim.Military;
using MarbleIron.Sim.Terrain;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// The battle screen (D37), shown while a raid or siege is fought; the city's days stand still meanwhile.
    /// Top: what the battle is, men left on each side, time, speed (pause, 1×, 2×, 4×) and Withdraw. Left: your
    /// groups; tap one (or tap it on the map) to select it. Then choose an order and tap the map: Advance (go
    /// there, fighting on the way: rams batter the gate on the route, ladders and towers go over the wall),
    /// Defend (guard that spot and meet attackers who come near), Bombard (artillery shoots at a wall, gate,
    /// tower or group), Hold (stay and fight where you stand), Retreat. Tapping an enemy advances on it.
    /// When it is over, the result and Return to the city. Mouse and touch; dev-quality IMGUI until 1.10.
    /// </summary>
    public sealed class BattleWindow : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;
        [SerializeField] private Camera viewCamera;

        /// <summary>Battle steps a second at 1× (a step is about two seconds of fighting).</summary>
        public const float StepsPerSecond = 4f;
        private static readonly int[] Speeds = { 0, 1, 2, 4 };
        private static readonly string[] SpeedNames = { "Pause", "1×", "2×", "4×" };

        private CameraController _controller;
        private Battle _battle;
        private int _speed = 1;
        private float _accum;
        private OrderKind _mode = OrderKind.Advance;
        private Vector2 _scroll;
        private string _message;
        private float _messageUntil;
        private GUIStyle _title, _button, _label, _small, _bold, _list;
        private readonly object _topKey = new object(), _leftKey = new object(), _endKey = new object();

        private World World => game != null && game.Simulation != null ? game.Simulation.World : null;

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
            if (viewCamera == null) viewCamera = Camera.main;
        }

        private void OnDisable()
        {
            Unhook();
            PointerBlock.Clear(_topKey); PointerBlock.Clear(_leftKey); PointerBlock.Clear(_endKey);
        }

        private void Hook()
        {
            if (_controller == null && viewCamera != null) _controller = viewCamera.GetComponent<CameraController>();
            if (_controller != null) { _controller.Tapped -= OnTapped; _controller.Tapped += OnTapped; }
        }

        private void Unhook()
        {
            if (_controller != null) _controller.Tapped -= OnTapped;
        }

        private void Update()
        {
            var battle = World?.Battle;
            if (battle != _battle)
            {
                _battle = battle;
                BattleView.SelectedId = 0;
                _speed = 1;
                _accum = 0;
                _mode = OrderKind.Advance;
                if (battle != null) { Hook(); FirstSelection(); Say(battle.Kind == BattleKind.Raid ? (string.IsNullOrEmpty(battle.TargetName) ? "Raiders are coming!" : $"{battle.TargetName} raids the town!") + " Select a group, pick an order, tap the map."
                    : battle.Kind == BattleKind.Siege ? $"{battle.TargetName} storms the town! Hold the forum; whatever ground they reach, they keep."
                    : battle.Kind == BattleKind.Sally ? $"Sally! Take the besiegers' camp to break the siege. Select a group, pick an order, tap the map."
                    : (battle.Kind == BattleKind.Expedition ? $"Your army reaches {battle.TargetName}. Take the forum to conquer it. " : "") + "Select a group, pick an order, tap the map. Rams go for gates, ladders for walls.", 5f); }
                else { Unhook(); PointerBlock.Clear(_topKey); PointerBlock.Clear(_leftKey); PointerBlock.Clear(_endKey); }
            }
            if (battle == null || battle.Finished || Speeds[_speed] == 0) return;
            _accum += Time.unscaledDeltaTime * StepsPerSecond * Speeds[_speed];
            int n = 0;
            while (_accum >= 1f && n++ < 8) { battle.StepOnce(); _accum -= 1f; }
            if (_accum > 2f) _accum = 0f;   // don't try to catch up after a stall
        }

        private void FirstSelection()
        {
            foreach (var g in _battle.Groups) if (g.Side == _battle.PlayerSide && g.Active) { BattleView.SelectedId = g.Id; return; }
        }

        private void OnTapped(Vector2 screen, int button)
        {
            var b = _battle;
            var map = b?.Site.Terrain;
            if (b == null || b.Finished || map == null || PointerBlock.Contains(screen)) return;
            if (!GroundPick.ScreenToTile(viewCamera, map, screen, out var tile) || !b.InField(tile.X, tile.Y)) return;
            var there = b.GroupAt(tile.X, tile.Y);
            if (there != null && there.Side == b.PlayerSide && button == 0) { BattleView.SelectedId = there.Id; return; }
            var sel = BattleView.SelectedId != 0 ? b.Find(BattleView.SelectedId) : null;
            if (sel == null || !sel.Active) { Say("Select one of your groups first", 2f); return; }
            var order = there != null && there.Side != b.PlayerSide && _mode != OrderKind.Bombard ? OrderKind.Advance : _mode;
            if (order == OrderKind.Bombard && !Battle.IsArtillery(sel)) order = OrderKind.Advance;
            if (!b.Command(sel.Id, order, tile)) return;
            if (order == OrderKind.Advance && !b.CanReach(sel, tile))
                Say(sel.HasEngine && sel.Engine == SiegeEngine.Ram ? "A ram can't get there: it needs a gate, and can't cross ditches"
                    : "No way there for them: walls need ladders, a tower or a breach; gates need battering", 3f);
            else Say($"{sel.Name}: {OrderName(order)}", 1.5f);
        }

        private void OnGUI()
        {
            var b = _battle;
            if (b == null || MainMenu.AnyOpen) return;
            float scale = Mathf.Max(1f, Screen.dpi / 160f);
            if (_button == null)
            {
                _title = new GUIStyle(GUI.skin.label) { fontSize = 19, fontStyle = FontStyle.Bold };
                _title.normal.textColor = new Color(0.96f, 0.9f, 0.76f);
                _label = new GUIStyle(GUI.skin.label) { fontSize = 15, richText = true };
                _label.normal.textColor = Color.white;
                _bold = new GUIStyle(_label) { fontStyle = FontStyle.Bold };
                _small = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true, richText = true };
                _small.normal.textColor = new Color(0.85f, 0.85f, 0.85f);
                _button = new GUIStyle(GUI.skin.button) { fontSize = 15, wordWrap = true };
                _list = new GUIStyle(GUI.skin.button) { fontSize = 13, alignment = TextAnchor.MiddleLeft, richText = true, wordWrap = false };
            }
            var safe = Screen.safeArea;
            GUI.matrix = Matrix4x4.TRS(new Vector3(safe.x, Screen.height - safe.yMax, 0), Quaternion.identity, Vector3.one * scale);
            float w = safe.width / scale, h = safe.height / scale;

            DrawTop(b, w, safe, scale);
            DrawLabels(b, safe, scale);
            if (b.Finished) { DrawEnd(b, w, h, safe, scale); return; }
            PointerBlock.Clear(_endKey);
            DrawLeft(b, h, safe, scale);
        }

        private void DrawTop(Battle b, float w, Rect safe, float scale)
        {
            float tw = Mathf.Min(760f, w - 16f);
            var r = new Rect((w - tw) * 0.5f, 6, tw, 92);
            PointerBlock.Set(_topKey, ToScreen(r, safe, scale));
            GUI.Box(r, GUIContent.none); GUI.Box(r, GUIContent.none);
            string what = b.Kind switch
            {
                BattleKind.Raid => string.IsNullOrEmpty(b.TargetName) ? "Raid on your town: you defend" : $"{b.TargetName} raids your town: you defend",
                BattleKind.Expedition => $"Attack on {b.TargetName}: take the forum",
                BattleKind.Siege => $"{b.TargetName} storms the town: you defend",
                BattleKind.Sally => $"Sally against {b.TargetName}: take their camp",
                _ => "Siege exercise: you attack",
            };
            GUI.Label(new Rect(r.x + 10, r.y + 4, tw - 20, 26), what, _title);
            int you = b.MenLeft(b.PlayerSide), them = b.MenLeft(b.PlayerSide == Side.Attackers ? Side.Defenders : Side.Attackers);
            int secondsLeft = (Battle.StepLimit - b.Step) * 2;
            string heart = b.HeartHeld > 0 ? $"  ·  <color=#ffbb66>heart held {b.HeartHeld}/{Battle.HoldHeartSteps}</color>" : "";
            GUI.Label(new Rect(r.x + 10, r.y + 32, tw - 20, 22), $"Your men <b>{you}</b>  ·  enemy <b>{them}</b>  ·  {secondsLeft / 60}:{secondsLeft % 60:00} until the attackers must give up{heart}", _label);
            float bx = r.x + 10, by = r.y + 56;
            for (int i = 0; i < Speeds.Length; i++)
            {
                GUI.color = _speed == i ? new Color(1f, 0.85f, 0.4f) : Color.white;
                if (GUI.Button(new Rect(bx, by, 64, 30), SpeedNames[i], _button)) _speed = i;
                bx += 68;
            }
            GUI.color = Color.white;
            if (_message != null && Time.unscaledTime < _messageUntil) GUI.Label(new Rect(bx + 6, by + 4, tw - (bx - r.x) - 120, 24), _message, _small);
            if (!b.Finished && GUI.Button(new Rect(r.xMax - 110, by, 100, 30), "Withdraw", _button)) b.Concede();
        }

        private void DrawLeft(Battle b, float h, Rect safe, float scale)
        {
            float lw = 250f, top = 104f, lh = Mathf.Min(h - top - 70f, 520f);
            var r = new Rect(6, top, lw, lh);
            PointerBlock.Set(_leftKey, ToScreen(r, safe, scale));
            GUI.Box(r, GUIContent.none); GUI.Box(r, GUIContent.none);
            float x = r.x + 8, y = r.y + 6, iw = lw - 16;

            // Orders for the selected group.
            var sel = BattleView.SelectedId != 0 ? b.Find(BattleView.SelectedId) : null;
            GUI.Label(new Rect(x, y, iw, 22), sel != null ? sel.Name : "Your groups", _bold);
            y += 24;
            if (sel != null && sel.Active)
            {
                GUI.Label(new Rect(x, y, iw, 34), $"{sel.Strength}/{sel.StartStrength} men · morale {sel.Morale}{(sel.HasEngine ? " · " + SiegeEngines.Get(sel.Engine).Name.ToLowerInvariant() : "")}\n{OrderName(sel.Order)}{State(sel)}", _small);
                y += 36;
                float bw = (iw - 8) / 3f;
                OrderButton(new Rect(x, y, bw, 30), OrderKind.Advance, "Advance");
                OrderButton(new Rect(x + bw + 4, y, bw, 30), OrderKind.Defend, "Defend");
                GUI.enabled = Battle.IsArtillery(sel);
                OrderButton(new Rect(x + 2 * (bw + 4), y, bw, 30), OrderKind.Bombard, "Bombard");
                GUI.enabled = true;
                y += 34;
                if (GUI.Button(new Rect(x, y, (iw - 4) / 2f, 30), "Hold here", _button)) { b.Command(sel.Id, OrderKind.Hold, sel.Tile); Say(sel.Name + ": hold", 1.5f); }
                if (GUI.Button(new Rect(x + (iw + 4) / 2f, y, (iw - 4) / 2f, 30), "Retreat", _button))
                    b.Command(sel.Id, OrderKind.Retreat, b.PlayerSide == Side.Attackers ? b.AttackerEntry : b.Heart);
                y += 34;
                GUI.Label(new Rect(x, y, iw, 18), $"Now tap the map to {(_mode == OrderKind.Advance ? "advance" : _mode == OrderKind.Defend ? "defend" : "bombard")}", _small);
                y += 20;
            }
            else if (sel != null) { GUI.Label(new Rect(x, y, iw, 20), sel.Gone ? "Lost" : "Routed: running", _small); y += 22; }

            // The list.
            var view = new Rect(x, y, iw, r.yMax - y - 6);
            int count = 0;
            foreach (var g in b.Groups) if (g.Side == b.PlayerSide && !g.Gone) count++;
            _scroll = GUI.BeginScrollView(view, _scroll, new Rect(0, 0, iw - 18, count * 40));
            float ly = 0;
            foreach (var g in b.Groups)
            {
                if (g.Side != b.PlayerSide || g.Gone) continue;
                GUI.color = g.Id == BattleView.SelectedId ? new Color(1f, 0.85f, 0.4f) : g.Routed ? new Color(0.6f, 0.6f, 0.6f) : Color.white;
                string eng = g.HasEngine ? " · " + EngineShort(g.Engine) : "";
                if (GUI.Button(new Rect(0, ly, iw - 18, 36), $"{g.Name}  {g.Strength}{eng}\n<size=11>{(g.Routed ? "routed" : OrderName(g.Order))} · morale {g.Morale}</size>", _list))
                    BattleView.SelectedId = g.Id;
                ly += 40;
            }
            GUI.color = Color.white;
            GUI.EndScrollView();
        }

        private void OrderButton(Rect r, OrderKind mode, string label)
        {
            GUI.color = _mode == mode ? new Color(1f, 0.85f, 0.4f) : Color.white;
            if (GUI.Button(r, label, _button)) _mode = mode;
            GUI.color = Color.white;
        }

        /// <summary>Name and strength over each group on screen; the selected one brighter.</summary>
        private void DrawLabels(Battle b, Rect safe, float scale)
        {
            var cam = viewCamera;
            var map = b.Site.Terrain;
            if (cam == null || map == null) return;
            foreach (var g in b.Groups)
            {
                if (g.Gone) continue;
                var p = new Vector3(g.Tile.X + 0.5f, GroundPick.HeightAt(map, g.Tile.X + 0.5f, g.Tile.Y + 0.5f) + 0.5f, g.Tile.Y + 0.5f);
                var sp = cam.WorldToScreenPoint(p);
                if (sp.z < 0) continue;
                float gx = (sp.x - safe.x) / scale, gy = (safe.yMax - sp.y) / scale;
                bool mine = g.Side == b.PlayerSide;
                string tag = (g.Bashing ? "⚒ " : "") + (g.Climb > 0 ? "↑ " : "") + g.Strength + (g.Routed ? " (fleeing)" : "");
                GUI.color = g.Id == BattleView.SelectedId ? new Color(1f, 0.9f, 0.4f) : mine ? new Color(0.75f, 0.85f, 1f) : new Color(1f, 0.7f, 0.65f);
                GUI.Label(new Rect(gx - 50, gy - 22, 100, 20), tag, _small);
            }
            GUI.color = Color.white;
        }

        private void DrawEnd(Battle b, float w, float h, Rect safe, float scale)
        {
            PointerBlock.Clear(_leftKey);
            bool won = (b.Outcome == BattleOutcome.AttackersWon) == (b.PlayerSide == Side.Attackers);
            float pw = Mathf.Min(520f, w - 16f), ph = 230f;
            var r = new Rect((w - pw) * 0.5f, Mathf.Max(110f, (h - ph) * 0.5f), pw, ph);
            PointerBlock.Set(_endKey, ToScreen(r, safe, scale));
            GUI.Box(r, GUIContent.none); GUI.Box(r, GUIContent.none); GUI.Box(r, GUIContent.none);
            GUI.Label(new Rect(r.x + 16, r.y + 12, pw - 32, 30), won ? "Victory" : "Defeat", _title);
            GUI.Label(new Rect(r.x + 16, r.y + 46, pw - 32, 120), b.Summary, new GUIStyle(_label) { wordWrap = true });
            if (GUI.Button(new Rect(r.x + 16, r.yMax - 56, pw - 32, 44), b.IsAway ? "Back to the city" : "Return to the city", _button)) b.Close();
        }

        private static string OrderName(OrderKind o) => o switch
        {
            OrderKind.Hold => "Holding",
            OrderKind.Advance => "Advancing",
            OrderKind.Bombard => "Bombarding",
            OrderKind.Retreat => "Retreating",
            OrderKind.Defend => "Defending",
            _ => "",
        };

        private static string State(BattleGroup g) =>
            g.Bashing ? " · battering" : g.Climb > 0 ? " · climbing" : g.Fought ? " · fighting" : g.Shot ? " · shooting" : "";

        private static string EngineShort(SiegeEngine e) => e switch
        {
            SiegeEngine.Ladders => "ladders",
            SiegeEngine.Ram => "ram",
            SiegeEngine.CoveredRam => "covered ram",
            SiegeEngine.Mantlet => "mantlet",
            SiegeEngine.SiegeTower => "tower",
            SiegeEngine.Ballista => "ballista",
            SiegeEngine.StoneThrower => "stone-thrower",
            _ => "",
        };

        private void Say(string text, float seconds)
        {
            _message = text;
            _messageUntil = Time.unscaledTime + seconds;
        }

        private static Rect ToScreen(Rect gui, Rect safe, float scale) =>
            new Rect(safe.x + gui.x * scale, safe.yMax - gui.yMax * scale, gui.width * scale, gui.height * scale);
    }
}
