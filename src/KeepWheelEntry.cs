using UnityEngine;

namespace Tidekeeper
{
    // What Tidekeeper puts on the shared I wheel (KeepWheel.cs): Ægir's Log. The other mods read this class by reflection,
    // so its name, namespace and public static methods must stay as they are.
    public static class KeepWheelEntry
    {
        public static string Label() { return "Ægir's Log"; }
        public static int Order() { return 0; }
        public static KeyCode Key() { return Plugin.LogKey.Value.MainKey; }
        public static Sprite Icon() { return KeepWheel.ItemIcon("Fish1"); }
        public static void Show(Player p) { LogBook.Show(p); }
        public static bool Visible() { return LogBook.Open; }
        public static void Hide() { LogBook.Open = false; }

        internal static bool KeyDown() { return Plugin.LogKey.Value.IsDown(); }
        internal static void Debug(string s) { Plugin.Detail(s); }
        internal static void Warn(string s) { Plugin.Log.LogWarning(s); }
    }
}
