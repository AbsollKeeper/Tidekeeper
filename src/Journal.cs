using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using HarmonyLib;

namespace Tidekeeper
{
    // Ægir's Log, the data (the plan's step 5). What each player knows about each fish, kept in the player's own save
    // (Player.m_customData), so it goes with the character to any world or server:
    // - seen: a fish was within 10 m of where your float landed (the user, 2026-11-26);
    // - bait: it nibbled your float with the right bait, so you know what it likes;
    // - caught / released / escaped, the longest and the heaviest one.
    // Every fish you lift out gets a length and a weight, rolled in its species' range and pushed up by its level,
    // written into the fish item when you keep it. The window that shows all this comes next.
    [HarmonyPatch]
    internal static class Journal
    {
        private const string Key = "felih.Tidekeeper.journal";
        internal const string SizeKey = "felih.Tidekeeper.size";   // on a kept fish: "52.3|1.84" (cm|kg)
        internal const float SeenRange = 10f;

        internal class Entry
        {
            public bool Seen, Bait, Caught;
            public int Kept, Released, Escaped;
            public float BestCm, BestKg;
        }

        // length range in cm and the weight of the longest, per species (the game has no sizes: these are ours)
        private static readonly Dictionary<string, float[]> Sizes = new Dictionary<string, float[]>
        {
            { "Fish1", new[] { 15f, 45f, 1.2f } },      // perch
            { "Fish2", new[] { 40f, 120f, 12f } },      // pike
            { "Fish3", new[] { 80f, 220f, 180f } },     // tuna
            { "Fish4_cave", new[] { 5f, 18f, 0.15f } }, // tetra
            { "Fish5", new[] { 40f, 110f, 14f } },      // trollfish
            { "Fish6", new[] { 25f, 70f, 3f } },        // giant herring
            { "Fish7", new[] { 50f, 150f, 45f } },      // grouper
            { "Fish8", new[] { 40f, 110f, 15f } },      // coral cod
            { "Fish9", new[] { 40f, 120f, 25f } },      // anglerfish
            { "Fish10", new[] { 50f, 140f, 30f } },     // northern salmon
            { "Fish11", new[] { 20f, 70f, 5f } },       // magmafish
            { "Fish12", new[] { 10f, 45f, 2.5f } },     // pufferfish
        };

        internal static string Id(Fish f) { return f != null ? Utils.GetPrefabName(f.gameObject.name) : ""; }

        // ---- reading and writing the player's save

        private static Player _for;
        private static Dictionary<string, Entry> _data;

        internal static Dictionary<string, Entry> All(Player p)
        {
            if (p == null) return new Dictionary<string, Entry>();
            if (_for == p && _data != null) return _data;
            _for = p;
            _data = new Dictionary<string, Entry>();
            if (Plugin.ResetLog.Value && p.m_customData != null)
            {
                p.m_customData.Remove(Key);
                Plugin.ResetLog.Value = false;
                Plugin.Log.LogInfo("[log] your fishing log was wiped (ResetLog)");
            }
            string raw;
            if (p.m_customData != null && p.m_customData.TryGetValue(Key, out raw) && !string.IsNullOrEmpty(raw))
                foreach (string part in raw.Split(';'))
                {
                    string[] kv = part.Split('=');
                    if (kv.Length != 2) continue;
                    string[] v = kv[1].Split('|');
                    if (v.Length < 6) continue;
                    try
                    {
                        int flags = int.Parse(v[0], CultureInfo.InvariantCulture);
                        _data[kv[0]] = new Entry
                        {
                            Seen = (flags & 1) != 0, Bait = (flags & 2) != 0, Caught = (flags & 4) != 0,
                            Kept = int.Parse(v[1], CultureInfo.InvariantCulture), Released = int.Parse(v[2], CultureInfo.InvariantCulture),
                            Escaped = int.Parse(v[3], CultureInfo.InvariantCulture),
                            BestCm = float.Parse(v[4], CultureInfo.InvariantCulture), BestKg = float.Parse(v[5], CultureInfo.InvariantCulture)
                        };
                    }
                    catch (Exception) { }
                }
            return _data;
        }

        private static Entry Get(Player p, string id)
        {
            Dictionary<string, Entry> all = All(p);
            Entry e;
            if (!all.TryGetValue(id, out e)) { e = new Entry(); all[id] = e; }
            return e;
        }

        private static void Save(Player p)
        {
            if (p == null || _data == null || _for != p) return;
            StringBuilder sb = new StringBuilder();
            foreach (KeyValuePair<string, Entry> kv in _data)
            {
                Entry e = kv.Value;
                int flags = (e.Seen ? 1 : 0) | (e.Bait ? 2 : 0) | (e.Caught ? 4 : 0);
                if (sb.Length > 0) sb.Append(';');
                sb.Append(kv.Key).Append('=').Append(flags.ToString(CultureInfo.InvariantCulture))
                  .Append('|').Append(e.Kept.ToString(CultureInfo.InvariantCulture))
                  .Append('|').Append(e.Released.ToString(CultureInfo.InvariantCulture))
                  .Append('|').Append(e.Escaped.ToString(CultureInfo.InvariantCulture))
                  .Append('|').Append(e.BestCm.ToString("0.0", CultureInfo.InvariantCulture))
                  .Append('|').Append(e.BestKg.ToString("0.00", CultureInfo.InvariantCulture));
            }
            if (p.m_customData == null) p.m_customData = new Dictionary<string, string>();
            p.m_customData[Key] = sb.ToString();
            Parts.Locks(true);   // a full tier in the log opens the next rod parts
            Dishes.Locks(true);  // a first catch opens its dish
        }

