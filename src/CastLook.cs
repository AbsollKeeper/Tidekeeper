using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Tidekeeper
{
    // The cast line and the float wear the rod's parts too (the user, 2026-11-27: "the line, once cast, doesn't
    // have the colours we applied; and the float should be like the hook"): the line takes the Line part's metal
    // (its colour, and eitr's glow), the float the Hook part's metal, as RodLook paints the rod. Your own cast only.
    [HarmonyPatch]
    internal static class CastLook
    {
        private static readonly FieldInfo FRenderer = AccessTools.Field(typeof(LineConnect), "m_lineRenderer");

        // the float in the water
        [HarmonyPatch(typeof(FishingFloat), "Setup"), HarmonyPostfix]
        private static void Dress(FishingFloat __instance, ItemDrop.ItemData item) { if (__instance != null) Dress(__instance.gameObject, item, "float"); }

        // the float flying out: a projectile of its own that becomes the float where it lands
        [HarmonyPatch(typeof(Projectile), "Setup"), HarmonyPostfix]
        private static void DressFlying(Projectile __instance, ItemDrop.ItemData item) { if (__instance != null) Dress(__instance.gameObject, item, "flying"); }

        private static void Dress(GameObject go, ItemDrop.ItemData item, string what)
        {
            if (!Plugin.RodParts.Value || item == null || !Parts.Takes(item)) return;
            try
            {
                int line = Parts.TierOn(item, Parts.Slot.Line), hook = Parts.TierOn(item, Parts.Slot.Hook);
                if (line > 0)
                    foreach (LineConnect lc in go.GetComponentsInChildren<LineConnect>(true)) Line(lc, line);
                if (hook > 0)
                    foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
                    {
                        if (r is LineRenderer || r is TrailRenderer || r.GetType().Name == "ParticleSystemRenderer") continue;
                        Material[] ms = r.sharedMaterials;
                        for (int i = 0; i < ms.Length; i++) if (ms[i] != null) ms[i] = FloatMetal(ms[i], hook);
                        r.sharedMaterials = ms;
                        if (Told.Add(what + r.name)) Plugin.Detail("[rodlook] cast " + what + ": " + r.GetType().Name + " " + r.name + ", texture " + (ms.Length > 0 && ms[0] != null && ms[0].mainTexture != null));
                    }
                Plugin.Detail("[rodlook] cast " + what + ": line tier " + line + ", float tier " + hook);
            }
            catch (System.Exception e) { Plugin.Detail("[rodlook] cast look: " + e.Message); }
        }

        private static readonly System.Collections.Generic.HashSet<string> Told = new System.Collections.Generic.HashSet<string>();
        private static readonly System.Collections.Generic.Dictionary<string, Material> Plain = new System.Collections.Generic.Dictionary<string, Material>();
        private static readonly System.Collections.Generic.HashSet<Material> Ours = new System.Collections.Generic.HashSet<Material>();

        // the float as the hook: its texture tinted (RodLook.Metal); a float with no texture gets its colour tinted
        private static Material FloatMetal(Material src, int tier)
        {
            if (Ours.Contains(src)) return src;
            if (src.mainTexture != null) { Material t = RodLook.Metal(src, tier, 4); Ours.Add(t); return t; }
            string key = src.GetInstanceID() + "_" + tier;
            Material m;
            if (Plain.TryGetValue(key, out m) && m != null) return m;
            RodLook.Look l = RodLook.LookOf(RodLook.MetalIndex(tier), 4);
            m = new Material(src);
            m.name = "TK " + src.name + " " + tier;
            Color b = src.HasProperty("_Color") ? src.GetColor("_Color") : Color.white;
            float lum = 0.3f * b.r + 0.59f * b.g + 0.11f * b.b, k = Mathf.Min(1.2f, l.Floor + lum * l.Span);
            Color c = Color.Lerp(b, l.Color * k, Mathf.Max(0.6f, l.Tint));
            c.a = b.a;
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", l.Gloss);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", l.Shine);
            Plain[key] = m;
            Ours.Add(m);
            return m;
        }

        // the line in the metal's colour; eitr's brighter than white, so it glows
        private static void Line(LineConnect lc, int tier)
        {
            LineRenderer lr = lc != null && FRenderer != null ? FRenderer.GetValue(lc) as LineRenderer : null;
            if (lr == null) lr = lc != null ? lc.GetComponent<LineRenderer>() : null;
            if (lr == null) return;
            RodLook.Look l = RodLook.LookOf(RodLook.MetalIndex(tier), 1);
            Color c = l.Color;
            if (l.Glow > 0f) c = c * (1f + l.Glow);
            c.a = 1f;
            Material m = lr.material;   // the line's own copy
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_TintColor")) m.SetColor("_TintColor", c);
            if (l.Glow > 0f && m.HasProperty("_EmissionColor")) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", l.Color * l.Glow); }
            lr.startColor = c;
            lr.endColor = c;
            if (Plugin.DetailedLog.Value) Plugin.Detail("[rodlook] cast line shader " + m.shader.name + ": color " + m.HasProperty("_Color") + ", tint " + m.HasProperty("_TintColor") + ", emission " + m.HasProperty("_EmissionColor"));
        }
    }
}
