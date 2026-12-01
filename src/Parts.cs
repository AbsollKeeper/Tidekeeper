using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Tidekeeper
{
    // Rod parts (the plan's rod stand, phase A; the user, 2026-11-26: only Haldor's rod takes them).
    // Four slots, one part each, fitted at the Rod Stand and kept inside the rod (its custom data), so they go with
    // it to any chest, world or server. Each part has a tier (3 bronze ... 7 eitr):
    // - Line: the fish the rod can hold (its tier) and how strong the line is;
    // - Reel: the line comes in faster;
    // - Grip: a surge frays the line less and takes less of it;
    // - Hook: more time to set the hook after a nibble.
    // Two locks per tier, as in the plan: the metal, and the log. A part of tier T can be made only once every fish
    // below tier T is in your log (bronze: the meadows and the black forest; iron: + the swamp and the caves ...).
    [HarmonyPatch]
    internal static class Parts
    {
        internal enum Slot { Line, Reel, Grip, Hook }
        internal static readonly Slot[] Slots = { Slot.Line, Slot.Reel, Slot.Grip, Slot.Hook };
        internal const string Key = "felih.Tidekeeper.parts";   // on the rod: "Line:3|Reel:4"
        internal const int FirstTier = 3, LastTier = 7;

        private static readonly string[] Metal = { "Bronze", "Iron", "Silver", "BlackMetal", "Eitr" };   // tiers 3..7
        private static readonly string[] MetalTitle = { "Bronze", "Iron", "Silver", "Black Metal", "Eitr" };
        internal static readonly Color[] MetalColor =
        {
            // the user, 2026-11-27: iron an almost black grey, silver silver, black metal green
            new Color(0.9f, 0.58f, 0.3f), new Color(0.26f, 0.26f, 0.28f), new Color(0.86f, 0.88f, 0.92f),
            new Color(0.32f, 0.62f, 0.36f), new Color(0.45f, 0.7f, 1f)
        };
        // the game item each part is made from (its model and, recoloured in the metal, its icon)
        private static readonly Dictionary<Slot, string> Look = new Dictionary<Slot, string>
        {
            { Slot.Line, "LinenThread" }, { Slot.Reel, "Chain" }, { Slot.Grip, "FineWood" }, { Slot.Hook, "BronzeNails" }
        };
        private static readonly Dictionary<Slot, string> Title = new Dictionary<Slot, string>
        {
            { Slot.Line, "Fishing Line" }, { Slot.Reel, "Reel" }, { Slot.Grip, "Rod Grip" }, { Slot.Hook, "Fish Hook" }
        };
        // how much metal each part takes, and the second material per tier (bronze ... eitr), from the same biome
        // as the metal (the user, 2026-11-26: "it's the right way")
        private static readonly Dictionary<Slot, int> MetalAmount = new Dictionary<Slot, int>
        {
            { Slot.Line, 2 }, { Slot.Reel, 4 }, { Slot.Grip, 1 }, { Slot.Hook, 1 }
        };
        private static readonly Dictionary<Slot, string[]> Second = new Dictionary<Slot, string[]>
        {
            { Slot.Line, new[] { "LeatherScraps:4", "Entrails:4", "WolfHairBundle:2", "LinenThread:4", "JuteBlue:3" } },   // the cord
            { Slot.Reel, new[] { "Resin:4", "Guck:2", "FreezeGland:2", "Tar:2", "Sap:2" } },                            // what greases it
            { Slot.Grip, new[] { "FineWood:4", "ElderBark:4", "WolfPelt:1", "LoxPelt:1", "YggdrasilWood:4" } },         // what you hold
            { Slot.Hook, new[] { "BoneFragments:2", "WitheredBone:2", "Obsidian:2", "Needle:2", "Mandible:1" } }        // the point
        };

        // ---- the fish of each tier and the parts that answer them (the user, 2026-11-26: "each part's buff has to
        // follow the fish's difficulty"). Above tier 2 a fish is harder in four ways, one per part, and the part of
        // the same tier takes exactly that back. With all four parts of its biome, a fish fights like a black forest
        // fish on the bare rod; a part missing leaves that one harder; a part above its tier makes it easier.
        // - pull: it frays the line faster (Fight.Difficulty: 1 + 0.2 per tier above 1)  -> Line
        // - stamina: it takes 12% more reeling per tier above 2                          -> Reel
        // - surges: 10% stronger per tier above 2 (line taken, line frayed)              -> Grip
        // - wariness: 0.08 s less to set the hook per tier above 2                       -> Hook

        private static int Above(int tier) { return Mathf.Max(0, tier - 2); }
        internal static float FishNeed(int fishTier) { return 1f + 0.12f * Above(fishTier); }
        internal static float FishSurge(int fishTier) { return 1f + 0.1f * Above(fishTier); }
        internal static float FishWary(int fishTier) { return 0.08f * Above(fishTier); }

        internal static float LineStrength(int tier) { return tier >= FirstTier ? (0.8f + 0.2f * tier) / 1.2f : 1f; }   // the pull of its tier against tier 2's
        internal static float ReelBonus(int tier) { return tier >= FirstTier ? FishNeed(tier) : 1f; }
        internal static float GripBonus(int tier) { return tier >= FirstTier ? 1f / FishSurge(tier) : 1f; }
        internal static float HookExtra(int tier) { return tier >= FirstTier ? FishWary(tier) : 0f; }

        internal static string Effect(Slot s, int tier)
        {
            switch (s)
            {
                case Slot.Line: return Holds(tier) + ", line " + Pct(LineStrength(tier) - 1f) + " stronger";
                case Slot.Reel: return "Reels in " + Pct(ReelBonus(tier) - 1f) + " faster";
                case Slot.Grip: return "Surges " + Pct(1f - GripBonus(tier)) + " weaker";
                default: return "+" + HookExtra(tier).ToString("0.00", CultureInfo.InvariantCulture) + " s to set the hook";
            }
        }

        private static string Pct(float f) { return Mathf.RoundToInt(f * 100f) + "%"; }

        // the hardest fish a rod of this tier holds, and every easier one (the user, 2026-11-30: "of the swamp and
        // the caves" read as if the rod held only those; the caves are the Mountain's frost caves)
        internal static string TierPlaces(int tier)
        {
            switch (tier)
            {
                case 1: return "Meadows";
                case 2: return "Black Forest";
                case 3: return "Swamp and the Mountain caves";
                case 4: return "Plains";
                case 5: return "Ocean";
                case 6: return "Mistlands";
                default: return "Ashlands and the Deep North";
            }
        }

        internal static string Holds(int tier)
        {
            return tier <= 1 ? "Holds the fish of the Meadows" : "Holds every fish up to the " + TierPlaces(tier);
        }

        // ---- the parts on a rod

        internal static bool Takes(ItemDrop.ItemData rod)
        {
            return rod != null && Baits.Rod(rod) && !Rod.IsPrimitive(rod);
        }

        internal static Dictionary<Slot, int> On(ItemDrop.ItemData rod)
        {
            Dictionary<Slot, int> d = new Dictionary<Slot, int>();
            string raw;
            if (rod == null || rod.m_customData == null || !rod.m_customData.TryGetValue(Key, out raw) || string.IsNullOrEmpty(raw)) return d;
            foreach (string part in raw.Split('|'))
            {
                string[] kv = part.Split(':');
                int t;
                if (kv.Length != 2 || !int.TryParse(kv[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out t)) continue;
                try { d[(Slot)Enum.Parse(typeof(Slot), kv[0])] = t; } catch (Exception) { }
            }
            return d;
        }

        internal static int TierOn(ItemDrop.ItemData rod, Slot s)
        {
            int t;
            return Takes(rod) && On(rod).TryGetValue(s, out t) ? t : 0;
        }

        internal static void Set(ItemDrop.ItemData rod, Slot s, int tier)
        {
            Dictionary<Slot, int> d = On(rod);
            if (tier <= 0) d.Remove(s); else d[s] = tier;
            StringBuilder sb = new StringBuilder();
            foreach (Slot k in Slots)
            {
                int t;
                if (!d.TryGetValue(k, out t)) continue;
                if (sb.Length > 0) sb.Append('|');
                sb.Append(k).Append(':').Append(t.ToString(CultureInfo.InvariantCulture));
            }
            if (rod.m_customData == null) rod.m_customData = new Dictionary<string, string>();
            if (sb.Length == 0) rod.m_customData.Remove(Key); else rod.m_customData[Key] = sb.ToString();
        }

        // ---- the part items

        internal static string PrefabName(Slot s, int tier) { return "TK_Part_" + s + "_" + tier; }

        // which part an item is (false when it isn't one)
        internal static bool IsPart(ItemDrop.ItemData it, out Slot s, out int tier)
        {
            s = Slot.Line;
            tier = 0;
            if (it == null || it.m_dropPrefab == null) return false;
            string n = Utils.GetPrefabName(it.m_dropPrefab.name);
            if (!n.StartsWith("TK_Part_")) return false;
            string[] bits = n.Split('_');
            if (bits.Length != 4 || !int.TryParse(bits[3], out tier)) return false;
            try { s = (Slot)Enum.Parse(typeof(Slot), bits[2]); } catch (Exception) { return false; }
            return tier >= FirstTier && tier <= LastTier;
        }

        internal static string PartName(Slot s, int tier) { return MetalTitle[tier - FirstTier] + " " + Title[s]; }
        internal static string SlotName(Slot s) { return s == Slot.Grip ? "Grip" : s.ToString(); }

        private static readonly Dictionary<string, GameObject> Made = new Dictionary<string, GameObject>();
        private static GameObject _holder;

        internal static GameObject Prefab(Slot s, int tier)
        {
            GameObject g;
            return Made.TryGetValue(PrefabName(s, tier), out g) ? g : null;
        }

        private static void BuildAll(Func<string, GameObject> find)
        {
            if (Made.Count == Slots.Length * Metal.Length) return;
            if (_holder == null)
            {
                _holder = new GameObject("Tidekeeper_PartPrefabs");
                _holder.SetActive(false);
                Object.DontDestroyOnLoad(_holder);
            }
            foreach (Slot s in Slots)
            {
                GameObject src = find(Look[s]);
                if (src == null) { Plugin.Log.LogWarning("Rod parts: no '" + Look[s] + "' to make the " + Title[s] + " from."); continue; }
                for (int tier = FirstTier; tier <= LastTier; tier++)
                {
                    string name = PrefabName(s, tier);
                    if (Made.ContainsKey(name)) continue;
                    GameObject p = Object.Instantiate(src, _holder.transform, false);
                    p.name = name;
                    ItemDrop drop = p.GetComponent<ItemDrop>();
                    drop.m_itemData.m_dropPrefab = p;
                    ItemDrop.ItemData.SharedData sh = drop.m_itemData.m_shared;
                    ItemDrop.ItemData.SharedData mine = (ItemDrop.ItemData.SharedData)AccessTools.Method(typeof(object), "MemberwiseClone").Invoke(sh, null);
                    drop.m_itemData.m_shared = mine;
                    mine.m_name = PartName(s, tier);
                    mine.m_description = "A part for a fishing rod (not the primitive one). Fit it at a Rod Stand. " + Effect(s, tier) + ".";
                    mine.m_itemType = ItemDrop.ItemData.ItemType.Material;
                    mine.m_maxStackSize = 10;
                    mine.m_weight = 0.5f;
                    mine.m_value = 0;
                    mine.m_teleportable = true;
                    mine.m_maxQuality = 1;
                    Color c = MetalColor[tier - FirstTier];
                    Tint(p, c);
                    mine.m_icons = new[] { PartIcons.Make(s, c, name + "_icon") };   // our own drawing (PartIcons)
                    Made[name] = p;
                }
            }
            Plugin.Detail("[parts] " + Made.Count + " rod parts made");
        }

        // the model in the metal's colour
        private static void Tint(GameObject p, Color metal)
        {
            foreach (Renderer r in p.GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    Material m = new Material(mats[i]);
                    if (m.HasProperty("_Color")) m.color = InMetal(m.color, metal);
                    mats[i] = m;
                }
                r.sharedMaterials = mats;
            }
        }

        private static Color InMetal(Color c, Color metal)
        {
            float g = 0.35f + 0.9f * c.grayscale;
            return new Color(Mathf.Clamp01(metal.r * g), Mathf.Clamp01(metal.g * g), Mathf.Clamp01(metal.b * g), c.a);
        }

        // ---- registering (the same way as the primitive rod)

        [HarmonyPatch(typeof(ZNetScene), "Awake"), HarmonyPostfix]
        private static void SceneAwake(ZNetScene __instance)
        {
            if (!Plugin.RodParts.Value) return;
            BuildAll(n => __instance.m_prefabs.Find(g => g != null && g.name == n));
            FieldInfo named = AccessTools.Field(typeof(ZNetScene), "m_namedPrefabs");
            Dictionary<int, GameObject> map = named != null ? named.GetValue(__instance) as Dictionary<int, GameObject> : null;
            foreach (GameObject p in Made.Values)
            {
                if (!__instance.m_prefabs.Contains(p)) __instance.m_prefabs.Add(p);
                if (map != null) map[p.name.GetStableHashCode()] = p;
            }
            Register(ObjectDB.instance);
        }

        [HarmonyPatch(typeof(ObjectDB), "Awake"), HarmonyPostfix, HarmonyPriority(Priority.Low)]
        private static void DbAwake(ObjectDB __instance) { Register(__instance); }

        [HarmonyPatch(typeof(ObjectDB), "CopyOtherDB"), HarmonyPostfix]
        private static void DbCopy(ObjectDB __instance) { Register(__instance); }

        private static readonly List<KeyValuePair<Recipe, int>> PartRecipes = new List<KeyValuePair<Recipe, int>>();

        private static void Register(ObjectDB db)
        {
            if (!Plugin.RodParts.Value || db == null || db.m_items == null || db.m_items.Count == 0 || ZNetScene.instance == null) return;
            BuildAll(n => db.m_items.Find(g => g != null && g.name == n));
            bool added = false;
            foreach (GameObject p in Made.Values) if (!db.m_items.Contains(p)) { db.m_items.Add(p); added = true; }
            if (added)
            {
                MethodInfo upd = AccessTools.Method(typeof(ObjectDB), "UpdateRegisters");
                if (upd != null) upd.Invoke(db, null);
            }
            PartRecipes.Clear();
            foreach (Slot s in Slots)
                for (int tier = FirstTier; tier <= LastTier; tier++)
                {
                    GameObject p = Prefab(s, tier);
                    if (p == null) continue;
                    Recipe r = AddRecipe(db, p.GetComponent<ItemDrop>(), s, tier);
                    if (r != null) PartRecipes.Add(new KeyValuePair<Recipe, int>(r, tier));
                }
            _lockedTo = -1;
        }

        private static Recipe AddRecipe(ObjectDB db, ItemDrop drop, Slot s, int tier)
        {
            bool eitr = tier == LastTier;
            GameObject sp = ZNetScene.instance.GetPrefab(eitr ? "blackforge" : "forge");
            CraftingStation station = sp != null ? sp.GetComponent<CraftingStation>() : null;
            if (station == null) return null;
            List<Piece.Requirement> reqs = new List<Piece.Requirement>();
            string[] second = Second[s][tier - FirstTier].Split(':');
            foreach (string[] kv in new[] { new[] { Metal[tier - FirstTier], MetalAmount[s].ToString() }, second })
            {
                GameObject ip = db.GetItemPrefab(kv[0]);
                if (ip == null) { Plugin.Log.LogWarning("Rod parts: no item '" + kv[0] + "' for the " + PartName(s, tier) + "."); continue; }
                reqs.Add(new Piece.Requirement { m_resItem = ip.GetComponent<ItemDrop>(), m_amount = int.Parse(kv[1]), m_recover = true });
            }
            Recipe recipe = db.m_recipes.Find(r => r != null && r.m_item == drop);
            if (recipe == null)
            {
                recipe = ScriptableObject.CreateInstance<Recipe>();
                recipe.name = "Recipe_" + drop.name;
                db.m_recipes.Add(recipe);
            }
            recipe.m_item = drop;
            recipe.m_amount = 1;
            recipe.m_enabled = false;   // the log opens it (Locks)
            recipe.m_craftingStation = station;
            recipe.m_repairStation = station;
            recipe.m_minStationLevel = eitr ? 1 : tier - 2;   // forge 1 for bronze ... 4 for black metal
            recipe.m_resources = reqs.ToArray();
            return recipe;
        }

        // ---- the log lock: tier T opens when every fish below it is caught. On this computer only (the recipe's
        // m_enabled is what the game checks before it lists or learns a recipe), so each player has their own.

        private static int _lockedTo = -1;
        private static float _nextCheck;

        internal static int OpenTo(Player p)
        {
            if (p == null || ZNetScene.instance == null) return 2;
            Dictionary<string, Journal.Entry> log = Journal.All(p);
            int open = LastTier;
            foreach (GameObject g in ZNetScene.instance.m_prefabs)
            {
                Fish f = g != null ? g.GetComponent<Fish>() : null;
                int t = f != null ? Rod.KnownTier(f) : 0;
                if (t <= 0) continue;
                Journal.Entry e;
                bool caught = log.TryGetValue(g.name, out e) && e.Caught;
                if (!caught && t + 1 <= open) open = t;   // a fish of tier t missing: tier t+1 parts stay locked
            }
            return Mathf.Max(2, open);
        }

        internal static void Locks(bool now)
        {
            Player p = Player.m_localPlayer;
            if (p == null || PartRecipes.Count == 0) return;
            if (!now && Time.time < _nextCheck) return;
            _nextCheck = Time.time + 3f;
            int open = OpenTo(p);
            if (open == _lockedTo) return;
            foreach (KeyValuePair<Recipe, int> kv in PartRecipes) if (kv.Key != null) kv.Key.m_enabled = kv.Value <= open;
            if (_lockedTo >= 0 && open > _lockedTo)
                Plugin.Log.LogInfo("[parts] your log opened the rod parts up to tier " + open);
            Plugin.Detail("[parts] rod parts open up to tier " + open + (open < FirstTier ? " (none yet: catch every fish of the meadows and the black forest)" : ""));
            _lockedTo = open;
        }

        // ---- the rod's tooltip lists its parts

        [HarmonyPatch(typeof(ItemDrop.ItemData), "GetTooltip", new[] { typeof(ItemDrop.ItemData), typeof(int), typeof(bool), typeof(float), typeof(int), typeof(bool) }), HarmonyPostfix]
        private static void Tooltip(ItemDrop.ItemData item, ref string __result)
        {
            if (!Plugin.RodParts.Value || !Takes(item)) return;
            Dictionary<Slot, int> on = On(item);
            StringBuilder sb = new StringBuilder(__result);
            sb.Append("\n\n<color=orange>Rod parts</color>");
            if (on.Count == 0) sb.Append("\nNone yet. Fit them at a Rod Stand.");
            foreach (Slot s in Slots)
            {
                int t;
                if (on.TryGetValue(s, out t)) sb.Append("\n" + SlotName(s) + ": <color=yellow>" + PartName(s, t) + "</color>");
            }
            sb.Append("\n" + Holds(Rod.Tier(item)));
            __result = sb.ToString();
        }
    }
}