        // ---- what happens at the water

        internal static void Seen(Player p, Fish f)
        {
            if (p == null || f == null) return;
            Entry e = Get(p, Id(f));
            if (e.Seen) return;
            e.Seen = true;
            Save(p);
            Plugin.Detail("[log] seen for the first time: " + Id(f));
        }

        internal static void BaitKnown(Player p, Fish f)
        {
            if (p == null || f == null) return;
            Entry e = Get(p, Id(f));
            if (e.Bait && e.Seen) return;
            e.Seen = e.Bait = true;
            Save(p);
            Plugin.Detail("[log] now you know what " + Id(f) + " likes");
        }

        internal static void Escaped(Player p, Fish f)
        {
            if (p == null || f == null) return;
            Entry e = Get(p, Id(f));
            e.Seen = true;
            e.Escaped++;
            Save(p);
        }

        // the fish is lifted out: its length and weight, and whether it beats your best (shown on the hanging card)
        internal static void Measure(Player p, FightState st)
        {
            float[] r;
            string id = Id(st.Fish);
            if (!Sizes.TryGetValue(id, out r)) r = new[] { 30f, 90f, 8f };
            float t = UnityEngine.Random.value;
            float lvl = Mathf.Clamp01((st.Quality - 1) / 4f);                   // level 1..5 -> 0..1
            // each star lifts both ends of the range (the user: "a 2-star should give the best trophy"):
            // no star 0-60%, 4 stars 40-100%, so the biggest possible fish always grows with the stars
            float u = Mathf.Clamp01(Mathf.Lerp(0.4f * lvl, 0.6f + 0.4f * lvl, t));
            st.LenCm = Mathf.Lerp(r[0], r[1], u);
            st.Kg = r[2] * Mathf.Pow(st.LenCm / r[1], 3f) * UnityEngine.Random.Range(0.9f, 1.1f);
            Entry e = p != null ? Get(p, id) : null;
            st.FirstCatch = e != null && !e.Caught;
            st.NewRecord = e != null && e.Caught && (st.LenCm > e.BestCm || st.Kg > e.BestKg);
            Plugin.Detail("[log] " + id + " level " + st.Quality + ": " + st.LenCm.ToString("0.0") + " cm, " + st.Kg.ToString("0.00") + " kg"
                + (st.FirstCatch ? ", first one!" : (st.NewRecord ? ", new record!" : "")));
            if (st.FirstCatch || st.NewRecord)
            {
                // test 14, the user: "I didn't see it, I thought it would stand out more". Heard, seen on the fish
                // (the game's skill level-up burst around it) and a banner (FightHud)
                Alerts.Fanfare(st.FirstCatch);
                if (p != null && p.m_skillLevelupEffects != null && st.Fish != null)
                    p.m_skillLevelupEffects.Create(st.Fish.transform.position, Quaternion.identity, null, 1f, -1, ZDOID.None);
                st.BannerAt = Time.time;
            }
        }

        // kept or let go: it counts as caught either way (the plan: a released fish counts in the log)
        internal static void Landed(Player p, FightState st, bool kept)
        {
            if (p == null || st.Fish == null) return;
            Entry e = Get(p, Id(st.Fish));
            e.Seen = e.Bait = e.Caught = true;
            if (kept) e.Kept++; else e.Released++;
            if (st.LenCm > e.BestCm) e.BestCm = st.LenCm;
            if (st.Kg > e.BestKg) e.BestKg = st.Kg;
            Save(p);
            FishRecords.Submit(p, Id(st.Fish), st.Kg, st.LenCm);
            if (kept)
            {
                ItemDrop d = st.Fish.GetComponent<ItemDrop>();   // the item you get is a copy of this one
                if (d != null)
                {
                    if (d.m_itemData.m_customData == null) d.m_itemData.m_customData = new Dictionary<string, string>();
                    d.m_itemData.m_customData[SizeKey] = st.LenCm.ToString("0.0", CultureInfo.InvariantCulture) + "|" + st.Kg.ToString("0.00", CultureInfo.InvariantCulture);
                }
            }
        }

        // a fish picked up by hand (stranded on the shore after a storm, or spawned) counts as caught too (the user,
        // 2026-11-27: "if the player picks up the fish stranded on land, shouldn't it count?"). One already measured
        // (yours or someone's catch, dropped) only opens the log, it isn't counted again.
        [HarmonyPatch(typeof(Fish), "Pickup"), HarmonyPostfix]
        private static void PickedUp(Fish __instance, Humanoid character, bool __result)
        {
            Player p = character as Player;
            if (!__result || p == null || p != Player.m_localPlayer || __instance == null) return;
            Entry e = Get(p, Id(__instance));
            ItemDrop d = __instance.GetComponent<ItemDrop>();
            bool measured = d != null && d.m_itemData.m_customData != null && d.m_itemData.m_customData.ContainsKey(SizeKey);
            bool first = !e.Caught;
            e.Seen = e.Caught = true;
            if (!measured) e.Kept++;
            Save(p);
            Plugin.Detail("[log] picked up by hand: " + Id(__instance) + (first ? ", first one" : "") + (measured ? " (already measured)" : ""));
        }

        internal static string Weight(float kg) { return kg < 1f ? (kg * 1000f).ToString("0") + " g" : kg.ToString("0.0") + " kg"; }
    }
}
