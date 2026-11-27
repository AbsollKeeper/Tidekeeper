using System;
using System.Reflection;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace Tidekeeper
{
    // The key for the log (I) and the Recipe Book share it (the user, 2026-11-26: "I opens a selection wheel, like
    // the game's own; left the fishing log, right the Recipe Book; with only one of the two mods, I opens it
    // straight away"). With both: I always opens the wheel. Point left or right and click, or let go of I while
    // pointing; Esc, right click or I again closes it. The Recipe Book is reached by reflection, no reference.
    [HarmonyPatch]
    internal static class LogWheel
    {
        internal static bool Open;
        private static int _hover;          // -1 left (log), 1 right (book), 0 none
        private static bool _held;          // I still down since the wheel opened
        private static int _bookClosedFrame = -1;

        // ---- the Recipe Book, if it is installed
        private static bool _looked;
        private static Type _rbPlugin, _rbBook, _rbNearby;
        private static FieldInfo _rbOpen, _rbKey;

        private static bool HasBook()
        {
            if (!_looked)
            {
                _looked = true;
                if (Chainloader.PluginInfos.ContainsKey("felih.RecipeBook"))
                {
                    _rbPlugin = AccessTools.TypeByName("RecipeBook.Plugin");
                    _rbBook = AccessTools.TypeByName("RecipeBook.Book");
                    _rbNearby = AccessTools.TypeByName("RecipeBook.Nearby");
                    _rbOpen = _rbPlugin != null ? AccessTools.Field(_rbPlugin, "Open") : null;
                    _rbKey = _rbPlugin != null ? AccessTools.Field(_rbPlugin, "Key") : null;
                }
                Plugin.Detail("[log] Recipe Book " + (_rbOpen != null ? "found: the key opens the wheel" : "not installed: the key opens the log"));
            }
            return _rbOpen != null;
        }

        private static bool BookOpen() { return HasBook() && (bool)_rbOpen.GetValue(null); }

        private static KeyCode BookKey()
        {
            if (!HasBook() || _rbKey == null) return KeyCode.None;
            ConfigEntry<KeyboardShortcut> k = _rbKey.GetValue(null) as ConfigEntry<KeyboardShortcut>;
            return k != null ? k.Value.MainKey : KeyCode.None;
        }

        // the two share the key: the book doesn't toggle itself on it, the wheel does (closing it still works)
        private static bool Shared() { return HasBook() && BookKey() == Plugin.LogKey.Value.MainKey; }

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
            catch (Exception e) { Plugin.Log.LogWarning("Could not open the Recipe Book: " + e.Message); }
        }

        [HarmonyPrepare]
        private static bool Prepare() { return AccessTools.TypeByName("RecipeBook.Plugin") != null; }

        [HarmonyTargetMethod]
        private static MethodBase Target() { return AccessTools.Method(AccessTools.TypeByName("RecipeBook.Plugin"), "Update"); }

        [HarmonyPrefix]
        private static bool BookUpdate()
        {
            if (!Shared() || !Plugin.LogKey.Value.IsDown()) return true;
            if (BookOpen()) { _bookClosedFrame = Time.frameCount; return true; }   // the key closes the book, as always
            return false;                                                          // the wheel has the key this frame
        }

        // ---- the key

        internal static void Update()
        {
            Player p = Player.m_localPlayer;
            if (p == null || p.IsDead()) { Open = false; LogBook.Open = false; return; }
            if (LogBook.Open && (InventoryGui.IsVisible() || Minimap.IsOpen() || Menu.IsVisible() || StoreGui.IsVisible())) LogBook.Open = false;
            if (Open && (InventoryGui.IsVisible() || Minimap.IsOpen() || Menu.IsVisible() || StoreGui.IsVisible())) Open = false;
            KeyboardShortcut key = Plugin.LogKey.Value;
            if (key.MainKey == KeyCode.None) return;

            if (Open)
            {
                Aim();
                if (_held && !ZInput.GetKey(key.MainKey, false))
                {
                    _held = false;
                    if (_hover != 0) { Pick(p); return; }   // held, pointed, let go
                }
                if (ZInput.GetKeyDown(KeyCode.Mouse0, false)) { if (_hover != 0) Pick(p); return; }
                if (ZInput.GetKeyDown(KeyCode.Mouse1, false) || key.IsDown()) Open = false;
                return;
            }
            if (!key.IsDown()) return;
            if (LogBook.Open) { LogBook.Open = false; return; }
            if (BookOpen() || _bookClosedFrame == Time.frameCount) return;   // the book is closing on this key
            if ((Chat.instance != null && Chat.instance.HasFocus()) || Console.IsVisible() || TextInput.IsVisible()
                || InventoryGui.IsVisible() || Minimap.IsOpen() || Menu.IsVisible() || StoreGui.IsVisible()
                || Hud.IsPieceSelectionVisible() || Hud.InRadial() || Typing()) return;
            if (!Shared()) { LogBook.Show(p); return; }
            Open = true;
            _held = true;
            _hover = 0;
        }

        private static void Pick(Player p)
        {
            Open = false;
            if (_hover < 0) LogBook.Show(p);
            else if (_hover > 0) OpenBook(p);
        }

        private static void Aim()
        {
            Vector2 m = Input.mousePosition;
            float dx = m.x - Screen.width / 2f;
            float dead = 40f * Screen.height / 1080f;
            _hover = dx < -dead ? -1 : dx > dead ? 1 : 0;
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

        // ---- drawing: a dark disc with the two choices, the one you point at grows and turns gold

        private static Texture2D _disc, _tile;
        private static GUIStyle _name, _hint;
        private static Sprite _fishIcon, _bookIcon;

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

        private static Sprite ItemIcon(string prefab)
        {
            GameObject g = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(prefab) : null;
            ItemDrop d = g != null ? g.GetComponent<ItemDrop>() : null;
            Sprite[] ic = d != null ? d.m_itemData.m_shared.m_icons : null;
            return ic != null && ic.Length > 0 ? ic[0] : null;
        }

        private static Sprite PieceIcon(string prefab)
        {
            GameObject g = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(prefab) : null;
            Piece pc = g != null ? g.GetComponent<Piece>() : null;
            return pc != null ? pc.m_icon : null;
        }

        internal static void Draw()
        {
            if (!Open || Event.current.type != EventType.Repaint) return;
            float s = Screen.height / 1080f;
            if (_name == null)
            {
                _name = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                _hint = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
            }
            _name.fontSize = Mathf.RoundToInt(22 * s);
            _hint.fontSize = Mathf.RoundToInt(16 * s);
            if (_fishIcon == null) _fishIcon = ItemIcon("Fish1");
            if (_bookIcon == null) _bookIcon = PieceIcon("piece_workbench");

            Vector2 c = new Vector2(Screen.width / 2f, Screen.height / 2f);
            float R = 150f * s, outer = R + 70f * s;
            Color keep = GUI.color;
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(c.x - outer, c.y - outer, outer * 2f, outer * 2f), Disc());
            Choice(c + new Vector2(-R, 0f), _fishIcon, "Ægir's Log", _hover < 0, s);
            Choice(c + new Vector2(R, 0f), _bookIcon, "Recipe Book", _hover > 0, s);
            Shadowed(new Rect(c.x - 90f * s, c.y - 20f * s, 180f * s, 40f * s), _hover == 0 ? "Point and click" : "", _hint, new Color(1f, 1f, 1f, 0.8f));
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
            LogBook.DrawSprite(new Rect(r.x + pad, r.y + pad, r.width - pad * 2f, r.height - pad * 2f), icon, false);
            Shadowed(new Rect(at.x - 100f * s, r.yMax + 6f * s, 200f * s, 30f * s), label, _name, hover ? new Color(1f, 0.86f, 0.5f) : Color.white);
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
