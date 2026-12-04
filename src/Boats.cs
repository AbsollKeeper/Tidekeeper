using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Tidekeeper
{
    // Fish and fishing floats don't collide with boats (user, 2026-12-04, and GitHub issue 1: the boat flipped at the end
    // of a fight). Near the end the line drags the fish under or through your own hull, and the fish being slid or lifted
    // is moved by hand, so it pushed the boat up and over.
    [HarmonyPatch]
    internal static class Boats
    {
        private static readonly List<Ship> Ships = new List<Ship>();

        [HarmonyPatch(typeof(Ship), "Awake"), HarmonyPostfix]
        private static void NewShip(Ship __instance)
        {
            Ships.RemoveAll(s => s == null);
            Ships.Add(__instance);
            foreach (Fish f in Object.FindObjectsOfType<Fish>()) Ignore(f, __instance);
            foreach (FishingFloat f in Object.FindObjectsOfType<FishingFloat>()) Ignore(f, __instance);
        }

        [HarmonyPatch(typeof(Fish), "Awake"), HarmonyPostfix]
        private static void NewFish(Fish __instance) { All(__instance); }

        [HarmonyPatch(typeof(FishingFloat), "Awake"), HarmonyPostfix]
        private static void NewFloat(FishingFloat __instance) { All(__instance); }

        private static void All(Component thing)
        {
            foreach (Ship s in Ships) if (s != null) Ignore(thing, s);
        }

        private static void Ignore(Component thing, Ship ship)
        {
            Collider[] hull = ship.GetComponentsInChildren<Collider>(true);
            foreach (Collider a in thing.GetComponentsInChildren<Collider>(true))
            {
                if (a.isTrigger) continue;
                foreach (Collider b in hull) if (!b.isTrigger) Physics.IgnoreCollision(a, b, true);
            }
        }

        // From the moment the fight starts, the fish and the float pass through every player and boat (user,
        // 2026-12-04: thrown off the boat). The fish is moved by hand while slid, lifted or hanging, so a touch launched
        // whoever it touched. Boats are done again here: the game forgets an ignored pair if a collider is switched off.
        internal static void FightStarts(Fish fish, FishingFloat ff)
        {
            int pairs = 0;
            foreach (Component thing in new Component[] { fish, ff })
            {
                foreach (Ship s in Ships) if (s != null) Ignore(thing, s);
                foreach (Collider a in thing.GetComponentsInChildren<Collider>())
                {
                    if (a.isTrigger) continue;
                    foreach (Player p in Player.GetAllPlayers())
                        foreach (Collider b in p.GetComponentsInChildren<Collider>())
                            if (!b.isTrigger) { Physics.IgnoreCollision(a, b, true); pairs++; }
                }
            }
            Plugin.Detail("[boat] fish and float pass through players (" + pairs + " collider pairs) and boats");
        }

        // the boat you are on or right next to (for ThrowLog)
        internal static Ship Under(Vector3 at)
        {
            Ship best = null;
            float near = 8f;
            foreach (Ship s in Ships)
            {
                if (s == null) continue;
                float d = Vector3.Distance(s.transform.position, at);
                if (d < near) { near = d; best = s; }
            }
            return best;
        }

        // a boat isn't something the line snags on any more
        internal static bool Is(Collider c) { return c.GetComponentInParent<Ship>() != null; }
    }
}
