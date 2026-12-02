using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Tidekeeper
{
    // Ægir's Log, the window (the plan's step 5). Copies the Recipe Book (COMO-FAZEMOS-MODS.md 7b): same window,
    // same colours, same behaviour (free mouse, no walking or looking, the wheel scrolls, Esc closes).
    // Left: a tab per biome (from the bait the fish takes) and the list; right: the chosen fish.
    // - never seen: a black shape and "???";
    // - seen (within 10 m of your float): its name;
    // - it took your bait once: what it likes;
    // - caught (kept or released): the whole card, with your best one.
    [HarmonyPatch]
    internal static class LogBook
    {
        internal static bool Open;

        internal class Entry
        {
            public string Id, Name, Desc, Biome;
            public Sprite Icon;
            public int Tier;
            public List<KeyValuePair<string, Sprite>> Baits = new List<KeyValuePair<string, Sprite>>();
        }

        private static readonly List<Entry> All = new List<Entry>();
        private static readonly List<Entry> Shown = new List<Entry>();
        private static readonly List<string> Biomes = new List<string>();
        private static string _biome;   // null = every biome
        private static Entry _sel;
        private static Vector2 _listScroll, _detailScroll;
        private static int _caught;

        // the biome of a fish: from its bait (each of the game's fish takes one)
        private static readonly Dictionary<string, string> BaitBiome = new Dictionary<string, string>
        {
            { "FishingBait", "Meadows" }, { "FishingBaitForest", "Black Forest" }, { "FishingBaitSwamp", "Swamp" },
            { "FishingBaitCave", "Mountains" }, { "FishingBaitPlains", "Plains" }, { "FishingBaitOcean", "Ocean" },
            { "FishingBaitMistlands", "Mistlands" }, { "FishingBaitAshlands", "Ashlands" }, { "FishingBaitDeepNorth", "Deep North" }
        };
        private static readonly string[] BiomeOrder = { "Meadows", "Black Forest", "Swamp", "Mountains", "Plains", "Ocean", "Mistlands", "Ashlands", "Deep North", "Other" };

        internal static void Show(Player p)
        {
            Refresh(p);
            Open = true;
        }

        // ------------------------------------------------------------ data

        private static void Refresh(Player p)
        {
            All.Clear();
            Biomes.Clear();
            if (ZNetScene.instance == null) return;
            foreach (GameObject g in ZNetScene.instance.m_prefabs)
            {
                Fish f = g != null ? g.GetComponent<Fish>() : null;
                ItemDrop d = g != null ? g.GetComponent<ItemDrop>() : null;
                if (f == null || d == null) continue;
                Entry e = new Entry { Id = g.name, Name = L(d.m_itemData.m_shared.m_name), Desc = L(d.m_itemData.m_shared.m_description), Tier = Rod.FishTier(f) };
                Sprite[] ic = d.m_itemData.m_shared.m_icons;
                e.Icon = ic != null && ic.Length > 0 ? ic[0] : null;
                e.Biome = "Other";
                float best = -1f;
                if (f.m_baits != null)
                    foreach (Fish.BaitSetting b in f.m_baits)
                    {
                        if (b == null || b.m_bait == null) continue;
                        Sprite[] bi = b.m_bait.m_itemData.m_shared.m_icons;
                        e.Baits.Add(new KeyValuePair<string, Sprite>(L(b.m_bait.m_itemData.m_shared.m_name), bi != null && bi.Length > 0 ? bi[0] : null));
                        string biome;
                        if (b.m_chance > best && BaitBiome.TryGetValue(b.m_bait.name, out biome)) { best = b.m_chance; e.Biome = biome; }
                    }
                All.Add(e);
            }
            All.Sort(delegate (Entry a, Entry b)
            {
                int ba = Array.IndexOf(BiomeOrder, a.Biome), bb = Array.IndexOf(BiomeOrder, b.Biome);
                if (ba != bb) return ba.CompareTo(bb);
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            foreach (string b in BiomeOrder) foreach (Entry e in All) if (e.Biome == b) { Biomes.Add(b); break; }
            Dictionary<string, Journal.Entry> log = Journal.All(p);
            _caught = 0;
            foreach (Entry e in All) { Journal.Entry j; if (log.TryGetValue(e.Id, out j) && j.Caught) _caught++; }
            if (_sel != null) { Entry again = null; foreach (Entry e in All) if (e.Id == _sel.Id) again = e; _sel = again; }
            Filter();
        }

        private static void Filter()
        {
            Shown.Clear();
            foreach (Entry e in All) if (_biome == null || e.Biome == _biome) Shown.Add(e);
        }

        private static Journal.Entry Known(Entry e)
        {
            Journal.Entry j;
            return Journal.All(Player.m_localPlayer).TryGetValue(e.Id, out j) ? j : new Journal.Entry();
        }

        // ------------------------------------------------------------ drawing

        internal static GUIStyle _bg, _panel, _title, _text, _small, _row, _rowSel, _tab, _tabOn, _chip, _close, _head, _right;
        private const float W = 1120f, H = 700f;
        private static readonly Color Gold = new Color(1f, 0.82f, 0.45f);

        internal static void Styles()
        {
            if (_bg == null || _bg.normal.background == null) { MakeStyles(); _fonted = false; }
            if (!_fonted) _fonted = Skin.Fonts(_bg, _panel, _title, _head, _text, _small, _right, _row, _rowSel, _tab, _tabOn, _chip, _close);
        }

        private static bool _fonted;

        private static void MakeStyles()
        {
            // the Recipe Book's look, step 2: a thin gold edge round the window and its panels
            _bg = new GUIStyle(GUI.skin.box) { border = new RectOffset(2, 2, 2, 2), normal = { background = Skin.Framed(new Color(0.08f, 0.07f, 0.06f, 0.94f), new Color(0.95f, 0.72f, 0.3f, 0.55f)) } };
            _panel = new GUIStyle(GUI.skin.box) { border = Skin.InsetBorder, normal = { background = Skin.Inset() }, padding = new RectOffset(8, 8, 8, 8) };
            _title = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, normal = { textColor = Gold } };
            _head = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold, normal = { textColor = Gold } };
            _text = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true, normal = { textColor = new Color(0.92f, 0.9f, 0.85f) } };
            _small = new GUIStyle(GUI.skin.label) { fontSize = 12, normal = { textColor = new Color(0.7f, 0.68f, 0.62f) } };
            _right = new GUIStyle(_small) { alignment = TextAnchor.MiddleRight };
            _row = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleLeft, fontSize = 15, padding = new RectOffset(44, 6, 2, 2),
                normal = { background = Tex(new Color(1f, 1f, 1f, 0.03f)), textColor = new Color(0.92f, 0.9f, 0.85f) },
                hover = { background = Tex(new Color(1f, 0.8f, 0.4f, 0.12f)), textColor = Color.white } };
            _rowSel = new GUIStyle(_row) { normal = { background = Tex(new Color(1f, 0.75f, 0.3f, 0.3f)), textColor = Color.white } };
            // tabs, chips and the ✕ look like the game's buttons (7b, 2026-12-01)
            _tab = Skin.TabOff(new GUIStyle(GUI.skin.button) { fontSize = 15 });
            _tabOn = Skin.TabOn(new GUIStyle(GUI.skin.button) { fontSize = 15 });
            _chip = Skin.TabOff(new GUIStyle(GUI.skin.button) { fontSize = 13, padding = new RectOffset(6, 6, 3, 3) });
            _close = Skin.Small(new GUIStyle(GUI.skin.button) { fontSize = 15 });
        }

        internal static void Draw()
        {
            if (!Open || Player.m_localPlayer == null) return;
            Styles();
            Skin.Push();
            float s = Screen.height / 1080f * Plugin.LogScale.Value;
            Matrix4x4 old = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(s, s, 1f));
            float sw = Screen.width / s, sh = Screen.height / s;
            Rect win = new Rect((sw - W) / 2f, (sh - H) / 2f, W, H);
            Skin.Back(win);   // textured back (7b step 3)

            GUILayout.BeginArea(new Rect(win.x + 14, win.y + 10, W - 28, H - 20));
            GUILayout.BeginHorizontal();
            GUILayout.Label("Ægir's Log", _title);
            GUILayout.FlexibleSpace();
            GUILayout.Label(_caught + " of " + All.Count + " fish caught   ·   " + Plugin.LogKey.Value + " or Esc to close", _small);
            if (GUILayout.Button("✕", _close, GUILayout.Width(32), GUILayout.Height(26))) Open = false;
            GUILayout.EndHorizontal();
            Rule(0.35f);
            GUILayout.Space(6);

            GUILayout.BeginHorizontal();
            // ---- left column: biome tabs and the fish
            GUILayout.BeginVertical(GUILayout.Width(470));
            GUILayout.BeginHorizontal();
            int col = 0;
            if (Tab("All", _biome == null)) { _biome = null; Filter(); _listScroll = Vector2.zero; }
            col++;
            foreach (string b in Biomes)
            {
                if (col % 5 == 0) { GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
                if (Tab(b, _biome == b)) { _biome = b; Filter(); _listScroll = Vector2.zero; }
                col++;
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4);
            _listScroll = GUILayout.BeginScrollView(_listScroll, false, true, GUIStyle.none, GUI.skin.verticalScrollbar, _panel);
            if (Shown.Count == 0) GUILayout.Label("Nothing here.", _small);
            string last = null;
            foreach (Entry e in Shown)
            {
                if (_biome == null && e.Biome != last) { last = e.Biome; GUILayout.Label(e.Biome, _small); }
                Journal.Entry j = Known(e);
                GUIContent c = new GUIContent(j.Seen ? e.Name : "???");
                Rect r = GUILayoutUtility.GetRect(c, _row, GUILayout.Height(36));
                if (GUI.Button(r, c, e == _sel ? _rowSel : _row)) { _sel = e; _detailScroll = Vector2.zero; }
                DrawSprite(new Rect(r.x + 6, r.y + 3, 30, 30), e.Icon, !j.Seen);
                // right side: the bait it likes once you know it, and your best one
                float x = r.xMax - 6;
                if (j.Caught)
                {
                    GUI.Label(new Rect(x - 120, r.y + 9, 120, 20), j.BestCm.ToString("0") + " cm", _right);
                    x -= 126;
                }
                if (j.Bait && e.Baits.Count > 0) DrawSprite(new Rect(x - 26, r.y + 5, 26, 26), e.Baits[0].Value, false);
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            GUILayout.Space(12);
            // ---- right column: the chosen fish
            GUILayout.BeginVertical(_panel);
            _detailScroll = GUILayout.BeginScrollView(_detailScroll);
            if (_sel == null) GUILayout.Label("Pick a fish on the left.\n\nA fish shows its name once it swims near your float, what it likes once it takes your bait, and its whole page once you land it (kept or let go).", _text);
            else Detail(_sel);
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
            Skin.Pop();
            GUI.matrix = old;
        }

        private static bool Tab(string label, bool on)
        {
            return GUILayout.Button(label, on ? _tabOn : _chip, GUILayout.Height(26), GUILayout.Width(88));
        }

        private static void Detail(Entry e)
        {
            Journal.Entry j = Known(e);
            GUILayout.BeginHorizontal();
            Rect ir = GUILayoutUtility.GetRect(96, 96, GUILayout.Width(96), GUILayout.Height(96));
            Skin.Slot(ir);
            DrawSprite(new Rect(ir.x + 6, ir.y + 6, 84, 84), e.Icon, !j.Seen);
            GUILayout.Space(10);
            GUILayout.BeginVertical();
            GUILayout.Label(j.Seen ? e.Name : "???", _title);
            GUILayout.Label(e.Biome + (j.Caught ? "   ·   caught" : j.Seen ? "   ·   seen, not caught yet" : "   ·   not seen yet"), _small);
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            GUILayout.Space(6);
            Rule(0.3f);
            GUILayout.Space(6);

            if (!j.Seen)
            {
                GUILayout.Label("Something swims in these waters that you have never seen. Cast your float where fish gather.", _text);
                return;
            }
            if (j.Caught && !string.IsNullOrEmpty(e.Desc) && !e.Desc.StartsWith("[")) { GUILayout.Label(e.Desc, _text); GUILayout.Space(8); }

            Head("Likes");
            if (!j.Bait) GUILayout.Label("You don't know yet. It hasn't taken your bait.", _small);
            else
                foreach (KeyValuePair<string, Sprite> b in e.Baits)
                {
                    GUILayout.BeginHorizontal();
                    Rect br = GUILayoutUtility.GetRect(28, 28, GUILayout.Width(28), GUILayout.Height(28));
                    DrawSprite(br, b.Value, false);
                    GUILayout.Label(b.Key, _text);
                    GUILayout.EndHorizontal();
                }

            Dishes.Dish dish = Plugin.Dishes.Value ? Dishes.ForFish(e.Id) : null;
            if (dish != null)
            {
                GUILayout.Space(10);
                Head("Dish");
                GUILayout.Label(j.Caught ? dish.Title + " (cauldron). " + dish.Bonus : "Catch one to learn a " + dish.Biome + " dish.", _text);
            }

            GUILayout.Space(10);
            Head("Your catches");
            if (!j.Caught)
            {
                GUILayout.Label("None yet." + (j.Escaped > 0 ? "  " + j.Escaped + " got away." : ""), _small);
                Records(e);
                return;
            }
            Line("Kept", j.Kept.ToString());
            Line("Let go", j.Released.ToString());
            Line("Got away", j.Escaped.ToString());
            GUILayout.Space(10);
            Head("Your best");
            Line("Longest", j.BestCm.ToString("0.0") + " cm");
            Line("Heaviest", Journal.Weight(j.BestKg));
            Records(e);
        }

        // the world records of this fish (FishRecords): the heaviest each angler landed here, passed along between anglers
        private static void Records(Entry e)
        {
            GUILayout.Space(10);
            Head("World records");
            List<FishRecords.Entry> list = FishRecords.For(e.Id);
            if (list.Count == 0) { GUILayout.Label("No one has landed one on this world yet.", _small); return; }
            long me = Player.m_localPlayer != null ? Player.m_localPlayer.GetPlayerID() : 0L;
            long today = FishRecords.Today();
            for (int i = 0; i < list.Count && i < 10; i++)
            {
                FishRecords.Entry r = list[i];
                Rect row = GUILayoutUtility.GetRect(10f, 26f, GUILayout.ExpandWidth(true), GUILayout.Height(26f));
                if (r.Id == me) GUI.Box(row, GUIContent.none, _rowSel);
                Color keep = GUI.color;
                GUI.color = i == 0 ? new Color(1f, 0.84f, 0.3f) : i == 1 ? new Color(0.8f, 0.82f, 0.86f) : i == 2 ? new Color(0.85f, 0.55f, 0.3f) : new Color(0.7f, 0.68f, 0.62f);
                GUI.Label(new Rect(row.x + 6, row.y + 3, 26, 20), (i + 1).ToString(), _text);
                GUI.color = keep;
                GUI.Label(new Rect(row.x + 32, row.y + 3, row.width - 260, 20), r.Name + (r.Id == me ? "  (you)" : ""), _text);
                GUI.Label(new Rect(row.xMax - 226, row.y + 3, 80, 20), Journal.Weight(r.Kg), _text);
                GUI.Label(new Rect(row.xMax - 146, row.y + 3, 60, 20), r.Cm.ToString("0") + " cm", _small);
                long d = today - r.Day;
                GUI.Label(new Rect(row.xMax - 86, row.y + 5, 80, 20), d <= 0 ? "today" : d == 1 ? "yesterday" : d + " days ago", _right);
            }
            GUILayout.Label("Records pass from angler to angler when you meet.", _small);
        }

        // the Recipe Book's step 2: a gold rule across the column, and a section heading with a short rule under it
        private static void Rule(float alpha)
        {
            Rect r = GUILayoutUtility.GetRect(1f, 1f, GUILayout.ExpandWidth(true), GUILayout.Height(1f));
            Skin.Line(r, new Color(Skin.Gold.r, Skin.Gold.g, Skin.Gold.b, alpha));
        }

        private static void Head(string text)
        {
            GUILayout.Label(text, _head);
            Rect r = GUILayoutUtility.GetRect(1f, 1f, GUILayout.ExpandWidth(true), GUILayout.Height(1f));
            Skin.Line(new Rect(r.x, r.y, Mathf.Min(r.width, 160f), 1f), new Color(Skin.Gold.r, Skin.Gold.g, Skin.Gold.b, 0.45f));
            GUILayout.Space(4);
        }

        private static void Line(string what, string value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(what, _text, GUILayout.Width(140));
            GUILayout.Label(value, _text);
            GUILayout.EndHorizontal();
        }

        // ------------------------------------------------------------ helpers

        private static string L(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return Localization.instance != null ? Localization.instance.Localize(s) : s;
        }

        // shadow: a fish you haven't seen is a black shape
        internal static void DrawSprite(Rect r, Sprite sp, bool shadow)
        {
            if (sp == null || sp.texture == null) return;
            Texture2D t = sp.texture;
            Rect tr = sp.textureRect;
            Color keep = GUI.color;
            if (shadow) GUI.color = new Color(0f, 0f, 0f, 0.9f);
            GUI.DrawTextureWithTexCoords(r, t, new Rect(tr.x / t.width, tr.y / t.height, tr.width / t.width, tr.height / t.height));
            GUI.color = keep;
        }

        internal static Texture2D Tex(Color c)
        {
            Texture2D t = new Texture2D(1, 1);
            t.SetPixel(0, 0, c);
            t.Apply();
            t.hideFlags = HideFlags.HideAndDontSave;   // else the game's clean-up of unused textures deletes it (the Recipe Book lost its background)
            return t;
        }

        // ---- while the log or the wheel is open: free mouse, no walking, looking, zooming or hotkeys; Esc closes it

        internal static bool Busy { get { return Open || KeepWheel.Open || RodWindow.Open; } }

        [HarmonyPatch(typeof(GameCamera), "UpdateMouseCapture"), HarmonyPostfix]
        private static void FreeCursor()
        {
            if (!Busy) return;
            ZCursor.LockState = CursorLockMode.None;
            ZCursor.Show();
        }

        [HarmonyPatch(typeof(PlayerController), "TakeInput"), HarmonyPrefix]
        private static bool NoControl(ref bool __result)
        {
            if (!Busy) return true;
            __result = false;
            return false;
        }

        [HarmonyPatch(typeof(Player), "TakeInput"), HarmonyPrefix]
        private static bool NoHotkeys(ref bool __result)
        {
            if (!Busy) return true;
            __result = false;
            return false;
        }

        [HarmonyPatch(typeof(ZInput), "GetMouseScrollWheel"), HarmonyPrefix]
        private static bool NoZoom(ref float __result)
        {
            if (!Busy) return true;
            __result = 0f;
            return false;
        }

        [HarmonyPatch(typeof(ZInput), "Internal_GetMouseScrollWheel"), HarmonyPrefix]
        private static bool NoZoomInner(ref float __result) { return NoZoom(ref __result); }

        [HarmonyPatch(typeof(Menu), "Update"), HarmonyPrefix]
        private static bool EscCloses()
        {
            if (Busy && ZInput.GetKeyDown(KeyCode.Escape)) { Open = false; KeepWheel.Open = false; RodWindow.Close(); return false; }
            return true;
        }
    }
}
