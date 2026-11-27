using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Tidekeeper
{
    // The primitive rod (the plan's step 4; the user, 2026-11-26: wood + resin + leather scraps, basic bait only,
    // a fish above the rod's tier is impossible). A copy of the game's rod made at the workbench on day one:
    // shorter cast, weaker line (it wears faster), half the durability, and it only takes the basic bait, so it
    // only catches the fish of the meadows. Haldor's rod stays the better one.
    //
    // Tiers: every fish has one from the bait it takes (meadows 1 ... deep north 7, FishTier) and every rod has the
    // highest tier it can hold (RodTier). A fish above the rod's tier wears the line through in a few seconds,
    // whatever you do. Haldor's rod holds every tier for now; when the rod upgrades exist it starts lower.
    [HarmonyPatch]
    internal static class Rod
    {
        internal const string PrefabName = "TK_PrimitiveRod";
        private const string Title = "Primitive Fishing Rod";
        internal const float PrimitiveStrength = 0.75f;   // line strength (the game's rod: 1)
        internal const int PrimitiveTier = 1;
        internal const int HaldorTier = 2;                 // with the rod parts: the meadows and the black forest; the Line part raises it
        internal const int HaldorTierNoParts = 7;          // RodParts off: it holds everything, as before
        private const float CastScale = 0.75f;            // launch speed against the game's rod
        private static GameObject _prefab, _holder;

        internal static bool IsPrimitive(ItemDrop.ItemData w)
        {
            return w != null && w.m_dropPrefab != null && Utils.GetPrefabName(w.m_dropPrefab.name) == PrefabName;
        }

        internal static float Strength(ItemDrop.ItemData w)
        {
            if (IsPrimitive(w)) return PrimitiveStrength;
            return Plugin.RodParts.Value ? Parts.LineStrength(Parts.TierOn(w, Parts.Slot.Line)) : 1f;
        }

        internal static int Tier(ItemDrop.ItemData w)
        {
            if (IsPrimitive(w)) return PrimitiveTier;
            if (!Plugin.RodParts.Value) return HaldorTierNoParts;
            return Mathf.Max(HaldorTier, Parts.TierOn(w, Parts.Slot.Line));
        }

        // the bait a rod takes ("FishingBait" ...): the primitive rod only the basic one
        internal static bool Takes(ItemDrop.ItemData rod, string bait)
        {
            return !IsPrimitive(rod) || bait == "FishingBait";
        }

        // a fish's tier: from the easiest bait it takes
        private static readonly Dictionary<string, int> BaitTier = new Dictionary<string, int>
        {
            { "FishingBait", 1 }, { "FishingBaitForest", 2 }, { "FishingBaitSwamp", 3 }, { "FishingBaitCave", 3 },
            { "FishingBaitPlains", 4 }, { "FishingBaitOcean", 5 }, { "FishingBaitMistlands", 6 },
            { "FishingBaitAshlands", 7 }, { "FishingBaitDeepNorth", 7 }
        };
        private static readonly FieldInfo FFishBaits = AccessTools.Field(typeof(Fish), "m_baits");

        internal static int FishTier(Fish f)
        {
            int t = KnownTier(f);
            return t == 0 ? 3 : t;   // a fish from another mod: the middle
        }

        // 0 for a fish whose bait we don't know (another mod's)
        internal static int KnownTier(Fish f)
        {
            System.Collections.IList baits = f != null && FFishBaits != null ? FFishBaits.GetValue(f) as System.Collections.IList : null;
            int best = 0;
            if (baits != null)
                foreach (object o in baits)
                {
                    Fish.BaitSetting b = o as Fish.BaitSetting;
                    int t;
                    if (b != null && b.m_bait != null && BaitTier.TryGetValue(b.m_bait.name, out t) && (best == 0 || t < best)) best = t;
                }
            return best;
        }

        // ---- the item

        [HarmonyPatch(typeof(ZNetScene), "Awake"), HarmonyPostfix]
        private static void SceneAwake(ZNetScene __instance)
        {
            if (!Plugin.PrimitiveRod.Value) return;
            GameObject p = Build(__instance.m_prefabs.Find(g => g != null && g.name == "FishingRod"));
            if (p == null) { Plugin.Log.LogWarning("Could not make the Primitive Fishing Rod: no fishing rod found."); return; }
            if (!__instance.m_prefabs.Contains(p)) __instance.m_prefabs.Add(p);
            FieldInfo named = AccessTools.Field(typeof(ZNetScene), "m_namedPrefabs");
            Dictionary<int, GameObject> map = named != null ? named.GetValue(__instance) as Dictionary<int, GameObject> : null;
            if (map != null) map[PrefabName.GetStableHashCode()] = p;
            Register(ObjectDB.instance);
        }

        [HarmonyPatch(typeof(ObjectDB), "Awake"), HarmonyPostfix, HarmonyPriority(Priority.Low)]
        private static void DbAwake(ObjectDB __instance) { Register(__instance); }

        [HarmonyPatch(typeof(ObjectDB), "CopyOtherDB"), HarmonyPostfix]
        private static void DbCopy(ObjectDB __instance) { Register(__instance); }

        private static GameObject Build(GameObject src)
        {
            if (_prefab != null) return _prefab;
            if (src == null) return null;
            if (_holder == null)
            {
                _holder = new GameObject("Tidekeeper_RodPrefabs");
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
            mine.m_description = "A bent stick, a twisted leather line and a bone hook glued with resin. "
                + "It only takes the basic bait, casts short and wears out fast. Good enough for perch.";
            mine.m_maxQuality = 1;
            mine.m_maxDurability = Mathf.Max(10f, sh.m_maxDurability * 0.5f);
            mine.m_durabilityPerLevel = 0f;
            mine.m_value = 0;
            mine.m_skillType = Skills.SkillType.Fishing;
            Attack a = sh.m_attack.Clone();
            a.m_projectileVel *= CastScale;
            a.m_projectileVelMin *= CastScale;
            if (Plugin.Cast.Value) a.m_drawDurationMin = CastTweaks.DrawSeconds;
            mine.m_attack = a;
            drop.m_itemData.m_durability = mine.m_maxDurability;
            Weather(p);
            Sprite icon = sh.m_icons != null && sh.m_icons.Length > 0 ? WornIcon(sh.m_icons[0]) : null;
            if (icon != null) mine.m_icons = new[] { icon };
            _prefab = p;
            Plugin.Detail("[rod] primitive rod made from " + src.name + ": velocity " + a.m_projectileVelMin.ToString("0.0") + "-" + a.m_projectileVel.ToString("0.0")
                + ", durability " + mine.m_maxDurability.ToString("0") + ", line strength " + PrimitiveStrength + ", tier " + PrimitiveTier);
            return p;
        }

        // ---- the worn look (the user: "change the colour, make it more beaten up"): the wood darker and greyer,
        // no shine, the metal dulled; the icon the same way

        private static readonly Color WornTint = new Color(0.6f, 0.5f, 0.4f);

        private static void Weather(GameObject p)
        {
            int n = 0;
            foreach (Renderer r in p.GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    Material m = new Material(mats[i]);
                    m.name = mats[i].name + " (worn)";
                    if (m.HasProperty("_Color")) m.color = Worn(m.color);
                    if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", m.GetFloat("_Glossiness") * 0.25f);
                    if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", m.GetFloat("_Metallic") * 0.3f);
                    mats[i] = m;
                    n++;
                }
                r.sharedMaterials = mats;
            }
            Plugin.Detail("[rod] primitive rod: " + n + " material(s) weathered");
        }

        private static Color Worn(Color c)
        {
            float g = c.grayscale;
            Color dull = Color.Lerp(c, new Color(g, g, g, c.a), 0.45f);   // half the colour gone
            return new Color(dull.r * WornTint.r, dull.g * WornTint.g, dull.b * WornTint.b, c.a);
        }

        private static Sprite WornIcon(Sprite src)
        {
            if (src == null || src.texture == null) return null;
            try
            {
                Texture2D tex = src.texture;
                Rect rect = src.textureRect;
                // game textures can't be read: copy it on the GPU first (as Beastkeeper's hare fur)
                RenderTexture rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                RenderTexture prev = RenderTexture.active;
                Graphics.Blit(tex, rt);
                RenderTexture.active = rt;
                int w = (int)rect.width, h = (int)rect.height;
                Texture2D copy = new Texture2D(w, h, TextureFormat.RGBA32, false);
                copy.ReadPixels(new Rect(rect.x, rect.y, w, h), 0, 0);
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
                Color[] px = copy.GetPixels();
                System.Random rnd = new System.Random(7);
                for (int i = 0; i < px.Length; i++)
                {
                    if (px[i].a <= 0.01f) continue;
                    Color c = Worn(px[i]);
                    if (rnd.NextDouble() < 0.06) c *= 0.7f;   // a few dark specks: grime
                    c.a = px[i].a;
                    px[i] = c;
                }
                copy.SetPixels(px);
                copy.Apply();
                Sprite s = Sprite.Create(copy, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), src.pixelsPerUnit);
                s.name = "TK_PrimitiveRodIcon";
                return s;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Could not make the Primitive Fishing Rod icon (it keeps the game's): " + e.Message);
                return null;
            }
        }

        private static void Register(ObjectDB db)
        {
            if (!Plugin.PrimitiveRod.Value || db == null || db.m_items == null || db.m_items.Count == 0) return;
            GameObject p = Build(db.m_items.Find(g => g != null && g.name == "FishingRod"));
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
            if (station == null) return;
            List<Piece.Requirement> reqs = new List<Piece.Requirement>();
            foreach (string[] kv in new[] { new[] { "Wood", "4" }, new[] { "Resin", "2" }, new[] { "LeatherScraps", "2" } })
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
            recipe.m_repairStation = station;
            recipe.m_minStationLevel = 1;
            recipe.m_resources = reqs.ToArray();
        }
    }
}
