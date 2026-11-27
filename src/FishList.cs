using System.Text;
using HarmonyLib;
using UnityEngine;

namespace Tidekeeper
{
    // Writes the game's fish to the log once (name, depth, baits, fight values, drops), to balance from real numbers.
    [HarmonyPatch]
    internal static class FishList
    {
        private static bool _done, _biteDone;
        // the game's is 0.1 for every fish: a fish rolls it each time it picks a new place to swim.
        // Agreed with the user: 25% for the basic-bait fish (Perch, Pike), 15% for the biome fish (special bait).
        internal const float BiteChanceCommon = 0.25f, BiteChanceSpecial = 0.15f;

        // Agreed with the user, 2026-11-26 (fifth test): bites took too long. A fish near the float now heads for it
        // more often (the game rolls m_baseHookChance each time the fish picks a new waypoint).
        [HarmonyPatch(typeof(ZNetScene), "Awake"), HarmonyPostfix]
        private static void MoreBites(ZNetScene __instance)
        {
            if (_biteDone || !Plugin.Fight.Value) return;
            _biteDone = true;
            foreach (GameObject g in __instance.m_prefabs)
            {
                Fish f = g != null ? g.GetComponent<Fish>() : null;
                if (f == null) continue;
                bool common = false;
                if (f.m_baits != null)
                    foreach (Fish.BaitSetting b in f.m_baits)
                        if (b.m_bait != null && b.m_bait.name == "FishingBait") common = true;
                float chance = Mathf.Max(f.m_baseHookChance, common ? BiteChanceCommon : BiteChanceSpecial);
                Plugin.Detail("[bite] " + g.name + (common ? " (basic bait)" : " (special bait)") + ": heads for the float " + f.m_baseHookChance + " -> " + chance
                    + " per new waypoint (every " + f.m_wpDurationMin + "-" + f.m_wpDurationMax + " s, swim range " + f.m_swimRange + " m)");
                f.m_baseHookChance = chance;
            }
        }

        [HarmonyPatch(typeof(ZNetScene), "Awake"), HarmonyPostfix]
        private static void Dump(ZNetScene __instance)
        {
            if (_done || !Plugin.DetailedLog.Value) return;
            _done = true;
            int n = 0;
            foreach (GameObject g in __instance.m_prefabs)
            {
                if (g == null) continue;
                Fish f = g.GetComponent<Fish>();
                if (f == null) continue;
                n++;
                StringBuilder sb = new StringBuilder();
                sb.Append("[fish] " + g.name + " '" + f.m_name + "' depth " + f.m_minDepth + "-" + f.m_maxDepth
                    + " speed " + f.m_speed + " hookForce " + f.m_hookForce + " stamina " + f.m_staminaUse + "/" + f.m_escapeStaminaUse
                    + " surge " + f.m_escapeMin + "-" + f.m_escapeMax + "s (+" + f.m_escapeMaxPerLevel + "/lvl) every " + f.m_escapeWaitMin + "-" + f.m_escapeWaitMax + "s"
                    + " hookChance " + f.m_baseHookChance + " baits:");
                if (f.m_baits != null)
                    foreach (Fish.BaitSetting b in f.m_baits)
                        sb.Append(" " + (b.m_bait != null ? b.m_bait.name : "?") + "=" + b.m_chance);
                ItemDrop d = g.GetComponent<ItemDrop>();
                if (d != null) sb.Append(" weight " + d.m_itemData.m_shared.m_weight + " maxQuality " + d.m_itemData.m_shared.m_maxQuality);
                if (f.m_extraDrops != null && !f.m_extraDrops.IsEmpty())
                {
                    sb.Append(" extra:");
                    foreach (DropTable.DropData dd in f.m_extraDrops.m_drops)
                        sb.Append(" " + (dd.m_item != null ? dd.m_item.name : "?") + "(" + dd.m_stackMin + "-" + dd.m_stackMax + ", w" + dd.m_weight + ")");
                    sb.Append(" chance " + f.m_extraDrops.m_dropChance);
                }
                Plugin.Log.LogInfo(sb.ToString());
            }
            Plugin.Log.LogInfo("[fish] " + n + " fish prefabs");

            GameObject rod = __instance.GetPrefab("FishingRod");
            ItemDrop rd = rod != null ? rod.GetComponent<ItemDrop>() : null;
            if (rd != null)
            {
                Attack a = rd.m_itemData.m_shared.m_attack;
                Plugin.Log.LogInfo("[rod] attack " + a.m_attackType + " bowDraw " + a.m_bowDraw + " drawMin " + a.m_drawDurationMin
                    + " s, drawStamina " + a.m_drawStaminaDrain + ", velocity " + a.m_projectileVelMin + "-" + a.m_projectileVel
                    + ", accuracy " + a.m_projectileAccuracyMin + "-" + a.m_projectileAccuracy + ", ammo " + rd.m_itemData.m_shared.m_ammoType);
            }
        }

        // the water's material, once, to find what makes the glare over the float
        private static bool _waterDone;

        internal static void DumpWater(Vector3 near)
        {
            if (_waterDone || !Plugin.DetailedLog.Value) return;
            _waterDone = true;
            WaterVolume best = null;
            float bd = float.MaxValue;
            foreach (WaterVolume w in Object.FindObjectsOfType<WaterVolume>())
            {
                float d = Vector3.Distance(w.transform.position, near);
                if (d < bd) { bd = d; best = w; }
            }
            if (best == null) { Plugin.Log.LogInfo("[water] no WaterVolume found"); return; }
            foreach (Renderer r in best.GetComponentsInChildren<Renderer>(true))
            {
                Material m = r.sharedMaterial;
                if (m == null || m.shader == null) continue;
                StringBuilder sb = new StringBuilder("[water] " + r.name + " shader " + m.shader.name + ":");
                int count = m.shader.GetPropertyCount();
                for (int i = 0; i < count; i++)
                {
                    string pn = m.shader.GetPropertyName(i);
                    UnityEngine.Rendering.ShaderPropertyType t = m.shader.GetPropertyType(i);
                    string v = t == UnityEngine.Rendering.ShaderPropertyType.Float || t == UnityEngine.Rendering.ShaderPropertyType.Range
                        ? m.GetFloat(pn).ToString("0.###") : (t == UnityEngine.Rendering.ShaderPropertyType.Color ? m.GetColor(pn).ToString() : t.ToString());
                    sb.Append(" " + pn + "=" + v);
                }
                Plugin.Log.LogInfo(sb.ToString());
            }
        }
    }
}
