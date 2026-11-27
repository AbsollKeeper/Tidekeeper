using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Tidekeeper
{
    // The Bait Pouch (the user, 2026-11-26, "like the pouch we made for the other mod", QuiverWheel's Manual Satchel):
    // an item (a copy of the leather scraps with its own name and icon) with one pocket per bait of the game, each
    // stacking. Right-click it in the bag to open it where a chest opens (again to close); drag baits in, each lands in
    // its own pocket; "Place stacks" moves every bait from the bag into it. What it holds is saved in the pouch itself
    // (its custom data), so it goes wherever the pouch goes. Fishing counts the first pouch in the bag (Baits.All).
    // Made at the workbench: 4 leather scraps and 2 deer hides.
    [HarmonyPatch]
    internal static class Pouch
    {
        internal const string PrefabName = "TK_BaitPouch";
        private const string DataKey = "felih.Tidekeeper.baits";
        private const string Title = "Bait Pouch";
        internal static readonly string[] Kinds = { "FishingBait", "FishingBaitForest", "FishingBaitSwamp", "FishingBaitCave", "FishingBaitPlains",
                                                    "FishingBaitOcean", "FishingBaitMistlands", "FishingBaitAshlands", "FishingBaitDeepNorth" };
        private const int W = 5, H = 2;   // one pocket per bait, one spare for a bait from another mod
        private static GameObject _prefab, _holder;
        private static readonly Dictionary<ItemDrop.ItemData, Inventory> _inv = new Dictionary<ItemDrop.ItemData, Inventory>();

        internal static bool Is(ItemDrop.ItemData item)
        {
            return item != null && item.m_dropPrefab != null && Utils.GetPrefabName(item.m_dropPrefab.name) == PrefabName;
        }

        internal static ItemDrop.ItemData Find(Player p)
        {
            if (p == null) return null;
            foreach (ItemDrop.ItemData it in p.GetInventory().GetAllItems()) if (Is(it)) return it;
            return null;
        }

        internal static Inventory InBag(Player p) { return Of(Find(p)); }

        private static Vector2i CellOf(ItemDrop.ItemData bait)
        {
            int k = bait != null && bait.m_dropPrefab != null ? Array.IndexOf(Kinds, bait.m_dropPrefab.name) : -1;
            if (k < 0) k = W * H - 1;
            return new Vector2i(k % W, k / W);
        }

        internal static Inventory Of(ItemDrop.ItemData bag)
        {
            if (bag == null) return null;
            Inventory inv;
            if (_inv.TryGetValue(bag, out inv)) return inv;
            inv = new Inventory(Title, null, W, H);
            string data;
            if (bag.m_customData != null && bag.m_customData.TryGetValue(DataKey, out data) && !string.IsNullOrEmpty(data))
            {
                try { inv.Load(new ZPackage(data)); }
                catch (Exception e)
                {
                    Plugin.Log.LogError("Could not read a Bait Pouch (left as it was): " + e.Message);
                    return null;
                }
            }
            ItemDrop.ItemData owner = bag;
            Inventory self = inv;
            inv.m_onChanged = delegate { Save(owner, self); };
            _inv[bag] = inv;
            if (_inv.Count > 16) Forget(bag);
            return inv;
        }

        private static void Forget(ItemDrop.ItemData keep)
        {
            List<ItemDrop.ItemData> old = new List<ItemDrop.ItemData>();
            foreach (ItemDrop.ItemData k in _inv.Keys) if (k != keep && k != _openBag) old.Add(k);
            foreach (ItemDrop.ItemData k in old) _inv.Remove(k);
        }

        private static void Save(ItemDrop.ItemData bag, Inventory inv)
        {
            if (bag.m_customData == null) bag.m_customData = new Dictionary<string, string>();
            ZPackage pkg = new ZPackage();
            inv.Save(pkg);
            bag.m_customData[DataKey] = pkg.GetBase64();
        }

        // ---- the item ----

        [HarmonyPatch(typeof(ZNetScene), "Awake"), HarmonyPostfix]
        private static void SceneAwake(ZNetScene __instance)
        {
            GameObject p = Build(__instance.m_prefabs.Find(g => g != null && g.name == "LeatherScraps"));
            if (p == null) { Plugin.Log.LogWarning("Could not make the Bait Pouch: no leather scraps found."); return; }
            if (!__instance.m_prefabs.Contains(p)) __instance.m_prefabs.Add(p);
            FieldInfo named = AccessTools.Field(typeof(ZNetScene), "m_namedPrefabs");
            Dictionary<int, GameObject> map = named != null ? named.GetValue(__instance) as Dictionary<int, GameObject> : null;
            if (map != null) map[PrefabName.GetStableHashCode()] = p;
            Register(ObjectDB.instance);
        }

        [HarmonyPatch(typeof(ObjectDB), "Awake"), HarmonyPostfix]
        private static void DbAwake(ObjectDB __instance) { Register(__instance); }

        [HarmonyPatch(typeof(ObjectDB), "CopyOtherDB"), HarmonyPostfix]
        private static void DbCopy(ObjectDB __instance) { Register(__instance); }

        private static GameObject Build(GameObject src)
        {
            if (_prefab != null) return _prefab;
            if (src == null) return null;
            if (_holder == null)
            {
                _holder = new GameObject("Tidekeeper_Prefabs");
                _holder.SetActive(false);
                Object.DontDestroyOnLoad(_holder);
            }
            GameObject p = Object.Instantiate(src, _holder.transform, false);
            p.name = PrefabName;
            ItemDrop drop = p.GetComponent<ItemDrop>();
            drop.m_itemData.m_dropPrefab = p;
            ItemDrop.ItemData.SharedData sh = drop.m_itemData.m_shared;
            ItemDrop.ItemData.SharedData mine = (ItemDrop.ItemData.SharedData)AccessTools.Method(typeof(object), "MemberwiseClone").Invoke(sh, null);
            drop.m_itemData.m_shared = mine;
            mine.m_name = Title;
            mine.m_description = "A small leather pouch with a pocket for every kind of fishing bait. Right-click it to open it. "
                + "While it is in your bag, a fish that likes any bait in it (or in your bag) will bite, and only that bait is used up when you hook it.";
            mine.m_itemType = ItemDrop.ItemData.ItemType.Material;
            mine.m_maxStackSize = 1;
            mine.m_weight = 0.5f;
            mine.m_teleportable = true;
            mine.m_value = 0;
            mine.m_icons = new[] { Icon() };
            _prefab = p;
            Plugin.Detail("[pouch] item made from " + src.name);
            return p;
        }

        private static void Register(ObjectDB db)
        {
            if (db == null || db.m_items == null || db.m_items.Count == 0) return;
            GameObject p = Build(db.m_items.Find(g => g != null && g.name == "LeatherScraps"));
            if (p == null) return;
            if (!db.m_items.Contains(p))
            {
                db.m_items.Add(p);
                MethodInfo upd = AccessTools.Method(typeof(ObjectDB), "UpdateRegisters");
                if (upd != null) upd.Invoke(db, null);
            }
            AddRecipe(db, p.GetComponent<ItemDrop>());
        }

        private static void AddRecipe(ObjectDB db, ItemDrop drop)
        {
            GameObject sp = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab("piece_workbench") : null;
            CraftingStation station = sp != null ? sp.GetComponent<CraftingStation>() : null;
            if (station == null) return;   // stations not known yet: again when ZNetScene wakes up
            List<Piece.Requirement> reqs = new List<Piece.Requirement>();
            foreach (string[] kv in new[] { new[] { "LeatherScraps", "4" }, new[] { "DeerHide", "2" } })
            {
                GameObject ip = db.GetItemPrefab(kv[0]);
                if (ip != null) reqs.Add(new Piece.Requirement { m_resItem = ip.GetComponent<ItemDrop>(), m_amount = int.Parse(kv[1]), m_recover = true });
            }
            Recipe recipe = db.m_recipes.Find(r => r != null && r.m_item == drop);
            if (recipe == null)
            {
                recipe = ScriptableObject.CreateInstance<Recipe>();
                recipe.name = "Recipe_" + PrefabName;
                db.m_recipes.Add(recipe);
            }
            recipe.m_item = drop;
            recipe.m_amount = 1;
            recipe.m_enabled = true;
            recipe.m_craftingStation = station;
            recipe.m_minStationLevel = 1;
            recipe.m_resources = reqs.ToArray();
        }

        private static Sprite _icon;

        // a round leather pouch tied at the neck, with a little fish hook hanging from the cord
        private static Sprite Icon()
        {
            if (_icon != null) return _icon;
            const int n = 64;
            Texture2D t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            Color dark = new Color(0.28f, 0.17f, 0.09f), mid = new Color(0.52f, 0.34f, 0.18f), light = new Color(0.68f, 0.47f, 0.26f);
            Color cord = new Color(0.82f, 0.70f, 0.45f), metal = new Color(0.78f, 0.80f, 0.84f);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    Color c = Color.clear;
                    float fx = x + 0.5f, fy = y + 0.5f;
                    // body: a wide ellipse
                    float ex = (fx - 32f) / 22f, ey = (fy - 24f) / 18f;
                    float e = ex * ex + ey * ey;
                    if (e < 1f) c = e > 0.82f ? dark : (fx < 28f && fy > 28f ? light : mid);
                    // neck and frill above the tie
                    if (fx > 24f && fx < 40f && fy > 38f && fy < 48f) c = (fy > 45f || fx < 26f || fx > 38f) ? dark : light;
                    if (fx > 21f && fx < 43f && fy > 47f && fy < 52f) c = dark;
                    // the cord
                    if (fx > 23f && fx < 41f && fy > 39.5f && fy < 42.5f) c = cord;
                    // a hook hanging at the right
                    float hd = Vector2.Distance(new Vector2(fx, fy), new Vector2(47f, 33f));
                    if (fx > 45.5f && fx < 48f && fy > 33f && fy < 41f) c = metal;
                    if (fy < 33f && hd > 3.2f && hd < 5.2f && fx > 42f) c = metal;
                    t.SetPixel(x, y, c);
                }
            t.Apply();
            _icon = Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
            _icon.name = "TK_BaitPouchIcon";
            return _icon;
        }

        // ---- opened where a chest opens ----

        private static ItemDrop.ItemData _openBag;
        private static Inventory _openInv;
        private static readonly FieldInfo GridF = AccessTools.Field(typeof(InventoryGui), "m_containerGrid");
        private static readonly FieldInfo CurrentF = AccessTools.Field(typeof(InventoryGui), "m_currentContainer");
        private static readonly FieldInfo DragF = AccessTools.Field(typeof(InventoryGui), "m_dragItem");
        private static readonly MethodInfo CloseM = AccessTools.Method(typeof(InventoryGui), "CloseContainer");

        private static InventoryGrid ChestGrid(InventoryGui gui) { return GridF != null ? GridF.GetValue(gui) as InventoryGrid : null; }

        private static void Open(InventoryGui gui, ItemDrop.ItemData bag)
        {
            Inventory inv = Of(bag);
            if (inv == null) return;
            if (CurrentF != null && CurrentF.GetValue(gui) != null && CloseM != null) CloseM.Invoke(gui, null);
            _openBag = bag;
            _openInv = inv;
            Plugin.Detail("[pouch] opened, " + inv.GetAllItems().Count + " kind(s) of bait");
        }

        private static void Close()
        {
            if (_openBag == null) return;
            if (_openInv != null) Save(_openBag, _openInv);
            _openBag = null;
            _openInv = null;
        }

        [HarmonyPatch(typeof(InventoryGui), "UpdateContainer"), HarmonyPrefix]
        private static bool ShowOpen(InventoryGui __instance, Player player)
        {
            if (_openBag == null) return true;
            if (player == null || CurrentF == null || CurrentF.GetValue(__instance) != null || !player.GetInventory().ContainsItem(_openBag))
            {
                Close();
                return true;
            }
            InventoryGrid grid = ChestGrid(__instance);
            if (grid == null) { Close(); return true; }
            __instance.m_container.gameObject.SetActive(true);
            grid.UpdateInventory(_openInv, null, DragF != null ? DragF.GetValue(__instance) as ItemDrop.ItemData : null);
            if (__instance.m_containerName != null) __instance.m_containerName.text = Title;
            if (__instance.m_containerWeight != null)
            {
                int n = 0;
                foreach (ItemDrop.ItemData it in _openInv.GetAllItems()) n += it.m_stack;
                __instance.m_containerWeight.text = n.ToString();
            }
            return false;
        }

        [HarmonyPatch(typeof(InventoryGui), "Hide"), HarmonyPostfix]
        private static void Hidden() { Close(); }

        [HarmonyPatch(typeof(InventoryGui), "OnTakeAll"), HarmonyPrefix]
        private static bool TakeAll()
        {
            if (_openBag == null) return true;
            Player p = Player.m_localPlayer;
            if (p != null && _openInv != null)
                foreach (ItemDrop.ItemData it in new List<ItemDrop.ItemData>(_openInv.GetAllItems()))
                    p.GetInventory().MoveItemToThis(_openInv, it);
            return false;
        }

        // "Place stacks": every bait in the bag goes into its pocket
        [HarmonyPatch(typeof(InventoryGui), "OnStackAll"), HarmonyPrefix]
        private static bool StackAll()
        {
            if (_openBag == null) return true;
            Player p = Player.m_localPlayer;
            if (p == null || _openInv == null) return false;
            foreach (ItemDrop.ItemData it in new List<ItemDrop.ItemData>(p.GetInventory().GetAllItems()))
            {
                if (!Baits.IsBait(it)) continue;
                Vector2i c = CellOf(it);
                _openInv.MoveItemToThis(p.GetInventory(), it, it.m_stack, c.x, c.y);
            }
            return false;
        }

        // ---- the marked bait (test 13, the user: "mark one in the pouch, with many fish together it is hard to pick
        // the one you want"): right-click a bait in the open pouch marks it (it gets the game's "equipped" blue);
        // right-click it again to unmark. Only fish that take the marked bait bite. Kept in the pouch itself.
        private const string MarkKey = "felih.Tidekeeper.mark";

        internal static string Mark(ItemDrop.ItemData bag)
        {
            string m;
            return bag != null && bag.m_customData != null && bag.m_customData.TryGetValue(MarkKey, out m) ? m : null;
        }

        private static void SetMark(ItemDrop.ItemData bag, string name)
        {
            if (bag.m_customData == null) bag.m_customData = new Dictionary<string, string>();
            if (string.IsNullOrEmpty(name)) bag.m_customData.Remove(MarkKey); else bag.m_customData[MarkKey] = name;
            Plugin.Detail("[pouch] marked bait: " + (string.IsNullOrEmpty(name) ? "none (every bait counts)" : name));
        }

        private static readonly MethodInfo GetElementM = AccessTools.Method(typeof(InventoryGrid), "GetElement");
        private static readonly FieldInfo WidthF = AccessTools.Field(typeof(InventoryGrid), "m_width");

        [HarmonyPatch(typeof(InventoryGrid), "UpdateInventory"), HarmonyPostfix]
        private static void ShowMark(InventoryGrid __instance, Inventory inventory)
        {
            if (_openInv == null || inventory != _openInv || GetElementM == null) return;
            string mark = Mark(_openBag);
            Player pl = Player.m_localPlayer;
            ItemDrop.ItemData rod = pl != null ? pl.GetCurrentWeapon() : null;
            int w = WidthF != null ? (int)WidthF.GetValue(__instance) : W;
            foreach (ItemDrop.ItemData it in _openInv.GetAllItems())
            {
                if (it.m_dropPrefab == null) continue;
                InventoryElement el = GetElementM.Invoke(__instance, new object[] { it.m_gridPos.x, it.m_gridPos.y, w }) as InventoryElement;
                if (el == null) continue;
                if (el.m_equiped != null && it.m_dropPrefab.name == mark) el.m_equiped.enabled = true;
                // a bait the rod in your hand can't take is faded (the user: "a warning that the rod doesn't take it")
                if (el.m_icon != null) el.m_icon.color = Rod.Takes(rod, it.m_dropPrefab.name) ? Color.white : new Color(1f, 1f, 1f, 0.3f);
            }
        }

        // right-click the pouch in the bag: open it (again: close it)
        [HarmonyPatch(typeof(InventoryGui), "OnRightClickItem"), HarmonyPrefix, HarmonyPriority(Priority.First)]
        private static bool RightClick(InventoryGui __instance, InventoryGrid grid, ItemDrop.ItemData item)
        {
            if (_openBag != null && grid == ChestGrid(__instance) && Baits.IsBait(item))
            {
                string name = item.m_dropPrefab.name;
                SetMark(_openBag, Mark(_openBag) == name ? null : name);
                Player pl = Player.m_localPlayer;
                if (pl != null && Mark(_openBag) == name && !Rod.Takes(pl.GetCurrentWeapon(), name)) Baits.NotForThisRod(pl);
                return false;
            }
            if (!Is(item) || grid == ChestGrid(__instance)) return true;
            if (_openBag == item) Close();
            else Open(__instance, item);
            return false;
        }

        // only baits go in, each in its own pocket
        [HarmonyPatch(typeof(InventoryGrid), "DropItem"), HarmonyPrefix, HarmonyPriority(Priority.First)]
        private static bool OnlyBaits(InventoryGrid __instance, ItemDrop.ItemData item, ref Vector2i pos, ref bool __result)
        {
            if (_openInv == null || __instance.GetInventory() != _openInv) return true;
            if (!Baits.IsBait(item)) { __result = false; return false; }
            pos = CellOf(item);
            return true;
        }
    }
}
