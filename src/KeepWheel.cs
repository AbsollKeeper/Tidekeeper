using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace Tidekeeper
{
    // The shared I wheel (the user, 2026-11-26 and 2026-12-01). Several of our mods open a window on the same key
    // (Tidekeeper's Ægir's Log, Wavekeeper's Wave Records, and the Recipe Book). When more than one of them is installed
    // on the same key, that key opens a wheel like the game's own with one choice per window; with only one, the key
    // opens it straight away. Point and click, or let go of the key while pointing; Esc, right click or the key again
    // closes it. The key also closes any of those windows that is open.
    //
    // Every mod with a window on the wheel has this same file (only the namespace differs; change all copies together:
    // shared/KeepWheel.cs in the mods folder) and a public class <namespace>.KeepWheelEntry telling what it shows.
    // The mods find each other by reflection, no references. Of the mods on one key, the one with the lowest Order()
    // runs the wheel ("leader"); the others leave the key alone. The Recipe Book has no wheel of its own: the leader
    // stops it from toggling itself on the shared key and opens it from the wheel.
    [HarmonyPatch]
    internal static class KeepWheel
    {
        internal static bool Open;

        private class Member
        {
            public string Guid, Label;
            public int Order;
            public KeyCode Key;
            public Func<Sprite> Icon;
            public Action<Player> Show;
            public Func<bool> Visible;
            public Action Hide;
            public bool Book;
        }

        private static List<Member> _all;
        private static readonly List<Member> Group = new List<Member>();
        private static Member _me;
        private static bool _leader, _legacy;
        private static int _hover = -1;      // index in Group, -1 none
        private static bool _held;
        private static int _bookClosedFrame = -1;

        // ---- finding the members (once, when the first player is in the world: every plugin is loaded by then)

        private static void Find()
        {
            if (_all != null) return;
            _all = new List<Member>();
            foreach (PluginInfo info in Chainloader.PluginInfos.Values)
            {
                if (info == null || info.Instance == null) continue;
                Type pt = info.Instance.GetType();
                Type t = pt.Assembly.GetType(pt.Namespace + ".KeepWheelEntry");
                if (t == null)
                {
                    // an older Tidekeeper with its own two-way wheel: it keeps the key, we stay out of its way
                    if (info.Metadata.GUID == "felih.Tidekeeper" && pt.Assembly.GetType("Tidekeeper.LogWheel") != null) _legacy = true;
                    continue;
                }
                try
                {
                    Member m = new Member
                    {
                        Guid = info.Metadata.GUID,
                        Label = (string)t.GetMethod("Label").Invoke(null, null),
                        Order = (int)t.GetMethod("Order").Invoke(null, null),
                        Key = (KeyCode)t.GetMethod("Key").Invoke(null, null),
                    };
                    MethodInfo icon = t.GetMethod("Icon"), show = t.GetMethod("Show"), vis = t.GetMethod("Visible"), hide = t.GetMethod("Hide");
                    m.Icon = () => (Sprite)icon.Invoke(null, null);
                    m.Show = p => show.Invoke(null, new object[] { p });
                    m.Visible = () => (bool)vis.Invoke(null, null);
                    m.Hide = () => hide.Invoke(null, null);
                    _all.Add(m);
                    if (t == typeof(KeepWheelEntry)) _me = m;
                }
                catch (Exception e) { KeepWheelEntry.Debug("[wheel] " + info.Metadata.GUID + " has a wheel entry that doesn't answer: " + e.Message); }
            }
            Member book = BookMember();
            if (book != null) _all.Add(book);
            if (_me == null) return;
            foreach (Member m in _all) if (m.Key == _me.Key && _me.Key != KeyCode.None) Group.Add(m);
            Group.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Guid, b.Guid));
            Member lead = null;
            foreach (Member m in Group) if (!m.Book) { lead = m; break; }
            _leader = lead == _me && !(_legacy && _me.Guid != "felih.Tidekeeper");
            if (_legacy && _me.Guid != "felih.Tidekeeper")
                KeepWheelEntry.Warn("An older Tidekeeper holds the " + _me.Key + " key: update Tidekeeper to reach " + _me.Label + " on it.");
            List<string> names = new List<string>();
            foreach (Member m in Group) names.Add(m.Label);
            KeepWheelEntry.Debug("[wheel] key " + _me.Key + ": " + string.Join(", ", names.ToArray()) + (_leader ? " (this mod runs the wheel)" : ""));
        }

        // ---- the Recipe Book (by reflection)

        private static Type _rbPlugin, _rbBook, _rbNearby;
        private static FieldInfo _rbOpen, _rbKey;

        private static Member BookMember()
        {
            if (!Chainloader.PluginInfos.ContainsKey("felih.RecipeBook")) return null;
            _rbPlugin = AccessTools.TypeByName("RecipeBook.Plugin");
            _rbBook = AccessTools.TypeByName("RecipeBook.Book");
            _rbNearby = AccessTools.TypeByName("RecipeBook.Nearby");
            _rbOpen = _rbPlugin != null ? AccessTools.Field(_rbPlugin, "Open") : null;
            _rbKey = _rbPlugin != null ? AccessTools.Field(_rbPlugin, "Key") : null;
            if (_rbOpen == null) return null;
            ConfigEntry<KeyboardShortcut> k = _rbKey != null ? _rbKey.GetValue(null) as ConfigEntry<KeyboardShortcut> : null;
            return new Member
            {
                Guid = "felih.RecipeBook", Label = "Recipe Book", Order = 100, Book = true,
                Key = k != null ? k.Value.MainKey : KeyCode.None,
                Icon = () => PieceIcon("piece_workbench"),
                Show = OpenBook,
                Visible = () => (bool)_rbOpen.GetValue(null),
                Hide = () => { }   // the book closes itself on its key
            };
        }

        private static void OpenBook(Player p)
        {
            try
            {
                MethodInfo forget = _rbNearby != null ? AccessTools.Method(_rbNearby, "Forget") : null;
                if (forget != null) forget.Invoke(null, null);
                MethodInfo refresh = _rbBook != null ? AccessTools.Method(_rbBook, "Refresh") : null;
                if (refresh != null) refresh.Invoke(null, new object[] { p });
                _rbOpen.SetValue(null, true);
            }
            catch (Exception e) { KeepWheelEntry.Warn("Could not open the Recipe Book: " + e.Message); }
        }

        private static bool BookShared()
        {
            if (!_leader) return false;
            foreach (Member m in Group) if (m.Book) return Group.Count > 1;
            return false;
        }

        [HarmonyPrepare]
        private static bool Prepare() { return AccessTools.TypeByName("RecipeBook.Plugin") != null; }

        [HarmonyTargetMethod]
        private static MethodBase Target() { return AccessTools.Method(AccessTools.TypeByName("RecipeBook.Plugin"), "Update"); }

        // the book doesn't toggle itself on the shared key: the wheel does (closing it still works as always)
        [HarmonyPrefix]
        private static bool BookUpdate()
        {
            if (_all == null || !BookShared() || !KeyDown()) return true;
            if ((bool)_rbOpen.GetValue(null)) { _bookClosedFrame = Time.frameCount; return true; }
            return false;
        }

        // ---- the key (each mod calls Update from its plugin's Update; only the leader acts)

        private static bool KeyDown() { return _me != null && KeepWheelEntry.KeyDown(); }

        internal static void Update()
        {
            Player p = Player.m_localPlayer;
            if (p == null) { Open = false; return; }
            Find();
            if (!_leader) return;
            if (p.IsDead() || InventoryGui.IsVisible() || Minimap.IsOpen() || Menu.IsVisible() || StoreGui.IsVisible())
            {
                Open = false;
                foreach (Member m in Group) if (!m.Book && m.Visible()) m.Hide();
                return;
            }
            if (Open)
            {
                Aim();
                if (_held && !ZInput.GetKey(_me.Key, false))
                {
                    _held = false;
                    if (_hover >= 0) { Pick(p); return; }   // held, pointed, let go
                }
                if (ZInput.GetKeyDown(KeyCode.Mouse0, false)) { if (_hover >= 0) Pick(p); return; }
                if (ZInput.GetKeyDown(KeyCode.Mouse1, false) || KeyDown()) Open = false;
                return;
            }
            if (!KeyDown()) return;
            // the key closes whichever window of the wheel is open
            bool closed = false;
            foreach (Member m in Group)
                if (m.Visible()) { if (!m.Book) m.Hide(); closed = true; }
            if (closed || _bookClosedFrame == Time.frameCount) return;
            if ((Chat.instance != null && Chat.instance.HasFocus()) || global::Console.IsVisible() || TextInput.IsVisible()
                || Hud.IsPieceSelectionVisible() || Hud.InRadial() || Typing()) return;
            if (Group.Count == 1) { Group[0].Show(p); return; }
            Open = true;
            _held = true;
            _hover = -1;
        }

        private static void Pick(Player p)
        {
            Open = false;
            if (_hover >= 0 && _hover < Group.Count) Group[_hover].Show(p);
        }

        // where each choice sits: left, right; then top; then bottom (degrees, 0 = right, 90 = up)
        private static float Angle(int i, int n)
        {
            if (n == 2) return i == 0 ? 180f : 0f;
            if (n == 3) return i == 0 ? 180f : i == 1 ? 90f : 0f;
            if (n == 4) return i == 0 ? 180f : i == 1 ? 90f : i == 2 ? 0f : 270f;
            return 180f - i * 360f / n;
        }

        private static void Aim()
        {
            Vector2 d = (Vector2)Input.mousePosition - new Vector2(Screen.width / 2f, Screen.height / 2f);   // y up
            float dead = 40f * Screen.height / 1080f;
            if (d.magnitude < dead) { _hover = -1; return; }
            float a = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            float best = 999f;
            for (int i = 0; i < Group.Count; i++)
            {
                float off = Mathf.Abs(Mathf.DeltaAngle(a, Angle(i, Group.Count)));
                if (off < best) { best = off; _hover = i; }
            }
        }

        private static bool Typing()
        {
            UnityEngine.EventSystems.EventSystem es = UnityEngine.EventSystems.EventSystem.current;
            GameObject sel = es != null ? es.currentSelectedGameObject : null;
            if (sel == null) return false;
            TMPro.TMP_InputField tmp = sel.GetComponent<TMPro.TMP_InputField>();
            if (tmp != null && tmp.isFocused) return true;
            UnityEngine.UI.InputField ui = sel.GetComponent<UnityEngine.UI.InputField>();
            return ui != null && ui.isFocused;
        }

        // ---- drawing: a dark disc with the choices; the one you point at grows and turns gold

        private static Texture2D _disc, _tile;
        private static GUIStyle _name, _hint;

        private static Texture2D Disc()
        {
            if (_disc != null) return _disc;
            const int n = 256;
            _disc = new Texture2D(n, n, TextureFormat.ARGB32, false);
            float r = n / 2f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r)) / r;
                    float edge = Mathf.Clamp01((1f - d) * 40f);
                    float hole = Mathf.Clamp01((d - 0.25f) * 40f);
                    _disc.SetPixel(x, y, new Color(0.06f, 0.05f, 0.04f, edge * Mathf.Lerp(0.72f, 0.55f, hole)));
                }
            _disc.Apply();
            _disc.hideFlags = HideFlags.HideAndDontSave;
            return _disc;
        }

        private static Texture2D Tile()
        {
            if (_tile != null) return _tile;
            const int n = 64;
            const float c = 10f;
            _tile = new Texture2D(n, n, TextureFormat.ARGB32, false);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Max(c - x, x - (n - 1 - c)));
                    float dy = Mathf.Max(0f, Mathf.Max(c - y, y - (n - 1 - c)));
                    _tile.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(c - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f)));
                }
            _tile.Apply();
            _tile.hideFlags = HideFlags.HideAndDontSave;
            return _tile;
        }

        internal static Sprite ItemIcon(string prefab)
        {
            GameObject g = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(prefab) : null;
            ItemDrop d = g != null ? g.GetComponent<ItemDrop>() : null;
            Sprite[] ic = d != null ? d.m_itemData.m_shared.m_icons : null;
            return ic != null && ic.Length > 0 ? ic[0] : null;
        }

        internal static Sprite PieceIcon(string prefab)
        {
            GameObject g = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(prefab) : null;
            Piece pc = g != null ? g.GetComponent<Piece>() : null;
            return pc != null ? pc.m_icon : null;
        }

        internal static void Draw()
        {
            if (!Open || !_leader || Event.current.type != EventType.Repaint) return;
            float s = Screen.height / 1080f;
            if (_name == null)
            {
                _name = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                _hint = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
            }
            _name.fontSize = Mathf.RoundToInt(22 * s);
            _hint.fontSize = Mathf.RoundToInt(16 * s);

            Vector2 c = new Vector2(Screen.width / 2f, Screen.height / 2f);
            float R = 150f * s, outer = R + 70f * s;
            Color keep = GUI.color;
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(c.x - outer, c.y - outer, outer * 2f, outer * 2f), Disc());
            for (int i = 0; i < Group.Count; i++)
            {
                float a = Angle(i, Group.Count) * Mathf.Deg2Rad;
                Vector2 at = c + new Vector2(Mathf.Cos(a), -Mathf.Sin(a)) * R;   // screen y goes down
                Sprite icon = null;
                try { icon = Group[i].Icon(); } catch { }
                Choice(at, icon, Group[i].Label, _hover == i, s);
            }
            Shadowed(new Rect(c.x - 90f * s, c.y - 20f * s, 180f * s, 40f * s), _hover < 0 ? "Point and click" : "", _hint, new Color(1f, 1f, 1f, 0.8f));
            GUI.color = keep;
        }

        private static void Choice(Vector2 at, Sprite icon, string label, bool hover, float s)
        {
            float box = (hover ? 110f : 88f) * s;
            Rect r = new Rect(at.x - box / 2f, at.y - box / 2f, box, box);
            GUI.color = hover ? new Color(0.95f, 0.75f, 0.3f, 0.95f) : new Color(0.22f, 0.2f, 0.17f, 0.92f);
            GUI.DrawTexture(r, Tile());
            GUI.color = Color.white;
            float pad = box * 0.14f;
            DrawSprite(new Rect(r.x + pad, r.y + pad, r.width - pad * 2f, r.height - pad * 2f), icon);
            Shadowed(new Rect(at.x - 100f * s, r.yMax + 6f * s, 200f * s, 30f * s), label, _name, hover ? new Color(1f, 0.86f, 0.5f) : Color.white);
        }

        private static void DrawSprite(Rect r, Sprite sp)
        {
            if (sp == null || sp.texture == null) return;
            Texture2D t = sp.texture;
            Rect tr = sp.textureRect;
            GUI.DrawTextureWithTexCoords(r, t, new Rect(tr.x / t.width, tr.y / t.height, tr.width / t.width, tr.height / t.height));
        }

        private static void Shadowed(Rect r, string text, GUIStyle st, Color col)
        {
            if (string.IsNullOrEmpty(text)) return;
            Color keep = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.85f);
            GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), text, st);
            GUI.color = col;
            GUI.Label(r, text, st);
            GUI.color = keep;
        }
    }
}
