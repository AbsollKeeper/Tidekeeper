using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Tidekeeper
{
    // Bite alerts (the plan's third step). No text on screen (the user, 2026-11-26: "this mod should avoid text
    // warnings on the HUD, let's go with things you feel"):
    // - a nibble you can hook: a small "plip" only the fisher hears (2D, so it carries even with the float 30 m out),
    // - a nibble with the wrong bait (the game lets the fish nibble but never be hooked): only a soft low tone;
    // - when the float lands near fish that take the bait on the hook (within the float's own range, the distance
    //   the game uses for fish to notice it): soft bubbles rise from the float, one per fish (up to three),
    //   heard from where the float is. Silence means nothing there wants it.
    [HarmonyPatch]
    internal static class Alerts
    {
        private static readonly FieldInfo FNview = AccessTools.Field(typeof(FishingFloat), "m_nview");
        private static readonly FieldInfo FRange = AccessTools.Field(typeof(FishingFloat), "m_range");
        private static readonly FieldInfo FBaits = AccessTools.Field(typeof(Fish), "m_baits");
        private static readonly System.Func<FishingFloat, string> GetBait = AccessTools.MethodDelegate<System.Func<FishingFloat, string>>(AccessTools.Method(typeof(FishingFloat), "GetBait"));

        private static AudioClip _bell, _dull, _bubble;
        private static AudioSource _src;
        private static Player _srcOwner;

        [HarmonyPatch(typeof(FishingFloat), "RPC_Nibble"), HarmonyPostfix]
        private static void Nibble(FishingFloat __instance, ZDOID fishID, bool correctBait)
        {
            if (!Plugin.Alerts.Value) return;
            ZNetView nv = Fight.G<ZNetView>(FNview, __instance);
            Player p = Player.m_localPlayer;
            if (nv == null || !nv.IsOwner() || p == null || Fight.GetOwner(__instance) != p) return;
            if (correctBait && ZNetScene.instance != null)   // the log: now you know what it likes
            {
                GameObject fo = ZNetScene.instance.FindInstance(fishID);
                Fish nf = fo != null ? fo.GetComponent<Fish>() : null;
                if (nf != null) Journal.BaitKnown(p, nf);
            }
            if (correctBait)
            {
                Play(p, Plip(), 0.45f);   // only the sound (test 9: no camera tug on a bite)
            }
            else
            {
                Play(p, Dull(), 0.42f);   // 30% softer (the user, test 8)
            }
        }

        // called once when the float lands (CastTweaks.EmptyLine)
        internal static void Landed(FishingFloat ff, Player p)
        {
            if (!Plugin.Alerts.Value || p == null || p != Player.m_localPlayer) return;
            string bait = GetBait(ff);
            string list = Baits.Carried(ff);   // with the automatic bait: everything you carry
            float range = Fight.G<float>(FRange, ff);
            int fish = 0, takers = 0;
            foreach (Fish f in Object.FindObjectsByType<Fish>(FindObjectsSortMode.None))
            {
                if (f == null) continue;
                float d = Vector3.Distance(f.transform.position, ff.transform.position);
                if (d <= Journal.SeenRange) Journal.Seen(p, f);   // the log: within 10 m of where the float landed
                if (d > range) continue;
                fish++;
                if (string.IsNullOrEmpty(list) ? Takes(f, bait) : Baits.Wants(f, list)) takers++;
            }
            if (takers > 0) ff.StartCoroutine(Bubbles(ff, Mathf.Min(takers, 3)));
            Plugin.Detail("[alert] float landed: " + fish + " fish within " + range.ToString("0") + " m, " + takers + " take " + (string.IsNullOrEmpty(list) ? bait : "your baits (" + list + ")"));
        }

        // bubbles from the float: little rising plops, in 3D at the float so you hear where it is
        private static System.Collections.IEnumerator Bubbles(FishingFloat ff, int n)
        {
            yield return new WaitForSeconds(0.6f);
            for (int i = 0; i < n && ff != null; i++)
            {
                AudioSource s = BubbleSource(ff);
                s.pitch = Random.Range(0.9f, 1.15f);
                s.PlayOneShot(Bubble(), 0.9f * Plugin.AlertVolume.Value);
                yield return new WaitForSeconds(Random.Range(0.35f, 0.6f));
            }
        }

        private static AudioSource BubbleSource(FishingFloat ff)
        {
            AudioSource s = ff.GetComponent<AudioSource>();
            if (s != null && s.clip == null && s.outputAudioMixerGroup != null) return s;
            GameObject go = new GameObject("Tidekeeper_Bubbles");
            go.transform.SetParent(ff.transform, false);
            s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = 8f;
            s.maxDistance = 60f;
            s.dopplerLevel = 0f;
            s.outputAudioMixerGroup = Sounds.Mixer(Player.m_localPlayer);
            return s;
        }

        // one bubble: a soft tone that glides up quickly
        private static AudioClip Bubble()
        {
            if (_bubble != null) return _bubble;
            const int rate = 44100;
            int len = (int)(rate * 0.12f);
            float[] d = new float[len];
            float phase = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / rate;
                float f = 380f + 900f * (t / 0.12f);
                phase += 2f * Mathf.PI * f / rate;
                float env = Mathf.Clamp01(t / 0.005f) * Mathf.Exp(-t / 0.04f);
                d[i] = Mathf.Sin(phase) * env * 0.6f;
            }
            _bubble = AudioClip.Create("Tidekeeper_Bubble", len, 1, rate, false);
            _bubble.SetData(d, 0);
            return _bubble;
        }

        private static bool Takes(Fish f, string bait)
        {
            System.Collections.IList list = FBaits != null ? FBaits.GetValue(f) as System.Collections.IList : null;
            if (list == null || string.IsNullOrEmpty(bait)) return false;
            foreach (object o in list)
            {
                Fish.BaitSetting b = o as Fish.BaitSetting;
                if (b != null && b.m_bait != null && b.m_bait.name == bait) return true;
            }
            return false;
        }

        private static void Play(Player p, AudioClip c, float vol)
        {
            if (_src == null || _srcOwner != p)
            {
                GameObject go = new GameObject("Tidekeeper_Alert");
                go.transform.SetParent(p.transform, false);
                _src = go.AddComponent<AudioSource>();
                _src.playOnAwake = false;
                _src.spatialBlend = 0f;
                _src.outputAudioMixerGroup = Sounds.Mixer(p);
                _srcOwner = p;
            }
            _src.PlayOneShot(c, vol * Plugin.AlertVolume.Value);
        }

        // test 8: the bell was "too much". Now a small "plip", the float ducking under: a short tone that drops
        private static AudioClip Plip()
        {
            if (_bell != null) return _bell;
            const int rate = 44100;
            int len = (int)(rate * 0.14f);
            float[] d = new float[len];
            float phase = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / rate;
                float f = 820f - 380f * Mathf.Clamp01(t / 0.08f);
                phase += 2f * Mathf.PI * f / rate;
                float env = Mathf.Clamp01(t / 0.003f) * Mathf.Exp(-t / 0.035f);
                d[i] = Mathf.Sin(phase) * env * 0.6f;
            }
            _bell = AudioClip.Create("Tidekeeper_Plip", len, 1, rate, false);
            _bell.SetData(d, 0);
            return _bell;
        }

        // the log: a first catch of a species or a new record. A bright rising chord (first: three notes, record: two)
        private static AudioClip _first, _record;
        internal static void Fanfare(bool first)
        {
            Player p = Player.m_localPlayer;
            if (p == null) return;
            if (first && _first == null) _first = Chord("Tidekeeper_First", new[] { 523f, 659f, 784f, 1047f });
            if (!first && _record == null) _record = Chord("Tidekeeper_Record", new[] { 587f, 880f });
            Play(p, first ? _first : _record, 0.8f);
        }

        private static AudioClip Chord(string name, float[] notes)
        {
            const int rate = 44100;
            const float step = 0.11f;
            int len = (int)(rate * (step * notes.Length + 0.7f));
            float[] d = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / rate, v = 0f;
                for (int k = 0; k < notes.Length; k++)
                {
                    float u = t - k * step;
                    if (u < 0f) continue;
                    float env = Mathf.Clamp01(u / 0.005f) * Mathf.Exp(-u / 0.35f);
                    v += (Mathf.Sin(2f * Mathf.PI * notes[k] * u) * 0.5f + Mathf.Sin(2f * Mathf.PI * notes[k] * 2f * u) * 0.12f) * env;
                }
                d[i] = Mathf.Clamp(v * 0.45f, -1f, 1f);
            }
            AudioClip c = AudioClip.Create(name, len, 1, rate, false);
            c.SetData(d, 0);
            return c;
        }

        // a soft, low "plop" for the wrong bait
        private static AudioClip Dull()
        {
            if (_dull == null) _dull = Tone("Tidekeeper_Dull", 0.25f, new[] { 392f, 196f }, new[] { 0.35f, 0.2f }, new[] { 0.07f, 0.1f });
            return _dull;
        }

        private static AudioClip Tone(string name, float seconds, float[] freq, float[] amp, float[] decay)
        {
            const int rate = 44100;
            int len = (int)(rate * seconds);
            float[] d = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / rate;
                float attack = Mathf.Clamp01(t / 0.004f);
                float s = 0f;
                for (int k = 0; k < freq.Length; k++) s += Mathf.Sin(2f * Mathf.PI * freq[k] * t) * amp[k] * Mathf.Exp(-t / decay[k]);
                d[i] = s * attack;
            }
            AudioClip c = AudioClip.Create(name, len, 1, rate, false);
            c.SetData(d, 0);
            return c;
        }
    }
}
