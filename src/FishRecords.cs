using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace Tidekeeper
{
    // World records for each fish (the user, 2026-12-01: "a leaderboard for the fish too, same scheme as Wave Records"):
    // the heaviest of each fish each angler landed on this world, shown in Ægir's Log on the fish's page.
    //  - Yours is kept on your character, per world. The first time on a world it starts from the best in your log.
    //  - Your character carries the best few of each fish you know (you included) in its network data. When you are
    //    near another angler with the mod, the game already sends you their character, so you read their list and keep
    //    the heavier catch of each angler: records pass from angler to angler like word of mouth.
    internal static class FishRecords
    {
        private const int SharePerFish = 5;
        private const float ReadEvery = 3f, SendEvery = 5f;
        private const string ZKey = "tk_records";
        private const string SaveKey = "Tidekeeper_records_";

        internal class Entry { public long Id; public string Fish, Name; public float Kg, Cm; public long Day; }

        // fish id -> angler id -> their heaviest
        private static readonly Dictionary<string, Dictionary<long, Entry>> Table = new Dictionary<string, Dictionary<long, Entry>>();
        private static string _world;
        private static Player _for;
        private static bool _dirty, _sendDirty;
        private static float _nextRead, _nextSend;
        private static readonly Dictionary<long, string> _seen = new Dictionary<long, string>();

        private static string World() { return ZNet.instance != null ? ZNet.instance.GetWorldUID().ToString(CultureInfo.InvariantCulture) : "0"; }
        internal static long Today() { return (long)(DateTime.UtcNow - new DateTime(2026, 1, 1)).TotalDays; }

        private static void Load(Player p)
        {
            string w = World();
            if (p == _for && w == _world) return;
            _for = p; _world = w;
            Table.Clear(); _seen.Clear();
            string raw;
            if (p.m_customData.TryGetValue(SaveKey + w, out raw)) Merge(raw, false);
            else
            {
                // first time on this world: your log's best of each fish
                foreach (KeyValuePair<string, Journal.Entry> kv in Journal.All(p))
                    if (kv.Value.Caught && kv.Value.BestKg > 0f) Put(p, kv.Key, kv.Value.BestKg, kv.Value.BestCm);
                _dirty = true;
            }
            _sendDirty = true;
            Plugin.Detail("[records] " + Table.Count + " fish with records on this world");
        }

        private static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "?";
            s = s.Replace('|', ' ').Replace(';', ' ').Trim();
            return s.Length > 24 ? s.Substring(0, 24) : s;
        }

        private static bool Put(Player p, string fish, float kg, float cm)
        {
            Dictionary<long, Entry> f;
            if (!Table.TryGetValue(fish, out f)) { f = new Dictionary<long, Entry>(); Table[fish] = f; }
            long id = p.GetPlayerID();
            Entry e;
            if (!f.TryGetValue(id, out e)) { e = new Entry { Id = id, Fish = fish }; f[id] = e; }
            e.Name = Clean(p.GetPlayerName());
            if (kg <= e.Kg) return false;
            e.Kg = kg; e.Cm = cm; e.Day = Today();
            return true;
        }

        // a fish landed (kept or let go)
        internal static void Submit(Player p, string fish, float kg, float cm)
        {
            if (p == null || p != Player.m_localPlayer || string.IsNullOrEmpty(fish) || kg <= 0f) return;
            Load(p);
            if (Put(p, fish, kg, cm)) { _dirty = true; _sendDirty = true; }
        }

        // the anglers of one fish, heaviest first
        internal static List<Entry> For(string fish)
        {
            List<Entry> list = new List<Entry>();
            Player p = Player.m_localPlayer;
            if (p == null) return list;
            Load(p);
            Dictionary<long, Entry> f;
            if (Table.TryGetValue(fish, out f)) list.AddRange(f.Values);
            list.Sort((a, b) => b.Kg.CompareTo(a.Kg));
            return list;
        }

        private static string Pack(int perFish)
        {
            StringBuilder sb = new StringBuilder();
            foreach (KeyValuePair<string, Dictionary<long, Entry>> kv in Table)
            {
                List<Entry> list = new List<Entry>(kv.Value.Values);
                list.Sort((a, b) => b.Kg.CompareTo(a.Kg));
                for (int i = 0; i < list.Count && i < perFish; i++)
                {
                    Entry e = list[i];
                    if (sb.Length > 0) sb.Append(';');
                    sb.Append(kv.Key).Append('|').Append(e.Id.ToString(CultureInfo.InvariantCulture)).Append('|').Append(e.Name).Append('|')
                      .Append(e.Kg.ToString("0.00", CultureInfo.InvariantCulture)).Append('|').Append(e.Cm.ToString("0.0", CultureInfo.InvariantCulture)).Append('|')
                      .Append(e.Day.ToString(CultureInfo.InvariantCulture));
                }
            }
            return sb.ToString();
        }

        private static bool Merge(string raw, bool fromOthers)
        {
            if (string.IsNullOrEmpty(raw)) return false;
            bool changed = false;
            long me = Player.m_localPlayer != null ? Player.m_localPlayer.GetPlayerID() : 0L;
            foreach (string part in raw.Split(';'))
            {
                string[] f = part.Split('|');
                if (f.Length < 6 || f[0].Length == 0) continue;
                long id, day; float kg, cm;
                if (!long.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out id) || id == 0L) continue;
                if (!float.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out kg) || kg <= 0f) continue;
                float.TryParse(f[4], NumberStyles.Float, CultureInfo.InvariantCulture, out cm);
                long.TryParse(f[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out day);
                if (fromOthers && id == me) continue;   // nobody else tells you your own catch
                Dictionary<long, Entry> fish;
                if (!Table.TryGetValue(f[0], out fish)) { fish = new Dictionary<long, Entry>(); Table[f[0]] = fish; }
                Entry e;
                if (!fish.TryGetValue(id, out e)) { fish[id] = new Entry { Id = id, Fish = f[0], Name = Clean(f[2]), Kg = kg, Cm = cm, Day = day }; changed = true; continue; }
                if (kg > e.Kg) { e.Kg = kg; e.Cm = cm; e.Day = day; e.Name = Clean(f[2]); changed = true; }
            }
            return changed;
        }

        // every frame from Plugin.Update
        internal static void Update()
        {
            Player p = Player.m_localPlayer;
            if (p == null) return;
            Load(p);
            float now = Time.time;
            if (now >= _nextRead)
            {
                _nextRead = now + ReadEvery;
                foreach (Player o in Player.GetAllPlayers())
                {
                    if (o == null || o == p) continue;
                    ZNetView nv = o.GetComponent<ZNetView>();
                    ZDO z = nv != null && nv.IsValid() ? nv.GetZDO() : null;
                    string raw = z != null ? z.GetString(ZKey, "") : "";
                    if (raw.Length == 0) continue;
                    long id = o.GetPlayerID();
                    string was;
                    if (_seen.TryGetValue(id, out was) && was == raw) continue;
                    _seen[id] = raw;
                    if (Merge(raw, true)) { _dirty = true; _sendDirty = true; Plugin.Detail("[records] new fish records from " + o.GetPlayerName()); }
                }
            }
            if (_dirty)
            {
                _dirty = false;
                p.m_customData[SaveKey + _world] = Pack(int.MaxValue);
            }
            if (_sendDirty && now >= _nextSend)
            {
                _nextSend = now + SendEvery;
                _sendDirty = false;
                ZNetView nv = p.GetComponent<ZNetView>();
                if (nv != null && nv.IsValid() && nv.IsOwner()) nv.GetZDO().Set(ZKey, Pack(SharePerFish));
            }
        }
    }
}
