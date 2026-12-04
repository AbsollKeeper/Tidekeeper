using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace Tidekeeper
{
    // Tidekeeper: fishing that is worth doing. Each module can be switched off.
    [BepInDependency("cdev.equipmentslots", BepInDependency.DependencyFlags.SoftDependency)]   // so its NextAmmo can be patched (Baits.PatchCdev)
    [BepInPlugin("felih.Tidekeeper", "Tidekeeper", VERSION)]
    public class Plugin : BaseUnityPlugin
    {
        public const string VERSION = "0.11.1";

        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> Fight, Cast, FightSounds, Alerts, AutoBait, PrimitiveRod, RodParts, Dishes, ResetLog, DetailedLog;
        internal static ConfigEntry<float> AlertVolume, LogScale;
        internal static ConfigEntry<KeyboardShortcut> LogKey;

        private void Awake()
        {
            Log = Logger;
            Fight = Config.Bind("1 - Fight", "LineTension", true,
                "The hooked fish fights back: hold block to reel in, ease off when it surges or the line snaps, and don't leave the line slack. "
                + "At 2 m the fish hangs from the rod: Use keeps it, Hide lets it go.");
            Cast = Config.Bind("2 - Cast", "CastBar", true,
                "A slower cast with a bar that shows how far it goes, and reeling an empty line brings the float back slowly over the water.");
            FightSounds = Config.Bind("1 - Fight", "Sounds", true, "Reel clicks and the fish thrashing during a fight.");
            Alerts = Config.Bind("3 - Alerts", "BiteAlerts", true,
                "No text, only things you feel: a small plip and a tug of the rod when a fish nibbles and can be hooked, a soft low tone when it ignores your bait, and bubbles from the float when it lands near fish that take your bait (one per fish, up to three).");
            AlertVolume = Config.Bind("3 - Alerts", "Volume", 1f, new ConfigDescription("Volume of the bite plip, the wrong-bait tone and the bubbles.", new AcceptableValueRange<float>(0f, 2f)));
            LogKey = Config.Bind("6 - Log", "Key", new KeyboardShortcut(KeyCode.I),
                "Opens Ægir's Log, your fishing log. With the Recipe Book or Wavekeeper on the same key, it opens a wheel with one choice for each.");
            LogScale = Config.Bind("6 - Log", "Scale", 1f, new ConfigDescription("Size of the log window (1 = normal).", new AcceptableValueRange<float>(0.6f, 2f)));
            ResetLog = Config.Bind("9 - Debug", "ResetLog", false, "Set to true to wipe your character's fishing log the next time it loads (it turns itself back off).");
            PrimitiveRod = Config.Bind("5 - Rod", "PrimitiveRod", true,
                "A Primitive Fishing Rod made at the workbench (4 wood, 2 resin, 2 leather scraps): short cast, weaker line, basic bait only. Needs a restart.");
            RodParts = Config.Bind("5 - Rod", "RodParts", true,
                "Rod parts (line, reel, grip, hook) made at the forge and fitted at a Rod Stand; Haldor's rod then starts with only the meadows' and the black forest's fish, and the Line part opens the rest. A part's recipe opens once every fish below its tier is in your log. Needs a restart.");
            AutoBait = Config.Bind("4 - Bait", "AutomaticBait", true,
                "No need to equip a bait: a fish bites if its bait is in your bag or your Bait Pouch, and only that bait is used up when you hook it. Casting still needs at least one bait.");
            Dishes = Config.Bind("7 - Dishes", "BiomeDishes", true,
                "One cauldron dish per biome, made with that biome's fish, with a bonus useful there while it lasts. A dish's recipe opens the first time you catch one of its fish. Needs a restart.");
            DetailedLog = Config.Bind("9 - Debug", "DetailedLog", false, "Writes what each cast and fight does to the BepInEx log.");
            Harmony h = new Harmony("felih.Tidekeeper");
            h.PatchAll();
            Baits.PatchCdev(h);
            int n = 0;
            foreach (MethodBase m in h.GetPatchedMethods())
            {
                n++;
                Detail("[patch] " + m.DeclaringType.Name + "." + m.Name);
            }
            Log.LogInfo("Tidekeeper " + VERSION + " loaded, " + n + " game methods patched");
        }

        private void Update()
        {
            Tidekeeper.Fight.Keys();
            KeepWheel.Update();
            FishRecords.Update();
            Parts.Locks(false);
            Tidekeeper.Dishes.Locks(false);
            Tidekeeper.Dishes.Wisp();
            RodWindow.Update();
            RodLook.Snapshot();
        }

        private void LateUpdate()
        {
            Tremble.Apply();
            Sounds.Update();
        }

        private void OnGUI()
        {
            FightHud.Draw();
            CastHud.Draw();
            LogBook.Draw();
            KeepWheel.Draw();
            RodWindow.Draw();
        }

        internal static void Detail(string s)
        {
            if (DetailedLog.Value) Log.LogInfo(s);
        }
    }
}
