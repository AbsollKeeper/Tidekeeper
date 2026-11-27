using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Tidekeeper
{
    // Dishes by biome (PLANO.md, agreed with the user 2026-11-27): one cauldron dish per biome, made with that
    // biome's fish and ingredients. A normal food (the stats of the game's dish it is copied from) plus a bonus
    // that lasts as long as the food: the dish's own status effect, given when you eat it. The recipe opens the
    // first time you catch one of that biome's fish (your fishing log; on this computer only, like the rod parts).
    [HarmonyPatch]
    internal static class Dishes
    {
        internal class Dish
        {
            public string Id, Title, Biome, Base, Bonus;
            public string[] Fish;        // catching any of these opens the recipe
            public string[] Recipe;      // "Item:amount"
            public GameObject Prefab;
            public Recipe RecipeObj;
            public SE_Stats Effect;
        }

        internal static readonly Dish[] All =
        {
            new Dish { Id = "TK_PerchSkewer", Title = "Perch Skewer", Biome = "Meadows", Base = "FishCooked",
                Fish = new[] { "Fish1" }, Recipe = new[] { "Fish1:1", "Raspberry:3", "Honey:1" },
                Bonus = "Stamina comes back 50% faster." },
            new Dish { Id = "TK_TrollfishStew", Title = "Trollfish Mushroom Stew", Biome = "Black Forest", Base = "CarrotSoup",
                Fish = new[] { "Fish5" }, Recipe = new[] { "Fish5:1", "Mushroom:2", "Carrot:1" },
                Bonus = "Mining and chopping use 20% less stamina." },
            new Dish { Id = "TK_SmokedHerring", Title = "Smoked Herring", Biome = "Swamp", Base = "TurnipStew",
                Fish = new[] { "Fish6" }, Recipe = new[] { "Fish6:1", "Turnip:2", "Thistle:1" },
                Bonus = "Resistant to poison." },
            new Dish { Id = "TK_TetraBroth", Title = "Tetra Broth", Biome = "Mountains", Base = "OnionSoup",
                Fish = new[] { "Fish4_cave" }, Recipe = new[] { "Fish4_cave:1", "Carrot:2", "FreezeGland:1" },
                Bonus = "Resistant to frost: the cold won't freeze you." },
            new Dish { Id = "TK_GrouperFlatbread", Title = "Grouper Flatbread", Biome = "Plains", Base = "FishWraps",
                Fish = new[] { "Fish7" }, Recipe = new[] { "Fish7:1", "BarleyFlour:2", "Cloudberry:1" },
                Bonus = "Running and jumping use 25% less stamina." },
            new Dish { Id = "TK_SailorsChowder", Title = "Sailor's Chowder", Biome = "Ocean", Base = "SerpentStew",
                Fish = new[] { "Fish3" }, Recipe = new[] { "Fish3:1", "Chitin:1", "Carrot:2" },
                Bonus = "At the helm, your ship sails 33% faster. Fishing skill grows 25% faster." },
            new Dish { Id = "TK_AnglerFillet", Title = "Angler Fillet", Biome = "Mistlands", Base = "FishAndBread",
                Fish = new[] { "Fish9" }, Recipe = new[] { "Fish9:1", "MushroomMagecap:1", "MushroomJotunPuffs:2" },
                Bonus = "Your wisp clears the mist 50% farther." },
            new Dish { Id = "TK_EmberMagmafish", Title = "Ember-grilled Magmafish", Biome = "Ashlands", Base = "FierySvinstew",
                Fish = new[] { "Fish11" }, Recipe = new[] { "Fish11:1", "Vineberry:2", "Fiddleheadfern:1" },
                Bonus = "Resistant to fire." },
            // the second fish of a biome gets its own dish (the user, 2026-11-27)
            new Dish { Id = "TK_PikeRoast", Title = "Pike Herb Roast", Biome = "Meadows", Base = "FishCooked",
                Fish = new[] { "Fish2" }, Recipe = new[] { "Fish2:1", "Dandelion:2", "Mushroom:1" },
                Bonus = "Health comes back twice as fast." },
            new Dish { Id = "TK_CoralCodPot", Title = "Coral Cod Pot", Biome = "Ocean", Base = "SerpentStew",
                Fish = new[] { "Fish8" }, Recipe = new[] { "Fish8:1", "SerpentMeat:1", "Turnip:1" },
                Bonus = "Swimming uses 50% less stamina, and you swim 50% faster." },
            new Dish { Id = "TK_PufferGlaze", Title = "Puffer Sap Glaze", Biome = "Mistlands", Base = "MisthareSupreme",
                Fish = new[] { "Fish12" }, Recipe = new[] { "Fish12:1", "Sap:1", "RoyalJelly:1" },
                Bonus = "Falls hurt 50% less, and you jump 60% higher." },
        };

        internal const float HelmBonus = 0.33f, MineStamina = 0.8f, WispRange = 1.5f;

        private static GameObject _holder;

        // the dish whose recipe a fish opens (null: none)
        internal static Dish ForFish(string fish)
        {
            foreach (Dish d in All) if (System.Array.IndexOf(d.Fish, fish) >= 0) return d;
            return null;
        }

        private static Dish Find(string id) { foreach (Dish d in All) if (d.Id == id) return d; return null; }

        // ------------------------------------------------------------ the items

        private static void BuildAll(System.Func<string, GameObject> find)
        {
            foreach (Dish d in All)
            {
                if (d.Prefab != null) continue;
                GameObject src = find(d.Base) ?? find("FishCooked");
                if (src == null) continue;
                if (_holder == null)
                {
                    _holder = new GameObject("Tidekeeper_Dishes");
                    _holder.SetActive(false);
                    Object.DontDestroyOnLoad(_holder);
                }
                GameObject p = Object.Instantiate(src, _holder.transform, false);
                p.name = d.Id;
                ItemDrop drop = p.GetComponent<ItemDrop>();
                drop.m_itemData.m_dropPrefab = p;
                ItemDrop.ItemData.SharedData sh = drop.m_itemData.m_shared;
                ItemDrop.ItemData.SharedData mine = (ItemDrop.ItemData.SharedData)AccessTools.Method(typeof(object), "MemberwiseClone").Invoke(sh, null);
                drop.m_itemData.m_shared = mine;
                mine.m_name = d.Title;
                mine.m_description = "A " + d.Biome + " dish of fish. " + d.Bonus;
                mine.m_consumeStatusEffect = Effect(d, mine);
                d.Prefab = p;
                Plugin.Detail("[dishes] " + d.Id + " made from " + src.name + ": health " + mine.m_food + ", stamina " + mine.m_foodStamina + ", " + mine.m_foodBurnTime + " s");
            }
        }

        // the bonus, as long as the food lasts
        private static SE_Stats Effect(Dish d, ItemDrop.ItemData.SharedData food)
        {
            SE_Stats se = ScriptableObject.CreateInstance<SE_Stats>();
            se.name = "SE_" + d.Id;
            se.m_name = d.Title;
            se.m_tooltip = d.Bonus;
            se.m_icon = food.m_icons != null && food.m_icons.Length > 0 ? food.m_icons[0] : null;
            se.m_ttl = food.m_foodBurnTime > 0f ? food.m_foodBurnTime : 1200f;
            se.m_mods = new List<HitData.DamageModPair>();
            switch (d.Id)
            {
                case "TK_PerchSkewer": se.m_staminaRegenMultiplier = 1.5f; break;
                case "TK_PikeRoast": se.m_healthRegenMultiplier = 2f; break;
                case "TK_SmokedHerring": se.m_mods.Add(new HitData.DamageModPair { m_type = HitData.DamageType.Poison, m_modifier = HitData.DamageModifier.Resistant }); break;
                case "TK_TetraBroth": se.m_mods.Add(new HitData.DamageModPair { m_type = HitData.DamageType.Frost, m_modifier = HitData.DamageModifier.Resistant }); break;
                case "TK_GrouperFlatbread": se.m_runStaminaDrainModifier = -0.25f; se.m_jumpStaminaUseModifier = -0.25f; break;
                case "TK_SailorsChowder": se.m_raiseSkill = Skills.SkillType.Fishing; se.m_raiseSkillModifier = 0.25f; break;
                case "TK_CoralCodPot": se.m_swimStaminaUseModifier = -0.5f; se.m_swimSpeedModifier = 0.5f; break;
                case "TK_PufferGlaze": se.m_fallDamageModifier = -0.5f; se.m_jumpModifier = new Vector3(0f, 0.6f, 0f); break;
                case "TK_EmberMagmafish": se.m_mods.Add(new HitData.DamageModPair { m_type = HitData.DamageType.Fire, m_modifier = HitData.DamageModifier.Resistant }); break;
                // the trollfish stew, the chowder's helm and the angler fillet: the patches below
            }
            d.Effect = se;
            return se;
        }

        [HarmonyPatch(typeof(ZNetScene), "Awake"), HarmonyPostfix]
        private static void SceneAwake(ZNetScene __instance)
        {
            if (!Plugin.Dishes.Value) return;
            BuildAll(n => __instance.m_prefabs.Find(g => g != null && g.name == n));
            FieldInfo named = AccessTools.Field(typeof(ZNetScene), "m_namedPrefabs");
            Dictionary<int, GameObject> map = named != null ? named.GetValue(__instance) as Dictionary<int, GameObject> : null;
            foreach (Dish d in All)
            {
                if (d.Prefab == null) continue;
                if (!__instance.m_prefabs.Contains(d.Prefab)) __instance.m_prefabs.Add(d.Prefab);
                if (map != null) map[d.Prefab.name.GetStableHashCode()] = d.Prefab;
            }
            Register(ObjectDB.instance);
        }

        [HarmonyPatch(typeof(ObjectDB), "Awake"), HarmonyPostfix, HarmonyPriority(Priority.Low)]
        private static void DbAwake(ObjectDB __instance) { Register(__instance); }

        [HarmonyPatch(typeof(ObjectDB), "CopyOtherDB"), HarmonyPostfix]
        private static void DbCopy(ObjectDB __instance) { Register(__instance); }

        private static void Register(ObjectDB db)
        {
            if (!Plugin.Dishes.Value || db == null || db.m_items == null || db.m_items.Count == 0 || ZNetScene.instance == null) return;
            BuildAll(n => db.m_items.Find(g => g != null && g.name == n));
            bool added = false;
            foreach (Dish d in All)
            {
                if (d.Prefab == null) continue;
                if (!db.m_items.Contains(d.Prefab)) { db.m_items.Add(d.Prefab); added = true; }
                if (d.Effect != null && !db.m_StatusEffects.Contains(d.Effect)) db.m_StatusEffects.Add(d.Effect);
            }
            if (added)
            {
                MethodInfo upd = AccessTools.Method(typeof(ObjectDB), "UpdateRegisters");
                if (upd != null) upd.Invoke(db, null);
            }
            GameObject sp = ZNetScene.instance.GetPrefab("piece_cauldron");
            CraftingStation station = sp != null ? sp.GetComponent<CraftingStation>() : null;
            if (station == null) { Plugin.Log.LogWarning("Dishes: no cauldron found, the dishes have no recipe."); return; }
            foreach (Dish d in All)
            {
                if (d.Prefab == null) continue;
                List<Piece.Requirement> reqs = new List<Piece.Requirement>();
                bool ok = true;
                foreach (string s in d.Recipe)
                {
                    string[] kv = s.Split(':');
                    GameObject ip = db.GetItemPrefab(kv[0]);
                    if (ip == null) { Plugin.Log.LogWarning("Dishes: no item '" + kv[0] + "' for the " + d.Title + "."); ok = false; continue; }
                    reqs.Add(new Piece.Requirement { m_resItem = ip.GetComponent<ItemDrop>(), m_amount = int.Parse(kv[1]) });
                }
                if (!ok) continue;
                ItemDrop drop = d.Prefab.GetComponent<ItemDrop>();
                Recipe recipe = db.m_recipes.Find(r => r != null && r.m_item == drop);
                if (recipe == null)
                {
                    recipe = ScriptableObject.CreateInstance<Recipe>();
                    recipe.name = "Recipe_" + d.Id;
                    db.m_recipes.Add(recipe);
                }
                recipe.m_item = drop;
                recipe.m_amount = 1;
                recipe.m_enabled = false;   // the log opens it (Locks)
                recipe.m_craftingStation = station;
                recipe.m_minStationLevel = 1;
                recipe.m_resources = reqs.ToArray();
                d.RecipeObj = recipe;
            }
            _opened = null;
        }

        // ------------------------------------------------------------ the log opens the recipes

        private static string _opened;
        private static float _nextCheck;

        internal static bool Open(Dish d, Dictionary<string, Journal.Entry> log)
        {
            foreach (string f in d.Fish) { Journal.Entry e; if (log.TryGetValue(f, out e) && e.Caught) return true; }
            return false;
        }

        internal static void Locks(bool now)
        {
            Player p = Player.m_localPlayer;
            if (p == null || !Plugin.Dishes.Value) return;
            if (!now && Time.time < _nextCheck) return;
            _nextCheck = Time.time + 3f;
            Dictionary<string, Journal.Entry> log = Journal.All(p);
            string state = "";
            foreach (Dish d in All) state += d.RecipeObj != null && Open(d, log) ? "1" : "0";
            if (state == _opened) return;
            for (int i = 0; i < All.Length; i++)
            {
                Dish d = All[i];
                if (d.RecipeObj == null) continue;
                bool open = state[i] == '1';
                if (open && !d.RecipeObj.m_enabled && _opened != null)
                {
                    Plugin.Log.LogInfo("[dishes] your log opened the " + d.Title);
                    p.Message(MessageHud.MessageType.Center, "New dish: " + d.Title);
                }
                d.RecipeObj.m_enabled = open;
            }
            Plugin.Detail("[dishes] open: " + state);
            _opened = state;
        }

        // ------------------------------------------------------------ the bonuses the status effect can't give

        private static bool Has(Character c, Dish d)
        {
            return c != null && d != null && d.Effect != null && c.GetSEMan() != null && c.GetSEMan().HaveStatusEffect(d.Effect.NameHash());
        }

        // Black Forest: mining and chopping use less stamina
        private static readonly FieldInfo FAttackChar = AccessTools.Field(typeof(Attack), "m_character");
        private static readonly FieldInfo FAttackWeapon = AccessTools.Field(typeof(Attack), "m_weapon");

        [HarmonyPatch(typeof(Attack), "GetAttackStamina"), HarmonyPostfix]
        private static void MineStaminaCut(Attack __instance, ref float __result)
        {
            if (__result <= 0f || FAttackChar == null || FAttackWeapon == null) return;
            Character c = FAttackChar.GetValue(__instance) as Character;
            if (!(c is Player)) return;
            ItemDrop.ItemData w = FAttackWeapon.GetValue(__instance) as ItemDrop.ItemData;
            if (w == null) return;
            Skills.SkillType s = w.m_shared.m_skillType;
            if (s != Skills.SkillType.Pickaxes && s != Skills.SkillType.WoodCutting) return;
            if (Has(c, Find("TK_TrollfishStew"))) __result *= MineStamina;
        }

        // Ocean: the ship sails faster while you hold its helm (the ship's physics run on the helmsman's game)
        private static float _lastHelmLog;

        [HarmonyPatch(typeof(Ship), "GetSailForce"), HarmonyPostfix]
        private static void HelmSpeed(Ship __instance, ref Vector3 __result)
        {
            Player p = Player.m_localPlayer;
            if (p == null || p.GetControlledShip() != __instance || !Has(p, Find("TK_SailorsChowder"))) return;
            __result *= 1f + HelmBonus;
            if (Plugin.DetailedLog.Value && Time.time - _lastHelmLog > 10f) { _lastHelmLog = Time.time; Plugin.Detail("[dishes] Sailor's Chowder: sail force +" + Mathf.RoundToInt(HelmBonus * 100f) + "%"); }
        }

        // Mistlands: the wisp clears the mist farther
        private static readonly Dictionary<int, float> WispBase = new Dictionary<int, float>();
        private static float _nextWisp;

        internal static void Wisp()
        {
            if (Time.time < _nextWisp) return;
            _nextWisp = Time.time + 0.5f;
            Player p = Player.m_localPlayer;
            if (p == null) return;
            bool on = Plugin.Dishes.Value && Has(p, Find("TK_AnglerFillet"));
            foreach (Demister d in p.GetComponentsInChildren<Demister>())
            {
                if (d == null || d.m_forceField == null) continue;
                int id = d.GetInstanceID();
                float b;
                if (!WispBase.TryGetValue(id, out b)) { b = d.m_forceField.endRange; WispBase[id] = b; }
                float want = on ? b * WispRange : b;
                if (Mathf.Abs(d.m_forceField.endRange - want) > 0.01f)
                {
                    d.m_forceField.endRange = want;
                    Plugin.Detail("[dishes] wisp range " + want);
                }
            }
        }
    }
}
