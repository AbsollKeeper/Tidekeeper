using HarmonyLib;

namespace Tidekeeper
{
    // Hugin's tips (the user, 2026-11-30: "esse tipo de dica a gente pode fazer o pássaro falar"), the game's own
    // raven, once per character like the game's tutorials:
    //   - the first time you hold a fishing rod: the log, and catching every fish of a tier opens the rod parts;
    //   - the first time you build a Rod Stand: what the four parts do.
    [HarmonyPatch]
    internal static class Raven
    {
        private const string RodTip = "tidekeeper_rod", StandTip = "tidekeeper_rodstand";

        // our texts join the game's list when the tutorial system wakes up
        [HarmonyPatch(typeof(Tutorial), "Awake"), HarmonyPostfix]
        private static void AddTexts(Tutorial __instance)
        {
            if (__instance == null || __instance.m_texts == null) return;
            Add(__instance, RodTip, "Fishing",
                "Every fish you land is written in your fishing log (" + Plugin.LogKey.Value + ").\n\n" +
                "Land every fish of the Meadows and the Black Forest, and the forge will know how to make bronze rod parts: " +
                "a line, a reel, a grip and a hook. Fill the log further and better metals follow.");
            Add(__instance, StandTip, "Rod Stand",
                "Lay your rod here to fit the parts made at the forge.\n\n" +
                "Tougher fish fight in four ways, and each part takes one of them back: " +
                "the line holds their pull, the reel tires them sooner, the grip softens their surges, and the hook sets before they spit it.");
        }

        private static void Add(Tutorial t, string name, string topic, string text)
        {
            t.m_texts.RemoveAll(x => x != null && x.m_name == name);
            t.m_texts.Add(new Tutorial.TutorialText { m_name = name, m_topic = topic, m_label = topic, m_text = text, m_isMunin = false });
        }

        // the first rod in hand
        [HarmonyPatch(typeof(Humanoid), "EquipItem"), HarmonyPostfix]
        private static void Equipped(Humanoid __instance, ItemDrop.ItemData item, bool __result)
        {
            if (!__result || item == null || __instance != Player.m_localPlayer || !Plugin.RodParts.Value) return;
            if (item.m_shared.m_skillType != Skills.SkillType.Fishing) return;
            Show(RodTip);
        }

        // the first Rod Stand built
        [HarmonyPatch(typeof(Player), "PlacePiece"), HarmonyPostfix]
        private static void Placed(Player __instance, Piece piece)
        {
            if (__instance != Player.m_localPlayer || piece == null || piece.gameObject.name != RodStand.PrefabName) return;
            Show(StandTip);
        }

        private static void Show(string name)
        {
            Player p = Player.m_localPlayer;
            if (p == null || Tutorial.instance == null || p.HaveSeenTutorial(name)) return;
            p.ShowTutorial(name, false);
            Plugin.Detail("[raven] tip " + name);
        }
    }
}
