using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Tidekeeper
{
    // Working on the rod at a Rod Stand (the plan's phase B; the user, 2026-11-26: "you'd see the rod standing in
    // it, in the game, not a window in your face"). E on the stand: your rod stands up in it, the camera glides
    // behind your shoulder to frame it, and four small slots appear on screen beside the rod's parts, following it:
    // the grip at the base, the reel just above, the line along it and the hook at the tip. Click a slot to see the
    // parts in your bag that fit it. Esc, right click or E leaves; the rod is back with you (it never left the bag).
    [HarmonyPatch]
    internal static class RodWindow
    {
        internal static bool Open;
        private static RodStand _stand;
        private static readonly List<ItemDrop.ItemData> Rods = new List<ItemDrop.ItemData>();
        private static ItemDrop.ItemData _rod;
        private static float _openedAt, _closingAt = -1f;
        private static int _pick = -1;        // the slot whose list is open
        private static int _hoverSlot = -1;

        // where each slot sits along the rod (0 base, 1 tip) and on which side of it
        private static readonly float[] Along = { 0.55f, 0.2f, 0.07f, 0.97f };   // Line, Reel, Grip, Hook (Parts.Slots order)
        private static readonly float[] Side = { 1f, -1f, 1f, -1f };

        private static Vector3 _side = Vector3.forward;

        internal static void Show(RodStand stand)
        {
            Player p = Player.m_localPlayer;
            if (p == null || stand == null || Open) return;
            FindRods(p);
            if (Rods.Count == 0)
            {
                p.Message(MessageHud.MessageType.Center, "Bring a fishing rod (not the primitive one) to fit parts");
                return;
            }
            ItemDrop.ItemData w = p.GetCurrentWeapon();
            _rod = Rods.Contains(w) ? w : Rods[0];
            _stand = stand;
            // the side of the stand you came from, along its front axis (the rod leans across it, so the lean shows)
            Vector3 f = stand.transform.forward;
            Vector3 toYou = p.transform.position - stand.transform.position;
            _side = Vector3.Dot(f, toYou) >= 0f ? f : -f;
            Open = true;
            _openedAt = Time.time;
            _closingAt = -1f;
            _pick = -1;
            _stand.ShowRod(_rod);
        }

        internal static void Close()
        {
            if (!Open) return;
            if (_stand != null) _stand.HideRod();
            Open = false;
            _stand = null;
            _pick = -1;
            _closingAt = Time.time;   // the camera glides back
        }

        private static void FindRods(Player p)
        {
            Rods.Clear();
            foreach (ItemDrop.ItemData it in p.GetInventory().GetAllItems()) if (Parts.Takes(it)) Rods.Add(it);
        }

        internal static void Update()
        {
            if (!Open) return;
            Player p = Player.m_localPlayer;
            if (p == null || p.IsDead() || _stand == null || InventoryGui.IsVisible() || Menu.IsVisible()
                || Vector3.Distance(p.transform.position, _stand.transform.position) > 6f) { Close(); return; }
            if (_rod == null || !p.GetInventory().ContainsItem(_rod))
            {
                FindRods(p);
                if (Rods.Count == 0) { Close(); return; }
                _rod = Rods[0];
                _stand.ShowRod(_rod);
            }
            // E again leaves (not the press that opened it: 0.4 s, the window standard)
            if (Time.time - _openedAt > 0.4f && ZInput.GetButtonDown("Use")) { Close(); return; }
        }

        // ------------------------------------------------------------ the camera: behind your shoulder, framing the rod

        private static Vector3 _camPos;
        private static Quaternion _camRot;

        [HarmonyPatch(typeof(GameCamera), "GetCameraPosition"), HarmonyPostfix]
        private static void Frame(ref Vector3 pos, ref Quaternion rot)
        {
            float k;
            if (Open && _stand != null)
            {
                Vector3 bottom, top;
                if (!_stand.RodEnds(out bottom, out top)) return;
                Vector3 mid = (bottom + top) / 2f;
                float len = Vector3.Distance(bottom, top);
                // test 2 of the stand (the user: "it seems to depend on where I look when I use it"): the camera
                // was set from where you stood, every frame. Now always the same side of the stand, turning with it
                float back = Mathf.Max(2.6f, len * 0.95f);
                _camPos = mid + _side * back + Vector3.up * 0.15f;
                _camRot = Quaternion.LookRotation(mid - _camPos);
                k = Ease((Time.time - _openedAt) / 0.6f);
            }
            else if (_closingAt >= 0f && Time.time - _closingAt < 0.5f) k = 1f - Ease((Time.time - _closingAt) / 0.5f);
            else return;
            pos = Vector3.Lerp(pos, _camPos, k);
            rot = Quaternion.Slerp(rot, _camRot, k);
        }

        private static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        // ------------------------------------------------------------ fitting

        private static void Fit(Player p, Parts.Slot s, ItemDrop.ItemData part, int tier)
        {
            Inventory inv = p.GetInventory();
            if (!inv.ContainsItem(part) || !inv.ContainsItem(_rod)) return;
            int old = Parts.TierOn(_rod, s);
            inv.RemoveItem(part, 1);
            Parts.Set(_rod, s, tier);
            if (old > 0) Give(p, s, old);
            Changed();
            Plugin.Detail("[parts] fitted " + Parts.PartName(s, tier) + (old > 0 ? " (gave back " + Parts.PartName(s, old) + ")" : ""));
        }

        private static void TakeOff(Player p, Parts.Slot s)
        {
            int old = Parts.TierOn(_rod, s);
            if (old <= 0 || !p.GetInventory().ContainsItem(_rod)) return;
            Parts.Set(_rod, s, 0);
            Give(p, s, old);
            Changed();
            Plugin.Detail("[parts] took off " + Parts.PartName(s, old));
        }

        // the rod's look follows (the stand's model and the one in your hand), with the sound of work
        private static void Changed()
        {
            if (_stand != null) _stand.ShowRod(_rod);
            RodLook.RefreshHand();
            Click();
        }

        // a short sound of work: the game's own crafting sound at the stand
        private static void Click()
        {
            GameObject wb = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab("piece_workbench") : null;
            CraftingStation cs = wb != null ? wb.GetComponent<CraftingStation>() : null;
            if (cs != null && cs.m_craftItemDoneEffects != null && _stand != null)
                cs.m_craftItemDoneEffects.Create(_stand.transform.position + Vector3.up, Quaternion.identity, null, 1f, -1, ZDOID.None);
        }

        private static void Give(Player p, Parts.Slot s, int tier)
        {
            GameObject prefab = Parts.Prefab(s, tier);
            if (prefab == null) return;
            Inventory inv = p.GetInventory();
            if (inv.CanAddItem(prefab, 1) && inv.AddItem(prefab, 1)) return;
            Object.Instantiate(prefab, p.transform.position + p.transform.forward + Vector3.up, Quaternion.identity);   // the bag is full: at your feet
        }

        // ------------------------------------------------------------ drawing

        private static Texture2D _dot, _box;

        private static Texture2D Dot()
        {
            if (_dot != null) return _dot;
            const int n = 32;
            _dot = new Texture2D(n, n, TextureFormat.ARGB32, false);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                    _dot.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((1f - d) * 3f) * Mathf.Clamp01(1.2f - d)));
                }
            _dot.Apply();
            _dot.hideFlags = HideFlags.HideAndDontSave;
            return _dot;
        }

        // a rounded box with a thin edge
        private static Texture2D Box()
        {
            if (_box != null) return _box;
            const int n = 64;
            const float c = 9f;
            _box = new Texture2D(n, n, TextureFormat.ARGB32, false);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Max(c - x, x - (n - 1 - c)));
                    float dy = Mathf.Max(0f, Mathf.Max(c - y, y - (n - 1 - c)));
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(c - d + 0.5f);
                    bool edge = d > c - 2.5f || x < 2 || y < 2 || x > n - 3 || y > n - 3;
                    _box.SetPixel(x, y, edge ? new Color(1f, 0.82f, 0.45f, a) : new Color(0.07f, 0.06f, 0.05f, 0.88f * a));
                }
            _box.Apply();
            _box.hideFlags = HideFlags.HideAndDontSave;
            return _box;
        }

        internal static void Draw()
        {
            if (!Open || _rod == null || _stand == null) return;
            Player p = Player.m_localPlayer;
            Camera cam = GameCamera.instance != null ? GameCamera.instance.GetComponent<Camera>() : Camera.main;
            Vector3 bottom, top;
            if (p == null || cam == null || !_stand.RodEnds(out bottom, out top)) return;
            LogBook.Styles();
            Skin.Push();
            float s = Screen.height / 1080f;
            float fade = Ease((Time.time - _openedAt) / 0.5f);
            Color keep = GUI.color;

            Vector2 sb = ToScreen(cam, bottom), st = ToScreen(cam, top);
            Vector2 rodDir = (st - sb).sqrMagnitude > 1f ? (st - sb).normalized : Vector2.up;
            Vector2 across = new Vector2(-rodDir.y, rodDir.x);   // to the right of the rod on screen
            if (across.x < 0f) across = -across;
            float size = 76f * s;
            _hoverSlot = -1;
            Rect[] boxes = new Rect[Parts.Slots.Length];
            Vector2 mouse = Event.current.mousePosition;
            for (int i = 0; i < Parts.Slots.Length; i++)
            {
                Vector2 at = Vector2.Lerp(sb, st, Along[i]);
                Vector2 c = at + across * Side[i] * (110f * s);
                boxes[i] = new Rect(c.x - size / 2f, c.y - size / 2f, size, size);
                if (boxes[i].Contains(mouse)) _hoverSlot = i;
                // the part on the rod: a glowing dot, a thin line to its slot
                GUI.color = new Color(1f, 0.82f, 0.45f, 0.55f * fade);
                Line(at, c, 2f * s);
                GUI.color = new Color(1f, 0.85f, 0.5f, (0.7f + 0.3f * Mathf.Sin(Time.time * 3f + i)) * fade);
                GUI.DrawTexture(new Rect(at.x - 9f * s, at.y - 9f * s, 18f * s, 18f * s), Dot());
            }
            for (int i = 0; i < Parts.Slots.Length; i++) SlotBox(p, i, boxes[i], s, fade);
            Card(p, s, fade, boxes);
            if (_pick >= 0) PickList(p, _pick, boxes[_pick], s);
            else if (_hoverSlot >= 0) Hint(_hoverSlot, boxes[_hoverSlot], s);
            GUI.color = keep;
            Skin.Pop();
        }

        private static Vector2 ToScreen(Camera cam, Vector3 w)
        {
            Vector3 v = cam.WorldToScreenPoint(w);
            return new Vector2(v.x, UnityEngine.Screen.height - v.y);
        }

        private static void Line(Vector2 a, Vector2 b, float width)
        {
            Matrix4x4 m = GUI.matrix;
            float ang = Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg;
            float len = Vector2.Distance(a, b);
            GUIUtility.RotateAroundPivot(ang, a);
            GUI.DrawTexture(new Rect(a.x, a.y - width / 2f, len, width), Texture2D.whiteTexture);
            GUI.matrix = m;
        }

        private static void SlotBox(Player p, int i, Rect r, float s, float fade)
        {
            Parts.Slot slot = Parts.Slots[i];
            int on = Parts.TierOn(_rod, slot);
            bool hot = _hoverSlot == i || _pick == i;
            Rect rr = hot ? new Rect(r.x - 5f * s, r.y - 5f * s, r.width + 10f * s, r.height + 10f * s) : r;
            GUI.color = new Color(1f, 1f, 1f, fade);
            GUI.DrawTexture(rr, Box());
            float pad = rr.width * 0.14f;
            Rect ir = new Rect(rr.x + pad, rr.y + pad, rr.width - pad * 2f, rr.height - pad * 2f);
            if (on > 0)
            {
                GameObject pf = Parts.Prefab(slot, on);
                if (pf != null) LogBook.DrawSprite(ir, pf.GetComponent<ItemDrop>().m_itemData.GetIcon(), false);
            }
            else
            {
                // empty: the slot's own shape, faint
                GUI.color = new Color(1f, 1f, 1f, 0.22f * fade);
                GUI.DrawTexture(ir, PartIcons.Empty(slot));
                GUI.color = new Color(1f, 1f, 1f, fade);
            }
            Shadowed(new Rect(rr.x - 30f * s, rr.yMax + 2f * s, rr.width + 60f * s, 28f * s), Parts.SlotName(slot), Centered(LogBook._head, 17), new Color(1f, 0.86f, 0.5f, fade));
            if (Event.current.type == EventType.MouseDown && r.Contains(Event.current.mousePosition))
            {
                if (Event.current.button == 0) _pick = _pick == i ? -1 : i;
                else if (Event.current.button == 1) { TakeOff(p, slot); _pick = -1; }   // the user: right click takes it off
                Event.current.Use();
            }
        }

        private static GUIStyle _cardTitle;

        private static readonly Dictionary<GUIStyle, GUIStyle> CenteredOf = new Dictionary<GUIStyle, GUIStyle>();

        // test 1 of the stand (the user: "the text is a bit squashed"): bigger, in rects tall enough for the font
        private static GUIStyle Centered(GUIStyle from, int size)
        {
            GUIStyle c;
            if (!CenteredOf.TryGetValue(from, out c) || c.font != from.font) { c = new GUIStyle(from) { alignment = TextAnchor.MiddleCenter, wordWrap = false, clipping = TextClipping.Overflow }; CenteredOf[from] = c; }
            c.fontSize = Mathf.RoundToInt(size * UnityEngine.Screen.height / 1080f);
            return c;
        }

        private static void Shadowed(Rect r, string text, GUIStyle st, Color col)
        {
            Color keep = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.85f * col.a);
            GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), text, st);
            GUI.color = col;
            GUI.Label(r, text, st);
            GUI.color = keep;
        }

        // the name of the part (or the empty slot) when the mouse is on it
        private static void Hint(int i, Rect r, float s)
        {
            Parts.Slot slot = Parts.Slots[i];
            int on = Parts.TierOn(_rod, slot);
            string title = on > 0 ? Parts.PartName(slot, on) : Parts.SlotName(slot) + ": empty";
            string body = on > 0 ? Parts.Effect(slot, on) : "Click to fit a " + Parts.SlotName(slot).ToLowerInvariant() + ".";
            float w = 340f * s, h = 78f * s;
            Rect b = new Rect(Side[i] > 0 ? r.xMax + 12f * s : r.x - w - 12f * s, r.center.y - h / 2f, w, h);
            GUI.color = Color.white;
            GUI.Box(b, GUIContent.none, LogBook._bg);
            Scaled(LogBook._head, 18, s);
            GUI.Label(new Rect(b.x + 12f * s, b.y + 8f * s, w - 24f * s, 30f * s), title, LogBook._head);
            Scaled(LogBook._small, 15, s);
            GUI.Label(new Rect(b.x + 12f * s, b.y + 40f * s, w - 24f * s, 30f * s), body, LogBook._small);
            Unscale();
        }

        // the parts in your bag that fit this slot, beside it
        private static void PickList(Player p, int i, Rect r, float s)
        {
            Parts.Slot slot = Parts.Slots[i];
            int on = Parts.TierOn(_rod, slot);
            Dictionary<int, ItemDrop.ItemData> have = new Dictionary<int, ItemDrop.ItemData>();
            foreach (ItemDrop.ItemData it in p.GetInventory().GetAllItems())
            {
                Parts.Slot ps;
                int t;
                if (Parts.IsPart(it, out ps, out t) && ps == slot && t != on && !have.ContainsKey(t)) have[t] = it;
            }
            List<int> tiers = new List<int>(have.Keys);
            tiers.Sort();
            float rowH = 56f * s, w = 420f * s;
            int rows = tiers.Count + (on > 0 ? 1 : 0);
            float h = 42f * s + Mathf.Max(1, rows) * rowH + 10f * s;
            Rect b = new Rect(Side[i] > 0 ? r.xMax + 12f * s : r.x - w - 12f * s, Mathf.Clamp(r.center.y - h / 2f, 10f, UnityEngine.Screen.height - h - 10f), w, h);
            GUI.color = Color.white;
            GUI.Box(b, GUIContent.none, LogBook._bg);
            GUI.Box(b, GUIContent.none, LogBook._bg);
            Scaled(LogBook._head, 18, s);
            GUI.Label(new Rect(b.x + 12f * s, b.y + 8f * s, w - 24f * s, 30f * s), Parts.SlotName(slot), LogBook._head);
            Scaled(LogBook._row, 16, s);
            Scaled(LogBook._small, 14, s);
            Scaled(LogBook._text, 16, s);
            float y = b.y + 42f * s;
            if (rows == 0) GUI.Label(new Rect(b.x + 12f * s, y + 10f * s, w - 24f * s, 30f * s), "No " + Parts.SlotName(slot).ToLowerInvariant() + " in your bag. Make one at the forge.", LogBook._small);
            foreach (int t in tiers)
            {
                Rect row = new Rect(b.x + 8f * s, y, w - 16f * s, rowH - 4f * s);
                if (GUI.Button(row, GUIContent.none, LogBook._row)) { Fit(p, slot, have[t], t); _pick = -1; }
                LogBook.DrawSprite(new Rect(row.x + 6f * s, row.y + 4f * s, row.height - 8f * s, row.height - 8f * s), have[t].GetIcon(), false);
                GUI.Label(new Rect(row.x + row.height + 6f * s, row.y + 3f * s, row.width - row.height - 10f * s, 26f * s), Parts.PartName(slot, t), LogBook._text);
                GUI.Label(new Rect(row.x + row.height + 6f * s, row.y + 27f * s, row.width - row.height - 10f * s, 22f * s), Parts.Effect(slot, t), LogBook._small);
                y += rowH;
            }
            if (on > 0)
            {
                Rect row = new Rect(b.x + 8f * s, y, w - 16f * s, rowH - 4f * s);
                if (GUI.Button(row, "Take off the " + Parts.PartName(slot, on), LogBook._row)) { TakeOff(p, slot); _pick = -1; }
            }
            Unscale();
        }

        // at the bottom: which rod, what it holds, how to leave
        // smaller than at first and out of the slots' way (the user, 2026-12-01: "the bottom window is too big and
        // covers the Grip text"): if it would cover a slot or its name, it moves to the left of it
        private static void Card(Player p, float s, float fade, Rect[] boxes)
        {
            float w = 430f * s, h = (Rods.Count > 1 ? 120f : 90f) * s;
            Rect b = new Rect((UnityEngine.Screen.width - w) / 2f, UnityEngine.Screen.height - h - 24f * s, w, h);
            foreach (Rect box in boxes)
            {
                Rect named = new Rect(box.x - 34f * s, box.y - 6f * s, box.width + 68f * s, box.height + 42f * s);   // the slot, its name under it
                if (named.Overlaps(b)) b.x = Mathf.Min(b.x, named.x - w - 12f * s);
            }
            b.x = Mathf.Max(16f * s, b.x);
            GUI.color = new Color(1f, 1f, 1f, fade);
            Skin.Back(b);
            if (_cardTitle == null || _cardTitle.font != LogBook._title.font) _cardTitle = new GUIStyle(LogBook._title) { alignment = TextAnchor.UpperCenter };
            _cardTitle.fontSize = Mathf.RoundToInt(20 * s);
            GUI.Label(new Rect(b.x, b.y + 6f * s, w, 30f * s), Localization.instance.Localize(_rod.m_shared.m_name), _cardTitle);
            GUI.Label(new Rect(b.x, b.y + 36f * s, w, 22f * s), Parts.Holds(Rod.Tier(_rod)), Centered(LogBook._text, 15));
            GUI.Label(new Rect(b.x, b.y + 58f * s, w, 18f * s), "Click a slot to fit a part  ·  right click takes it off", Centered(LogBook._small, 13));
            GUI.Label(new Rect(b.x, b.y + 72f * s, w, 18f * s), "Esc or E to leave", Centered(LogBook._small, 13));
            if (Rods.Count > 1)
            {
                Scaled(LogBook._chip, 13, s);
                float bw = 140f * s;
                if (GUI.Button(new Rect(b.center.x - bw - 4f * s, b.y + 90f * s, bw, 24f * s), "< previous rod", LogBook._chip)) Next(-1);
                if (GUI.Button(new Rect(b.center.x + 4f * s, b.y + 90f * s, bw, 24f * s), "next rod >", LogBook._chip)) Next(1);
                Unscale();
            }
        }

        private static void Next(int d)
        {
            int i = Rods.IndexOf(_rod);
            _rod = Rods[((i < 0 ? 0 : i) + d + Rods.Count) % Rods.Count];
            _pick = -1;
            if (_stand != null) _stand.ShowRod(_rod);
        }

        // the window styles are sized for the window's own scale: here they follow the screen
        private static readonly Dictionary<GUIStyle, int> Sizes = new Dictionary<GUIStyle, int>();

        private static void Scaled(GUIStyle st, int size, float s)
        {
            if (!Sizes.ContainsKey(st)) Sizes[st] = st.fontSize;
            st.fontSize = Mathf.RoundToInt(size * s);
        }

        private static void Unscale()
        {
            foreach (KeyValuePair<GUIStyle, int> kv in Sizes) kv.Key.fontSize = kv.Value;
            Sizes.Clear();
        }
    }
}
