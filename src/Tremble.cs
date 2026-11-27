using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Tidekeeper
{
    // The fisher feels the fish (agreed with the user, 2026-11-26, "like Beastkeeper's lasso"):
    // - the camera shakes, as strong as Beastkeeper's tug (Fight.Shake);
    // - the body trembles: the model is nudged a little each frame while the shake lasts, then put back exactly;
    // - while you reel against a hard pull (tension high), dust and the sliding sound come from your feet,
    //   the effect the game plays when you slide down a steep slope (Beastkeeper's "dig your heels in").
    [HarmonyPatch]
    internal static class Tremble
    {
        private static float _amp;            // 0..1, how hard the body trembles now
        private static Transform _model;      // the player's model (the animator's transform)
        private static bool _moved;
        private static readonly FieldInfo Sliding = AccessTools.Field(typeof(Character), "m_sliding");

        internal static void Kick(float strength) { _amp = Mathf.Max(_amp, Mathf.Clamp01(strength / 2.5f)); }

        // after the animator, so the nudge is not overwritten (called from Plugin.LateUpdate)
        internal static void Apply()
        {
            Player p = Player.m_localPlayer;
            if (_model != null && _moved) { _model.localPosition = Vector3.zero; _model.localRotation = Quaternion.identity; _moved = false; }
            if (p == null || _amp <= 0.01f) { _amp = 0f; return; }
            if (_model == null || !_model.IsChildOf(p.transform))
            {
                Animator an = p.GetComponentInChildren<Animator>();
                _model = an != null ? an.transform : null;
                if (_model == null) return;
            }
            _model.localPosition = new Vector3(Random.Range(-1f, 1f), Random.Range(-0.5f, 0.5f), Random.Range(-1f, 1f)) * 0.035f * _amp;
            _model.localRotation = Quaternion.Euler(Random.Range(-1f, 1f) * 2f * _amp, Random.Range(-1f, 1f) * 4f * _amp, Random.Range(-1f, 1f) * 2f * _amp);
            _moved = true;
            _amp = Mathf.MoveTowards(_amp, 0f, Time.deltaTime * 2.5f);
        }

        // dust and the sliding sound at your feet while reeling hard
        private static bool Digging(Character c)
        {
            if (c != Player.m_localPlayer || !Fight.Active || Fight.Shown.Hanging) return false;
            return Fight.Shown.Reeling && (Fight.Shown.Tension >= 0.6f || Fight.Shown.Phase == 1);
        }

        [HarmonyPatch(typeof(Character), "UpdateContinousEffects"), HarmonyPrefix]
        private static void Before(Character __instance, out bool __state)
        {
            __state = false;
            if (Sliding == null || !Digging(__instance) || (bool)Sliding.GetValue(__instance)) return;
            __state = true;
            Sliding.SetValue(__instance, true);
        }

        [HarmonyPatch(typeof(Character), "UpdateContinousEffects"), HarmonyPostfix]
        private static void After(Character __instance, bool __state)
        {
            if (__state) Sliding.SetValue(__instance, false);
        }
    }
}
