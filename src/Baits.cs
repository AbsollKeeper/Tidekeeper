using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Tidekeeper
{
    // The right bait, by itself (the user, 2026-11-26: "if the fish tries to bite and the player has the bait it
    // likes in the inventory, the player catches it and that bait is used; no need to equip a bait").
    // - Casting needs at least one bait (in the bag or in the Bait Pouch), as in the game, but uses none up.
    // - The float carries the list of baits its owner has (a ZDO string, so a fish run by another player's game
    //   reads it too). A fish takes the float if any of its baits is on that list (with its bait's chance).
    // - When a fish is hooked, one of ITS bait is used up: from the pouch first, then the bag.
    // - Nothing is used up at the cast, so nothing is given back either.
    // This replaces the old "your chosen bait" fix (old/Baits-chosen.cs.txt): equipping a bait no longer matters,
    // so other mods' auto-equip (CDEV.EquipmentSlots) can do what they like.
    [HarmonyPatch]
    internal static class Baits
    {
        private static readonly int BaitsKey = "felih.Tidekeeper.baits".GetStableHashCode();
        private static readonly FieldInfo FNview = AccessTools.Field(typeof(FishingFloat), "m_nview");
        private static readonly FieldInfo FFishBaits = AccessTools.Field(typeof(Fish), "m_baits");
        private static readonly FieldInfo FCharacter = AccessTools.Field(typeof(Attack), "m_character");
        private static readonly FieldInfo FWeapon = AccessTools.Field(typeof(Attack), "m_weapon");

        internal static bool IsBait(ItemDrop.ItemData it)
        {
            return it != null && it.m_dropPrefab != null && it.m_dropPrefab.name.StartsWith("FishingBait", StringComparison.Ordinal);
        }

        // test 13: the game said "You are out of Fishing Bait" and none of our checks ran, so the skill alone may not
        // say "fishing rod" here (another mod can change it). Any of these does: the skill, the rod's own prefab, or a
        // weapon that shoots fishing bait.
        internal static bool Rod(ItemDrop.ItemData w)
        {
            if (w == null || w.m_shared == null) return false;
            if (w.m_shared.m_skillType == Skills.SkillType.Fishing) return true;
            if (w.m_dropPrefab != null && w.m_dropPrefab.name.StartsWith("FishingRod", StringComparison.Ordinal)) return true;
            return !string.IsNullOrEmpty(w.m_shared.m_ammoType) && w.m_shared.m_ammoType.IndexOf("fishingbait", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool Mine(Humanoid h, ItemDrop.ItemData w)
        {
            return Plugin.AutoBait.Value && h != null && h == Player.m_localPlayer && Rod(w);
        }

        // every bait the player has: the pouch first, then the bag
        internal static List<ItemDrop.ItemData> All(Player p)
        {
            List<ItemDrop.ItemData> list = new List<ItemDrop.ItemData>();
            Inventory pouch = Pouch.InBag(p);
            ItemDrop.ItemData rod = p.GetCurrentWeapon();   // the primitive rod only takes the basic bait
            if (pouch != null) foreach (ItemDrop.ItemData it in pouch.GetAllItems()) if (IsBait(it) && Tidekeeper.Rod.Takes(rod, it.m_dropPrefab.name)) list.Add(it);
            foreach (ItemDrop.ItemData it in p.GetInventory().GetAllItems()) if (IsBait(it) && Tidekeeper.Rod.Takes(rod, it.m_dropPrefab.name)) list.Add(it);
            return list;
        }

        // the bait marked in the pouch, if you still have some of it (else null: every bait counts)
        internal static string Marked(Player p)
        {
            string mark = Pouch.Mark(Pouch.Find(p));
            if (string.IsNullOrEmpty(mark)) return null;
            foreach (ItemDrop.ItemData it in All(p)) if (it.m_dropPrefab.name == mark) return mark;
            return null;
        }

        // any bait at all, whatever the rod takes
        private static bool Any(Player p)
        {
            Inventory pouch = Pouch.InBag(p);
            if (pouch != null) foreach (ItemDrop.ItemData it in pouch.GetAllItems()) if (IsBait(it)) return true;
            foreach (ItemDrop.ItemData it in p.GetInventory().GetAllItems()) if (IsBait(it)) return true;
            return false;
        }

        private static float _nextNotFor;

        // the user asked for a warning here (an exception to the mod's no-text rule): the game's own centre message
        internal static void NotForThisRod(Player p)
        {
            if (p == null || Time.time < _nextNotFor) return;
            _nextNotFor = Time.time + 3f;
            p.Message(MessageHud.MessageType.Center, "The Primitive Fishing Rod only takes basic Fishing Bait");
        }

        private static string Names(Player p)
        {
            string marked = Marked(p);
            if (marked != null) return marked;   // only the marked bait is on the hook
            List<string> names = new List<string>();
            foreach (ItemDrop.ItemData it in All(p)) if (!names.Contains(it.m_dropPrefab.name)) names.Add(it.m_dropPrefab.name);
            return string.Join(",", names.ToArray());
        }

        // ---- CDEV.EquipmentSlots (another mod): its icon of "the ammo it shoots next" above the rod on the hotbar,
        // and its refill that puts on another bait when one runs out. With the automatic bait the worn bait means
        // nothing, so for the fishing rod its NextAmmo answers "none": no icon above the rod, no bait swapping.
        // Bows and crossbows keep theirs. Patched by name, only when that mod is there.
        // Test 13: the icon was still there. NextAmmo answering "none" is not enough: CDEV then draws the box
        // anyway (it only hides it for weapons that are their own ammo). So after its HotbarAmmo.Update runs, the
        // box it put on the rod's slot ("CDEV_Ammo") is switched off.
        private static Func<HotkeyBar, int, ItemDrop.ItemData> _cdevItemAt;
        private static readonly FieldInfo FElements = AccessTools.Field(typeof(HotkeyBar), "m_elements");

        internal static void PatchCdev(Harmony h)
        {
            Type t = AccessTools.TypeByName("CDEV.EquipmentSlots.HotbarAmmo");
            MethodInfo up = t != null ? AccessTools.Method(t, "Update", new[] { typeof(HotkeyBar), typeof(Player) }) : null;
            MethodInfo at = t != null ? AccessTools.Method(t, "ItemAt") : null;
            if (up == null || at == null) return;
            _cdevItemAt = (Func<HotkeyBar, int, ItemDrop.ItemData>)Delegate.CreateDelegate(typeof(Func<HotkeyBar, int, ItemDrop.ItemData>), at);
            h.Patch(up, postfix: new HarmonyMethod(typeof(Baits), "HideRodBox"));
            Plugin.Detail("[bait] CDEV.EquipmentSlots found: no bait icon above the fishing rod");
        }

        private static FieldInfo _fGo;

        private static void HideRodBox(HotkeyBar bar)
        {
            if (!Plugin.AutoBait.Value || bar == null || _cdevItemAt == null || FElements == null) return;
            System.Collections.IList els = FElements.GetValue(bar) as System.Collections.IList;
            if (els == null) return;
            for (int i = 0; i < els.Count; i++)
            {
                object e = els[i];   // HotkeyBar.ElementData is private: its m_go by reflection
                if (e == null) continue;
                if (_fGo == null) _fGo = AccessTools.Field(e.GetType(), "m_go");
                GameObject go = _fGo != null ? _fGo.GetValue(e) as GameObject : null;
                if (go == null || !Rod(_cdevItemAt(bar, i))) continue;
                Transform box = go.transform.Find("CDEV_Ammo");
                if (box != null && box.gameObject.activeSelf) box.gameObject.SetActive(false);
            }
        }

        // ---- casting: needs a bait, uses none

        [HarmonyPatch(typeof(Attack), "HaveAmmo"), HarmonyPrefix]
        private static bool Have(Humanoid character, ItemDrop.ItemData weapon, ref bool __result)
        {
            if (weapon != null && Time.time >= _nextHaveLog && !string.IsNullOrEmpty(weapon.m_shared.m_ammoType) && weapon.m_shared.m_ammoType.IndexOf("bait", StringComparison.OrdinalIgnoreCase) >= 0)
                Plugin.Detail("[bait] weapon " + (weapon.m_dropPrefab != null ? weapon.m_dropPrefab.name : "?") + ": skill " + weapon.m_shared.m_skillType + ", ammo " + weapon.m_shared.m_ammoType + ", counts as rod " + Rod(weapon));
            if (Rod(weapon) && Time.time >= _nextHaveLog)
            {
                // test 13 (the user could not cast with the baits only in the pouch): what the check sees
                _nextHaveLog = Time.time + 1f;
                Player pl = character as Player;
                ItemDrop.ItemData bag = pl != null ? Pouch.Find(pl) : null;
                Inventory pin = bag != null ? Pouch.Of(bag) : null;
                Plugin.Detail("[bait] cast check: automatic " + Plugin.AutoBait.Value + ", local player " + (character == Player.m_localPlayer)
                    + ", pouch " + (bag != null ? (pin != null ? pin.GetAllItems().Count + " stack(s)" : "unreadable") : "none")
                    + ", baits seen " + (pl != null ? All(pl).Count : -1) + ", worn " + (character.GetAmmoItem() != null ? character.GetAmmoItem().m_shared.m_name : "none"));
            }
            if (!Mine(character, weapon)) return true;
            __result = All((Player)character).Count > 0;
            // the primitive rod with only special baits: say why it won't cast
            if (!__result && Tidekeeper.Rod.IsPrimitive(weapon) && Any((Player)character)) NotForThisRod((Player)character);
            return false;
        }

        private static float _nextHaveLog;

        [HarmonyPatch(typeof(Attack), "EquipAmmoItem"), HarmonyPrefix]
        private static bool NoEquip(Humanoid character, ItemDrop.ItemData weapon, ref bool __result)
        {
            if (!Mine(character, weapon)) return true;
            __result = true;
            return false;
        }

        [HarmonyPatch(typeof(Attack), "FindAmmo"), HarmonyPostfix]
        private static void AnyBait(Humanoid character, ItemDrop.ItemData weapon, ref ItemDrop.ItemData __result)
        {
            if (!Mine(character, weapon) || __result != null) return;
            List<ItemDrop.ItemData> all = All((Player)character);
            if (all.Count > 0) __result = all[0];
        }

        [HarmonyPatch(typeof(Attack), "UseAmmo"), HarmonyPrefix, HarmonyPriority(Priority.Last)]
        private static bool NothingUsed(Attack __instance, ref ItemDrop.ItemData ammoItem, ref bool __result)
        {
            Humanoid h = Fight.G<Humanoid>(FCharacter, __instance);
            if (!Mine(h, Fight.G<ItemDrop.ItemData>(FWeapon, __instance))) return true;
            Player p = (Player)h;
            ItemDrop.ItemData worn = p.GetAmmoItem();
            List<ItemDrop.ItemData> all = All(p);
            ammoItem = worn != null && IsBait(worn) && p.GetInventory().ContainsItem(worn) ? worn : (all.Count > 0 ? all[0] : null);
            __result = ammoItem != null;
            Plugin.Detail("[bait] cast, nothing used up; baits you have: " + Names(p));
            string mark = Pouch.Mark(Pouch.Find(p));   // a marked bait this rod can't take: the basic one goes on instead
            if (!string.IsNullOrEmpty(mark) && !Tidekeeper.Rod.Takes(p.GetCurrentWeapon(), mark)) NotForThisRod(p);
            else if (worn != null && IsBait(worn) && !Tidekeeper.Rod.Takes(p.GetCurrentWeapon(), worn.m_dropPrefab.name)) NotForThisRod(p);   // an equipped one too
            return false;
        }

        // the float tells the fish what its owner carries (again every second: the pouch may change)
        [HarmonyPatch(typeof(FishingFloat), "Setup"), HarmonyPostfix]
        private static void Carried(FishingFloat __instance, Character owner) { Publish(__instance, owner as Player); }

        private static float _nextPublish;

        [HarmonyPatch(typeof(FishingFloat), "FixedUpdate"), HarmonyPrefix]
        private static void Refresh(FishingFloat __instance)
        {
            if (Time.time < _nextPublish) return;
            Player p = Fight.GetOwner(__instance) as Player;
            if (p == null || p != Player.m_localPlayer) return;
            _nextPublish = Time.time + 1f;
            Publish(__instance, p);
        }

        private static void Publish(FishingFloat ff, Player p)
        {
            if (p == null || p != Player.m_localPlayer || !Plugin.AutoBait.Value) return;
            ZNetView nv = Fight.G<ZNetView>(FNview, ff);
            if (nv == null || !nv.IsValid() || !nv.IsOwner()) return;
            string names = Names(p);
            if (nv.GetZDO().GetString(BaitsKey, "") != names) nv.GetZDO().Set(BaitsKey, names);
        }

        internal static string Carried(FishingFloat ff)
        {
            ZNetView nv = Fight.G<ZNetView>(FNview, ff);
            return nv != null && nv.IsValid() ? nv.GetZDO().GetString(BaitsKey, "") : "";
        }

        private static bool OnList(string list, string name)
        {
            return !string.IsNullOrEmpty(list) && ("," + list + ",").IndexOf("," + name + ",", StringComparison.Ordinal) >= 0;
        }

        // does this fish want any bait on the list? (for the landing bubbles too)
        internal static bool Wants(Fish f, string list)
        {
            System.Collections.IList baits = FFishBaits != null ? FFishBaits.GetValue(f) as System.Collections.IList : null;
            if (baits == null) return false;
            foreach (object o in baits)
            {
                Fish.BaitSetting b = o as Fish.BaitSetting;
                if (b != null && b.m_bait != null && OnList(list, b.m_bait.name)) return true;
            }
            return false;
        }

        // the fish's own test, against everything the fisher carries
        [HarmonyPatch(typeof(Fish), "TestBate"), HarmonyPrefix]
        private static bool Test(Fish __instance, FishingFloat ff, ref bool __result)
        {
            string list = Carried(ff);
            if (string.IsNullOrEmpty(list)) return true;   // a float without our list: the game's own test
            System.Collections.IList baits = FFishBaits != null ? FFishBaits.GetValue(__instance) as System.Collections.IList : null;
            __result = false;
            if (baits != null)
                foreach (object o in baits)
                {
                    Fish.BaitSetting b = o as Fish.BaitSetting;
                    if (b != null && b.m_bait != null && OnList(list, b.m_bait.name) && UnityEngine.Random.value < b.m_chance) { __result = true; break; }
                }
            return false;
        }

        // nothing was used at the cast: nothing to give back
        [HarmonyPatch(typeof(FishingFloat), "ReturnBait"), HarmonyPrefix, HarmonyPriority(Priority.First)]
        private static bool NoReturn(FishingFloat __instance)
        {
            return string.IsNullOrEmpty(Carried(__instance));
        }

        // hooked: use up one of the fish's own bait, the pouch first
        [HarmonyPatch(typeof(FishingFloat), "SetCatch"), HarmonyPostfix]
        private static void Hooked(FishingFloat __instance, Fish fish)
        {
            if (fish == null || string.IsNullOrEmpty(Carried(__instance))) return;
            Player p = Fight.GetOwner(__instance) as Player;
            if (p == null || p != Player.m_localPlayer) return;
            System.Collections.IList baits = FFishBaits != null ? FFishBaits.GetValue(fish) as System.Collections.IList : null;
            if (baits == null) return;
            Inventory pouch = Pouch.InBag(p);
            foreach (object o in baits)
            {
                Fish.BaitSetting b = o as Fish.BaitSetting;
                if (b == null || b.m_bait == null) continue;
                foreach (Inventory inv in new[] { pouch, p.GetInventory() })
                {
                    if (inv == null) continue;
                    foreach (ItemDrop.ItemData it in inv.GetAllItems())
                        if (it.m_dropPrefab != null && it.m_dropPrefab.name == b.m_bait.name)
                        {
                            inv.RemoveItem(it, 1);
                            Plugin.Detail("[bait] hooked " + fish.name + ": used one " + b.m_bait.name + (inv == pouch ? " from the pouch" : " from the bag"));
                            return;
                        }
                }
            }
            Plugin.Detail("[bait] hooked " + fish.name + " but none of its bait was found to use up");
        }
    }
}
