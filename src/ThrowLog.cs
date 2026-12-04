using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Tidekeeper
{
    // DetailedLog only (user, 2026-12-04: "my character was thrown off the boat"): while you are fishing, and for a few
    // seconds after, write what touches you, and what was happening when your speed (or your boat's) suddenly changes.
    [HarmonyPatch]
    internal static class ThrowLog
    {
        private const float After = 10f, Jolt = 3f, Fast = 9f;
        private static readonly FieldInfo FBody = AccessTools.Field(typeof(Character), "m_body");
        private static readonly Dictionary<string, float> Touched = new Dictionary<string, float>();
        private static float _until, _nextWrite;
        private static Vector3 _last, _lastShip;
        private static bool _had;

        private static bool On(Character c) { return Plugin.DetailedLog.Value && c != null && c == Player.m_localPlayer; }

        private static string Describe(Collider c)
        {
            Component who = (Component)c.GetComponentInParent<Fish>() ?? c.GetComponentInParent<FishingFloat>();
            if (who == null) who = c.GetComponentInParent<Ship>();
            Rigidbody b = c.attachedRigidbody;
            return (who != null ? who.GetType().Name + " " + who.name : (b != null ? b.name : c.transform.root.name)) + "/" + c.name;
        }

        [HarmonyPatch(typeof(Character), "OnCollisionStay"), HarmonyPostfix]
        private static void Touch(Character __instance, Collision collision)
        {
            if (!On(__instance) || Time.time > _until || collision.collider == null) return;
            string n = Describe(collision.collider);
            float t;
            bool again = Touched.TryGetValue(n, out t) && Time.time - t < 2f;
            Touched[n] = Time.time;
            if (!again) Plugin.Detail("[boat] you touch " + n + " (hit " + collision.relativeVelocity.magnitude.ToString("0.0") + " m/s, push " + collision.impulse.magnitude.ToString("0") + ")");
        }

        [HarmonyPatch(typeof(Character), "CustomFixedUpdate"), HarmonyPostfix]
        private static void Watch(Character __instance)
        {
            if (!On(__instance)) return;
            Player p = (Player)__instance;
            if (Fight.Active || Fight.FloatOut(p)) _until = Time.time + After;
            Rigidbody body = (Rigidbody)FBody.GetValue(p);
            if (body == null || Time.time > _until) { _had = false; return; }
            Vector3 v = body.linearVelocity;
            Ship ship = Boats.Under(p.transform.position);
            Rigidbody sb = ship != null ? ship.GetComponent<Rigidbody>() : null;
            Vector3 sv = sb != null ? sb.linearVelocity : Vector3.zero;
            bool jolt = _had && ((v - _last).magnitude > Jolt || (sv - _lastShip).magnitude > Jolt || v.magnitude > Fast);
            if (jolt && Time.time >= _nextWrite)
            {
                _nextWrite = Time.time + 0.2f;
                List<string> near = new List<string>();
                foreach (KeyValuePair<string, float> kv in Touched) if (Time.time - kv.Value < 0.5f) near.Add(kv.Key);
                string fight = "no fish on the line";
                if (Fight.Active)
                {
                    FightState st = Fight.Shown;
                    Vector3 d = st.Fish.transform.position - p.transform.position;
                    fight = (st.Hanging ? "fish hanging" : (st.Freeing ? "fish being pulled free" : "fighting")) + ", fish " + st.Fish.name + " " + d.magnitude.ToString("0.0") + " m away, " + d.y.ToString("0.0") + " m up";
                }
                Plugin.Detail("[boat] JOLT: you " + _last.ToString("F1") + " -> " + v.ToString("F1") + ", boat " + (ship != null ? ship.name + " " + _lastShip.ToString("F1") + " -> " + sv.ToString("F1") + ", tilt " + Vector3.Angle(ship.transform.up, Vector3.up).ToString("0") : "none") + "; " + fight
                    + "; touching: " + (near.Count > 0 ? string.Join(", ", near.ToArray()) : "nothing"));
            }
            _last = v;
            _lastShip = sv;
            _had = true;
        }
    }
}
