using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Tidekeeper
{
    // Sounds of the fight (asked by the user, 2026-11-26):
    // - the reel: Valheim has no reel sound, so a ratchet click is made here; it clicks while you reel in
    //   (faster when the fish is tired or swims at you), and whirs fast and high while a surge takes line;
    // - the fish thrashing: the fish's own jump splash (Fish.m_jumpEffects) when it surges or shakes its head;
    // All local, through the game's sound mixer (the game's volume slider applies).
    internal static class Sounds
    {
        private static readonly FieldInfo FJump = AccessTools.Field(typeof(Fish), "m_jumpEffects");
        private static readonly string[] SplashNames = { "fx_float_hitwater", "fx_footstep_swim", "sfx_footstep_swim", "fx_footstep_water" };

        private static AudioSource _src;
        private static Player _srcOwner;
        private static AudioClip _click;
        private static GameObject _splash;
        private static bool _looked;
        private static float _nextClick, _quietUntil;
        private static AudioSource _snapSrc;
        private static Player _snapOwner;
        private static FightState _was;

        internal static void Update()
        {
            Player p = Player.m_localPlayer;
            if (p == null || !Plugin.FightSounds.Value) return;
            FightState st = Fight.Shown;
            bool fighting = Fight.Active && !st.Hanging;
            if (fighting && st != _was) Thrash(st.Fish, 1f);   // just hooked: it splashes
            _was = fighting ? st : null;

            // the reel
            float rate = 0f, pitch = 1f, vol = 0.5f;
            if (fighting)
            {
                if (st.Reeling)
                {
                    if (st.Phase == 1) { rate = 5f; pitch = 0.75f; vol = 0.55f; }        // straining against a surge
                    else if (st.Phase == 2) { rate = 14f; pitch = 1.05f; }             // tired: it comes easily
                    else if (st.Phase == 4) { rate = 17f; pitch = 1.1f; }              // it swims at you
                    else if (st.Phase == 3) { rate = 7f; pitch = 0.9f; }
                    else rate = 10f;
                }
                else if (st.Phase == 1) { rate = 24f; pitch = 1.45f; vol = 0.35f; }    // line running out
            }
            else if (!Fight.Active && p.IsBlocking() && Reeling(p)) { rate = 9f; pitch = 1.1f; vol = 0.4f; }   // an empty line
            if (rate > 0f && Time.time >= _nextClick && Time.time >= _quietUntil)
            {
                _nextClick = Time.time + 1f / rate * Random.Range(0.85f, 1.15f);
                AudioSource s = Source(p);
                if (s != null)
                {
                    s.pitch = pitch * Random.Range(0.94f, 1.06f);
                    s.PlayOneShot(Click(), vol);
                }
            }
            // (the steady water churning was removed after the user's test, 2026-11-26: only the reel and the thrashing stay)
        }

        // the fish throws itself about: its own jump splash (strength 0..1 makes a smaller one sometimes skip it)
        internal static void Thrash(Fish fish, float strength)
        {
            if (fish == null || !Plugin.FightSounds.Value || Random.value > strength) return;
            EffectList fx = FJump != null ? FJump.GetValue(fish) as EffectList : null;
            Vector3 at = AtWater(fish.transform.position);
            if (fx != null && fx.HasEffects()) fx.Create(at, Quaternion.identity, null, 1f, -1, ZDOID.None);
            else Splash(at);
        }

        private static void Splash(Vector3 pos)
        {
            if (!_looked)
            {
                _looked = true;
                ZNetScene zs = ZNetScene.instance;
                for (int i = 0; zs != null && i < SplashNames.Length && _splash == null; i++) _splash = zs.GetPrefab(SplashNames[i]);
                Plugin.Detail("[sound] water splash: " + (_splash != null ? _splash.name : "none found"));
            }
            if (_splash == null) return;
            Object.Instantiate(_splash, AtWater(pos), Quaternion.identity);
        }

        private static Vector3 AtWater(Vector3 pos)
        {
            float w = CastTweaks.LiquidLevel(pos, 1f, LiquidType.Water);
            if (w > pos.y - 1.5f) pos.y = w;
            return pos;
        }

        private static bool Reeling(Player p)
        {
            ItemDrop.ItemData w = p.GetCurrentWeapon();
            return Baits.Rod(w) && Fight.FloatOut(p);
        }

        private static AudioSource Source(Player p)
        {
            if (_src != null && _srcOwner == p) return _src;
            GameObject go = new GameObject("Tidekeeper_Reel");
            go.transform.SetParent(p.transform, false);
            go.transform.localPosition = Vector3.up * 1.2f;
            _src = go.AddComponent<AudioSource>();
            _src.playOnAwake = false;
            _src.loop = false;
            _src.spatialBlend = 0f;
            _src.outputAudioMixerGroup = Mixer(p);
            _srcOwner = p;
            return _src;
        }

        // the game's sound effects group, taken from one of its own sounds
        internal static UnityEngine.Audio.AudioMixerGroup Mixer(Player p)
        {
            ZNetScene zs = ZNetScene.instance;
            GameObject g = zs != null ? zs.GetPrefab("sfx_fishingrod_swing") : null;
            AudioSource a = g != null ? g.GetComponentInChildren<AudioSource>(true) : null;
            if (a != null && a.outputAudioMixerGroup != null) return a.outputAudioMixerGroup;
            foreach (AudioSource s in p.GetComponentsInChildren<AudioSource>(true))
                if (s.outputAudioMixerGroup != null) return s.outputAudioMixerGroup;
            return null;
        }

        // a few fibres of the line snap (test 10, the user: "a line-snapping sound at 5 and at 7, and a bigger crack
        // when it breaks"): a couple of tiny ticks and a thin twang; at 7 more of them and louder
        // Test 10: not heard over the reel clicks (same source, and each click changed its pitch). Now its own
        // source, louder and longer (a snap and a twang, like a small version of the break), and the reel goes
        // quiet for 0.7 s around it.
        internal static void Fray(int step)
        {
            AudioSource s = Ready();
            if (s == null) return;
            _quietUntil = Time.time + 0.7f;
            s.PlayOneShot(step >= 2 ? FrayClip(ref _fray2, "Tidekeeper_Fray2", 3, 1f) : FrayClip(ref _fray1, "Tidekeeper_Fray1", 2, 0.8f), 1f);
        }

        // the line breaks: a hard whip-crack and a twang falling away
        internal static void Crack()
        {
            AudioSource s = Ready();
            if (s == null) return;
            _quietUntil = Time.time + 1f;
            s.PlayOneShot(CrackClip(), 1f);
        }

        private static AudioSource Ready()
        {
            Player p = Player.m_localPlayer;
            if (p == null || !Plugin.FightSounds.Value) return null;
            if (_snapSrc != null && _snapOwner == p) return _snapSrc;
            GameObject go = new GameObject("Tidekeeper_LineSnaps");
            go.transform.SetParent(p.transform, false);
            _snapSrc = go.AddComponent<AudioSource>();
            _snapSrc.playOnAwake = false;
            _snapSrc.spatialBlend = 0f;
            _snapSrc.pitch = 1f;
            _snapSrc.outputAudioMixerGroup = Mixer(p);
            _snapOwner = p;
            return _snapSrc;
        }

        private static AudioClip _fray1, _fray2, _crack;

        // ticks: sharp clicks a few ms apart; then a thin string twang
        private static AudioClip FrayClip(ref AudioClip c, string name, int ticks, float gain)
        {
            if (c != null) return c;
            const int rate = 44100;
            int len = (int)(rate * 0.32f);
            float[] d = new float[len];
            System.Random r = new System.Random(ticks * 13);
            float[] at = new float[ticks];
            for (int k = 0; k < ticks; k++) at[k] = 0.004f + k * (0.045f + 0.03f * (float)r.NextDouble());
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / rate, v = 0f;
                for (int k = 0; k < ticks; k++)
                {
                    float u = t - at[k];
                    if (u >= 0f) v += (float)(r.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-u / 0.004f);
                }
                float u2 = t - at[ticks - 1];
                if (u2 >= 0f) v += (Mathf.Sin(2f * Mathf.PI * 760f * u2) * 0.55f + Mathf.Sin(2f * Mathf.PI * 1520f * u2) * 0.2f) * Mathf.Exp(-u2 / 0.11f);
                d[i] = Mathf.Clamp(v * gain, -1f, 1f);
            }
            c = AudioClip.Create(name, len, 1, rate, false);
            c.SetData(d, 0);
            return c;
        }

        private static AudioClip CrackClip()
        {
            if (_crack != null) return _crack;
            const int rate = 44100;
            int len = (int)(rate * 0.6f);
            float[] d = new float[len];
            System.Random r = new System.Random(3);
            float phase = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / rate;
                float crack = (float)(r.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t / 0.006f);        // the snap
                float thump = Mathf.Sin(2f * Mathf.PI * 90f * t) * Mathf.Exp(-t / 0.05f) * 0.6f;    // the jolt in the rod
                float f = 900f * Mathf.Exp(-t * 4f) + 180f;                                         // twang falling away
                phase += 2f * Mathf.PI * f / rate;
                float twang = Mathf.Sin(phase) * Mathf.Exp(-t / 0.18f) * 0.35f;
                d[i] = Mathf.Clamp(crack + thump + twang, -1f, 1f) * 0.95f;
            }
            _crack = AudioClip.Create("Tidekeeper_Crack", len, 1, rate, false);
            _crack.SetData(d, 0);
            return _crack;
        }

        // one ratchet click: a short tick of noise plus a bright ring, gone in 30 ms
        private static AudioClip Click()
        {
            if (_click != null) return _click;
            const int rate = 44100;
            int len = (int)(rate * 0.03f);
            float[] d = new float[len];
            System.Random r = new System.Random(7);
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / rate;
                float noise = (float)(r.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t / 0.0025f);
                float ring = Mathf.Sin(2f * Mathf.PI * 3100f * t) * Mathf.Exp(-t / 0.006f) * 0.5f
                           + Mathf.Sin(2f * Mathf.PI * 1700f * t) * Mathf.Exp(-t / 0.009f) * 0.35f;
                d[i] = (noise * 0.6f + ring) * 0.7f;
            }
            _click = AudioClip.Create("Tidekeeper_Click", len, 1, rate, false);
            _click.SetData(d, 0);
            return _click;
        }
    }
}
