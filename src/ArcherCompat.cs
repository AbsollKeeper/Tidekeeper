using System.Reflection;
using HarmonyLib;

namespace Tidekeeper
{
    // Vikings Archer (the user, 2026-11-30): its bow abilities (Barrage, Multi Shot, Ricochet, Death Mark) take the
    // block button of anything it thinks is a drawn bow, and the fishing rod draws like a bow, so holding block to
    // reel in said "No arrows available." Its single "is this a bow?" check now says no for a fishing rod, so the
    // block button reels the line again. Without Vikings Archer this does nothing.
    [HarmonyPatch]
    internal static class ArcherCompat
    {
        private const string Profiles = "Vikings_Archer.AbilityProfiles";

        [HarmonyPrepare]
        private static bool Prepare() { return Target() != null; }

        [HarmonyTargetMethod]
        private static MethodBase Target()
        {
            System.Type t = AccessTools.TypeByName(Profiles);
            return t != null ? AccessTools.Method(t, "IsBowDraw") : null;
        }

        [HarmonyPostfix]
        private static void NotARod(ItemDrop.ItemData weapon, ref bool __result)
        {
            if (__result && Baits.Rod(weapon)) __result = false;
        }
    }
}
