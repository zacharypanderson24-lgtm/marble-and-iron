using System;
using System.Collections.Generic;
using System.Linq;
using MarbleIron.Core;
using MarbleIron.Portraits;
using MarbleIron.Portraits.Unity;
using MarbleIron.Sim;
using MarbleIron.Sim.Geography;
using MarbleIron.Sim.People;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// The court window (D42), opened from the Court button under the Army button. Four tabs: Council (five
    /// advisers' seats), Governors (the settlements of your realm on the world map), Generals (your formations) and
    /// People (everyone, with skills and history). Appoint opens a list of candidates, best for the post first.
    /// Portraits come from the V63 character generator (<see cref="PortraitLibrary"/>), cached per character, drawn
    /// at whole-number scales so the pixel art stays crisp. Dev-quality IMGUI until the real UI (1.10).
    /// </summary>
    public sealed class CourtWindow : MonoBehaviour
    {
        [SerializeField] private GameBootstrap game;

        private enum Tab { Council, Governors, Generals, People }
        private static readonly string[] TabNames = { "Council", "Governors", "Generals", "People" };
        private const float Big = 96f, Small = 48f;   // 2x and 1x the 48 px portraits
        private const float ProvinceH = 118f;         // orders, contentment and loyalty under each governed settlement (D52)

        private bool _open { get => Hud.IsOpen(HudPanel.Court); set { if (value) Hud.Show(HudPanel.Court); else if (Hud.IsOpen(HudPanel.Court)) Hud.Close(); } }
        private Tab _tab;
        private Vector2 _scroll, _pickScroll;
        private Post _picking;
        private int _expanded = -1;
        private string _message;
        private float _messageUntil;
        private GUIStyle _title, _button, _label, _small, _bold;
        private readonly object _panelKey = new object();
        private readonly Dictionary<int, (string key, Texture2D tex)> _portraits = new Dictionary<int, (string, Texture2D)>();
        private bool _portraitsBroken;

        public bool IsOpen => _open;
        public void Toggle() { _open = !_open; _picking = Post.None; }

        private void Awake()
        {
            if (game == null) game = FindAnyObjectByType<GameBootstrap>();
        }

        private void OnEnable() => Hud.Provide(HudPanel.Court);

        private void OnDisable()
        {
            Hud.Withdraw(HudPanel.Court);
            PointerBlock.Clear(this);
            PointerBlock.Clear(_panelKey);
        }

        private void OnGUI()
        {
            var sim = game != null ? game.Simulation : null;
            var court = sim?.World.Court;
            if (court == null || MainMenu.AnyOpen || sim.World.Battle != null) { PointerBlock.Clear(this); PointerBlock.Clear(_panelKey); return; }
            float scale = Mathf.Max(1f, Screen.dpi / 160f);
            if (_button == null)
            {
                _title = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
                _title.normal.textColor = new Color(0.96f, 0.9f, 0.76f);
                _label = new GUIStyle(GUI.skin.label) { fontSize = 15, richText = true };
                _label.normal.textColor = Color.white;
                _bold = new GUIStyle(_label) { fontStyle = FontStyle.Bold };
                _small = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true, richText = true };
                _small.normal.textColor = new Color(0.82f, 0.82f, 0.82f);
                _button = new GUIStyle(GUI.skin.button) { fontSize = 16 };
            }
            var safe = Screen.safeArea;
            GUI.matrix = Matrix4x4.TRS(new Vector3(safe.x, Screen.height - safe.yMax, 0), Quaternion.identity, Vector3.one * scale);
            float w = safe.width / scale, h = safe.height / scale;

            // Opened from the dock (D43).
            if (!_open) { PointerBlock.Clear(_panelKey); return; }

            var panel = Hud.Window(new Vector2(w, h), 720f, 640f);
            float pw = panel.width, ph = panel.height;
            PointerBlock.Set(_panelKey, ToScreen(panel, safe, scale));
            GUI.Box(panel, GUIContent.none);
            GUI.Box(panel, GUIContent.none);   // twice: the default skin's box is very light
            float x = panel.x + 14, y = panel.y + 10, iw = pw - 28;

            if (GUI.Button(new Rect(panel.xMax - 52, panel.y + 8, 44, 36), "X", _button)) { _open = false; return; }
            for (int i = 0; i < TabNames.Length; i++)
            {
                GUI.color = (int)_tab == i ? new Color(1f, 0.85f, 0.4f) : Color.white;
                if (GUI.Button(new Rect(x + i * 128, y, 120, 38), TabNames[i], _button)) { _tab = (Tab)i; _scroll = Vector2.zero; _picking = Post.None; }
            }
            GUI.color = Color.white;
            y += 46;
            if (_message != null && Time.unscaledTime < _messageUntil) GUI.Label(new Rect(x, y, iw, 20), _message, _small);
            y += 22;

            var view = new Rect(x, y, iw, panel.yMax - y - 10);
            if (!_picking.IsNone) { DrawPicker(sim, view); return; }

            float rowH = Big + 12 + (_tab == Tab.Governors ? ProvinceH : 0);
            int rows = _tab switch
            {
                Tab.Council => Archetypes.Seats.Length,
                Tab.Governors => Math.Max(1, Governed(sim.World).Count),
                Tab.Generals => Math.Max(1, sim.World.Army?.Formations.Count ?? 0),
                _ => court.LivingCount,
            };
            float contentH = 60 + rows * rowH + (_tab == Tab.Governors ? NewsH(sim.World) : 0) + (_tab == Tab.People && _expanded >= 0 ? 20 * (court.Find(_expanded)?.Events.Count ?? 0) + 30 : 0);
            _scroll = GUI.BeginScrollView(view, _scroll, new Rect(0, 0, iw - 20, contentH));
            float cw = iw - 20;
            switch (_tab)
            {
                case Tab.Council: DrawCouncil(sim, cw); break;
                case Tab.Governors: DrawGovernors(sim, cw); break;
                case Tab.Generals: DrawGenerals(sim, cw); break;
                default: DrawPeople(sim, cw); break;
            }
            GUI.EndScrollView();
        }

        // ---- Tabs ----

        private void DrawCouncil(Simulation sim, float w)
        {
            var court = sim.World.Court;
            float y = 0;
            GUI.Label(new Rect(0, y, w, 40), "Five advisers. Each seat turns one skill into an effect on the whole settlement; anyone may sit in any seat, but a background in the seat's skill helps.", _small);
            y += 44;
            foreach (var seat in Archetypes.Seats)
            {
                var post = Post.Council(seat);
                var skill = Archetypes.SeatSkill(seat);
                var c = court.HolderOf(post);
                string title = $"{Archetypes.Name(seat)} <color=#c8c8c8>({Archetypes.Name(skill)})</color>";
                string effect = c != null ? Court.SeatEffect(seat, c.SkillOf(skill)) : "Empty: no effect";
                y = PostRow(sim, y, w, post, c, title, effect);
            }
        }

        private void DrawGovernors(Simulation sim, float w)
        {
            var world = sim.World;
            var list = Governed(world);
            float y = 0;
            GUI.Label(new Rect(0, y, w, 40), "Settlements of your realm (conquered or founded). Give each an order; a governor's Administration raises tribute, Influence calms the people. Unhappy people, or a disloyal governor, may break away unless your army holds the town.", _small);
            y += 44;
            if (list.Count == 0) { GUI.Label(new Rect(0, y, w, 22), "None yet. Conquer or found settlements from the Map.", _label); y += 30; }
            foreach (var s in list)
            {
                var post = Post.Governor(s.Id);
                var c = world.Court.HolderOf(post);
                string title = $"{s.Name} <color=#c8c8c8>{MapSettlement.KindName(s.Kind).ToLowerInvariant()} of {s.Size:N0}, pays {s.TributePaid:N0} grain a month</color>";
                string effect = c != null ? Court.GovernorEffect(c.SkillOf(Skill.Administration), c.SkillOf(Skill.Influence)) : "No governor";
                y = PostRow(sim, y, w, post, c, title, effect);
                y = ProvinceRows(sim, y, w, s, c);
            }
            DrawNews(world, y, w);
        }

        /// <summary>Under a governed settlement (D52): its order buttons, its people's contentment, the governor's loyalty and risk.</summary>
        private float ProvinceRows(Simulation sim, float y, float w, MapSettlement s, Character gov)
        {
            var provinces = sim.World.Provinces;
            var prov = provinces?.Of(s.Id);
            if (prov == null) return y + ProvinceH;
            float x = Big + 12, bw = Math.Min(120f, (w - x) / Provinces.Orders.Length - 4);
            GUI.Label(new Rect(0, y + 4, x, 22), "Orders", _bold);
            for (int i = 0; i < Provinces.Orders.Length; i++)
            {
                var o = Provinces.Orders[i];
                GUI.color = prov.Order == o ? new Color(1f, 0.85f, 0.4f) : Color.white;
                if (GUI.Button(new Rect(x + i * (bw + 4), y, bw, 30), Provinces.OrderName(o), _button) && prov.Order != o)
                    Report(sim.Submit(new SetProvinceOrderCommand(s.Id, o)), $"{s.Name}: {Provinces.OrderName(o)}");
            }
            GUI.color = Color.white;
            y += 32;
            GUI.Label(new Rect(x, y, w - x, 20), $"<color=#ffd27a>{Provinces.OrderEffect(prov.Order)}</color>", _small);
            y += 20;
            var why = new List<string>();
            int dc = provinces.ContentmentOutlook(prov, why);
            int unrest = provinces.UnrestChance(prov);
            string held = provinces.Garrisoned(s.Id) ? " · held by your army" : "";
            GUI.Label(new Rect(x, y, w - x, 20), $"People: contentment <b>{prov.Contentment}</b>/100 ({Signed(dc)} a month: {string.Join(", ", why)})"
                + (unrest > 0 ? $" <color=#ff7a6a>{unrest}% a month they rise</color>" : "") + held, _small);
            y += 20;
            if (gov != null)
            {
                why.Clear();
                int dl = provinces.LoyaltyOutlook(prov, why);
                int risk = provinces.GovernorRevoltChance(prov);
                GUI.Label(new Rect(x, y, w - x - 130, 40), $"Governor: <b>{Temperaments.Name(gov.Temperament)}</b>, loyalty <b>{gov.Loyalty}</b>/100 ({Signed(dl)} a month"
                    + (why.Count > 0 ? ": " + string.Join(", ", why) : "") + ")"
                    + (risk > 0 ? $" <color=#ff7a6a>{risk}% a month he rises</color>" : "")
                    + (prov.Skimmed > 0 ? $" · keeps {prov.Skimmed} grain a month" : ""), _small);
                if (GUI.Button(new Rect(w - 126, y, 126, 34), $"Gift {Provinces.GiftGold} gold", _button))
                    Report(sim.Submit(new GiftGovernorCommand(s.Id)), $"{gov.Name} thanks you");
            }
            else GUI.Label(new Rect(x, y, w - x, 20), "No governor: the people miss one (-1 a month). Appoint someone above.", _small);
            return y + 46;
        }

        private float NewsH(World world) => world.Provinces == null ? 0 : 30 + 20 * world.Provinces.News.Count + 20 * Rebels(world).Count;

        private static List<Character> Rebels(World world) => world.Court.Rebels.ToList();

        /// <summary>News of the realm, and those who rose against you.</summary>
        private void DrawNews(World world, float y, float w)
        {
            if (world.Provinces == null) return;
            var news = world.Provinces.News;
            var rebels = Rebels(world);
            if (news.Count == 0 && rebels.Count == 0) return;
            GUI.Label(new Rect(0, y, w, 22), "News of the realm", _bold);
            y += 24;
            foreach (var n in news) { GUI.Label(new Rect(0, y, w, 20), n, _small); y += 20; }
            foreach (var r in rebels)
            {
                var s = world.Politics.Settlements[r.RebelOf];
                GUI.Label(new Rect(0, y, w, 20), $"<color=#ff7a6a>{r.Name} rules {s.Name} against you</color> ({Temperaments.Name(r.Temperament).ToLowerInvariant()}). Send an army from the Map to take it back.", _small);
                y += 20;
            }
        }

        private static string Signed(int v) => v > 0 ? "+" + v : v.ToString();

        private void DrawGenerals(Simulation sim, float w)
        {
            var world = sim.World;
            float y = 0;
            GUI.Label(new Rect(0, y, w, 40), "A general's Military skill raises the formation's morale ceiling and the experience it fights with.", _small);
            y += 44;
            if (world.Army == null || world.Army.Formations.Count == 0) { GUI.Label(new Rect(0, y, w, 22), "No formations yet. Raise one in the Army window.", _label); return; }
            foreach (var f in world.Army.Formations)
            {
                var post = Post.General(f.Id);
                var c = world.Court.HolderOf(post);
                string title = $"{f.Name} <color=#c8c8c8>{f.Strength}/{f.Type.Size} men, morale {f.Morale}/{world.Army.MoraleCapOf(f)}</color>";
                string effect = c != null ? Court.GeneralEffect(c.SkillOf(Skill.Military)) : "No general";
                y = PostRow(sim, y, w, post, c, title, effect);
            }
        }

        private void DrawPeople(Simulation sim, float w)
        {
            var world = sim.World;
            var court = world.Court;
            float y = 0;
            GUI.Label(new Rect(0, y, w, 40), $"{court.LivingCount} people of note. New people enter public life every year; skills grow with years in office; the old die.", _small);
            y += 44;
            foreach (var c in court.Living)
            {
                DrawPortrait(new Rect(0, y, Big, Big), c, world.Date.Day);
                float x = Big + 12;
                GUI.Label(new Rect(x, y, w - x, 22), $"<b>{c.Name}</b>, {c.AgeOn(world.Date.Day)}", _label);
                GUI.Label(new Rect(x, y + 22, w - x, 20), $"{Archetypes.Name(c.Background)} · {court.PostName(c.Post)} · <b>{Temperaments.Name(c.Temperament)}</b>, loyalty {c.Loyalty}", _small);
                GUI.Label(new Rect(x, y + 42, w - x, 20), Skills(c), _small);
                if (GUI.Button(new Rect(x, y + 64, 110, 32), _expanded == c.Id ? "Hide" : "History", _button)) _expanded = _expanded == c.Id ? -1 : c.Id;
                if (!c.Post.IsNone && GUI.Button(new Rect(x + 118, y + 64, 110, 32), "Dismiss", _button))
                    Report(sim.Submit(new DismissCommand(c.Id)), c.Name + " leaves office");
                y += Big + 12;
                if (_expanded == c.Id)
                {
                    GUI.Label(new Rect(x, y, w - x, 20), $"<color=#ffd27a>{Temperaments.Name(c.Temperament)}: {Temperaments.Blurb(c.Temperament)}</color>", _small);
                    y += 20;
                    foreach (var e in c.Events)
                    {
                        GUI.Label(new Rect(x, y, w - x, 20), $"Year {new GameDate(e.Day).Year}: {e.Text}", _small);
                        y += 20;
                    }
                    y += 10;
                }
            }
        }

        /// <summary>One post: the holder's portrait, the post, its effect, Appoint and Dismiss.</summary>
        private float PostRow(Simulation sim, float y, float w, Post post, Character c, string title, string effect)
        {
            int day = sim.World.Date.Day;
            var face = new Rect(0, y, Big, Big);
            if (c != null) DrawPortrait(face, c, day);
            else { GUI.Box(face, GUIContent.none); GUI.Label(new Rect(face.x + 28, face.y + 36, 60, 24), "empty", _small); }
            float x = Big + 12;
            GUI.Label(new Rect(x, y, w - x - 120, 22), title, _label);
            GUI.Label(new Rect(x, y + 22, w - x - 120, 20), c != null ? $"<b>{c.Name}</b>, {c.AgeOn(day)} · {Archetypes.Name(c.Background)} · {Temperaments.Name(c.Temperament)}, loyalty {c.Loyalty}" : "", _small);
            GUI.Label(new Rect(x, y + 42, w - x - 120, 20), c != null ? Skills(c) : "", _small);
            GUI.Label(new Rect(x, y + 62, w - x - 120, 34), $"<color=#ffd27a>{effect}</color>", _small);
            if (GUI.Button(new Rect(w - 112, y + 4, 112, 38), c == null ? "Appoint" : "Replace", _button)) { _picking = post; _pickScroll = Vector2.zero; }
            if (c != null && GUI.Button(new Rect(w - 112, y + 48, 112, 38), "Dismiss", _button))
                Report(sim.Submit(new DismissCommand(c.Id)), c.Name + " leaves office");
            return y + Big + 12;
        }

        /// <summary>Candidates for <see cref="_picking"/>, best in the post's skill first.</summary>
        private void DrawPicker(Simulation sim, Rect view)
        {
            var world = sim.World;
            var court = world.Court;
            var skill = _picking.Skill;
            int day = world.Date.Day;
            GUI.Label(new Rect(view.x, view.y, view.width - 120, 24), $"Choose: {court.PostName(_picking)} ({Archetypes.Name(skill)})", _bold);
            if (GUI.Button(new Rect(view.xMax - 110, view.y - 2, 110, 34), "Back", _button)) { _picking = Post.None; return; }
            var list = court.Living.Where(c => c.Post != _picking)
                .OrderByDescending(c => c.SkillOf(skill)).ThenBy(c => c.Post.IsNone ? 0 : 1).ThenBy(c => c.Id).ToList();
            var inner = new Rect(view.x, view.y + 40, view.width, view.height - 40);
            float rowH = Small + 12, cw = inner.width - 20;
            _pickScroll = GUI.BeginScrollView(inner, _pickScroll, new Rect(0, 0, cw, Math.Max(1, list.Count) * rowH));
            float y = 0;
            foreach (var c in list)
            {
                DrawPortrait(new Rect(0, y, Small, Small), c, day);
                float x = Small + 10;
                GUI.Label(new Rect(x, y, cw - x - 110, 22), $"<b>{c.Name}</b>, {c.AgeOn(day)} · {Archetypes.Name(c.Background)} · {Temperaments.Name(c.Temperament)} · <color=#ffd27a>{Archetypes.Name(skill)} {c.SkillOf(skill)}</color>", _label);
                GUI.Label(new Rect(x, y + 22, cw - x - 110, 22), c.Post.IsNone ? Skills(c) : $"Now {court.PostName(c.Post)} (would leave it)", _small);
                if (GUI.Button(new Rect(cw - 104, y + 6, 104, 36), "Choose", _button))
                {
                    var post = _picking;
                    Report(sim.Submit(new AppointCommand(c.Id, post)), $"{c.Name} appointed {court.PostName(post)}");
                    _picking = Post.None;
                }
                y += rowH;
            }
            GUI.EndScrollView();
        }

        // ---- Helpers ----

        private static List<MapSettlement> Governed(World world)
        {
            var list = new List<MapSettlement>();
            var p = world.Politics;
            if (p == null) return list;
            foreach (var s in p.Settlements) if (!s.IsPlayerHome && p.InPlayerRealm(s)) list.Add(s);
            return list;
        }

        private static string Skills(Character c)
        {
            var parts = new string[Archetypes.Skills.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                var s = Archetypes.Skills[i];
                bool boosted = Archetypes.Boost(c.Background, s) > 0;
                parts[i] = (boosted ? "<b>" : "") + Archetypes.Short(s) + " " + c.SkillOf(s) + (boosted ? "</b>" : "");
            }
            return string.Join("  ", parts);
        }

        private void DrawPortrait(Rect r, Character c, int day)
        {
            GUI.color = new Color(0.25f, 0.22f, 0.2f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
            var tex = Portrait(c, day);
            if (tex != null) GUI.DrawTexture(r, tex, ScaleMode.ScaleToFit, true);
        }

        /// <summary>The character's portrait, recomposed only when their clothes or age stage change.</summary>
        private Texture2D Portrait(Character c, int day)
        {
            if (_portraitsBroken) return null;
            string key = c.WardrobeRevision + "|" + c.Dress + "|" + AgeStages.FromYears(c.AgeOn(day));
            if (_portraits.TryGetValue(c.Id, out var e) && e.key == key && e.tex != null) return e.tex;
            try
            {
                var tex = PortraitLibrary.Cache.Get(c.Appearance(PortraitLibrary.Generator, day));
                _portraits[c.Id] = (key, tex);
                return tex;
            }
            catch (Exception ex)
            {
                _portraitsBroken = true;   // missing sprites: show blank frames rather than throw every frame
                Debug.LogWarning("Court portraits unavailable: " + ex.Message);
                return null;
            }
        }

        private void Report(CommandResult result, string ok)
        {
            _message = result.Accepted ? ok : result.Reason;
            _messageUntil = Time.unscaledTime + 4f;
        }

        private static Rect ToScreen(Rect gui, Rect safe, float scale) =>
            new Rect(safe.x + gui.x * scale, safe.yMax - gui.yMax * scale, gui.width * scale, gui.height * scale);
    }
}
