using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Tidekeeper
{
    // The line tension fight. Takes over the "hooked" part of the game's FishingFloat.FixedUpdate on the fisher's
    // game (the float's owner); casting, nibbling and hooking stay the game's own.
    //
    // Agreed with the user, 2026-11-26 (second test):
    // - no stamina at all, only the line tension;
    // - the tension bar fills and empties a little at a time, like a percentage (it adds up each step: reeling a
    //   surging fish fills it fast, reeling a calm fish fills it steadily, letting go empties it);
    // Seventh test, 2026-11-26 (the user's design): a hidden catch bar decides the fight, not metres of line.
    // Good reeling fills it (a normal fish in about 10-15 s), a surge you don't give line to... it takes some back.
    // The fish's distance follows the bar: far out it comes in fast, close in it comes slowly, so the fight lasts
    // the same whether it was hooked at 20 m or at 8 m. The fish moves quickly to keep up with the bar.
    // Sixth test, 2026-11-26: "monotonous, at some point it's only 'reel in'". Between surges the fish now makes
    // moves of its own, each with its own message, colour and shake: a head shake (the needle jumps: light taps),
    // a rush at you (the line goes slack: reel fast, you gain line quickly). A common fish keeps doing them after
    // its last surge, so the fight never settles into plain reeling. Stronger camera shakes for feedback.
    // Fourth test, 2026-11-26: far too hard (the bar sat high and the line hardly came in). The line now comes in
    // whenever it is taut (green or red; red only risks the snap), letting go empties the bar faster, the reel is
    // faster and the fish drifts away more slowly. Movement stops gently after the hook (it was a hard stop: the jolt).
    // Third test, 2026-11-26: the bar must matter and a fish must not come in in 3 s. So the line only comes in
    // while the tension is in the green part of the bar (taut, not red): you pulse the block button to keep it
    // there. Our own reel speed (the game's is far too fast for this), and a common fish surges up to 3 times.
    // - the fight line is where the fish really is: reeling drags the fish closer through the water, and the line
    //   can never run ahead of the fish, so the fish arrives at the rod by itself (no jump at the end);
    // - at the start a fish hooked at your feet is pushed out to a minimum fight distance (through deep enough water).
    //
    // The fish takes turns: calm, surge (the game's own "escape": ease off or the bar tops and the line snaps;
    // let go and it takes line), tired (a few seconds after each surge: reel in fast). Slack line for too long
    // and the hook falls out.
    //
    // At HangDistance the fish is lifted onto the rod tip: Use keeps it, Hide lets it go back to the water,
    // nothing for HangSeconds and it thrashes off the hook.
    internal class FightState : MonoBehaviour
    {
        public Fish Fish;
        public float Line;           // fight line, flat metres from the fisher
        public float Tension;        // 0..1, 1 = the top
        public float OverTime;       // seconds at the top
        public float SlackTime;      // seconds with a slack line
        public int Phase;            // 0 calm, 1 surge, 2 tired, 3 head shake, 4 rush at you
        public int Act;              // our own move (3 or 4) while ActUntil runs
        public float ActUntil, NextAct, NextJolt;
        public float TiredUntil;
        public bool WasSurging;
        public int Surges;
        public bool Common;          // takes the basic bait: one surge, short fight
        public int Quality;
        public float LenCm, Kg;        // rolled when it is lifted out (Journal.Measure)
        public bool FirstCatch, NewRecord;
        public float BannerAt = -10f;
        public int Tier, RodTier;      // the fish by its bait (meadows 1 ... deep north 7) and the most the rod holds
        public float RodStrength = 1f;
        public float Reel = 1f, Grip = 1f;   // rod parts (Parts): faster reeling, surges fray and take less
        public float SkillTimer;
        public float Started;
        public float NextLog;
        public bool Reeling;
        public bool LoggedFirstReel;
        public float NextShake;
        public bool WasSurgingShake;
        public float FirstReelAt = -10f;
        public float Progress;       // the hidden catch bar, 0..1 (below 0: it is winning, line runs out)
        public float StartLine;      // the distance at Progress 0
        public float SnagTime;
        public float SurgeEndedAt = -10f, SurgeStartedAt = -10f;
        public float Wear;            // the hidden line wear, 0..10: at 10 the line breaks
        public int WearStep;          // 0, 1 (wear 5), 2 (wear 7): a few fibres snap each time
        public Color LineColorA, LineColorB; public bool LineColorSaved, LineTinted, LineShaderSwapped, LineWidthSaved;
        public float LineWidth;
        public bool Freeing;          // pulling a snagged fish through what holds it (its body kinematic meanwhile)
        public float FreeUntil;
        public bool FreeWasKinematic;
        public float LastNow;       // seconds the fish hasn't come in although the line is taut (caught on a log, a rock)
        public Vector3 LastWater;    // the last place the fish swam, at least 3 m out: where a released fish goes
        public bool Hanging;
        public float HangStart;
        public Vector3 HangFrom;     // where the fish was when the lift began
        public Quaternion HangRot;
        public bool WasKinematic;
    }

    [HarmonyPatch]
    internal static class Fight
    {
        // ---- tuning (code constants, not config)
        private const float StartLineCommon = 6f, StartLine = 8f, StartLinePerLevel = 1.5f;
        internal const float HangDistance = 2f;
        internal const float HangSeconds = 15f, ThrashAfter = 8f;   // the log step: 15 s to read the card and choose (the user)
        private const float LiftSeconds = 0.7f;        // the fish rises from the water to the rod tip
        private const float BreakSeconds = 0.9f;       // at the top of the bar
        private const float SlackSeconds = 4f;         // below SlackTension while not reeling
        private const float SlackTension = 0.08f;
        private const float SurgeHold = 0.3f;
        private const float TiredFloor = 0.25f;       // reeling a tired fish brings the needle up to here fast
        private const float SurgeReaction = 0.5f;     // no wear in the first moment of a surge: time to feel it and let go         // the tension a surge keeps on the line while you let go
        private const float TiredSeconds = 3f;            // test 13: 2.5 s was not enough to win back what a surge took
        private const float ReelSpeed = 1.5f;         // m/s while the line is taut (+60% at full skill)
        private const float TiredReelBoost = 2f;
        internal const float GreenFrom = 0.15f, RedFrom = 0.75f;   // the line comes in only between these
        private const int CommonSurges = 3;
        private const float DriftCalm = 0.5f, DriftTired = 0.15f;   // m/s the fish swims away while you don't reel
        private const float ShakeEvery = 0.2f;
        private const float RushSpeed = 2.2f;          // m/s the fish swims at you in a rush
        private const float PayoutSpeed = 1.6f;        // m/s the fish takes when you let go during a surge
        private const float LineAhead = 1f;            // the line can't be shorter than the fish's distance minus this

        // tension per second (gain while reeling, a little while not; loss while letting go, a little while reeling)
        private const float GainCalmReel = 0.3f, GainSurgeReel = 0.9f, GainTiredReel = 0.12f;
        private const float LossCalmFree = 0.7f, LossSurgeFree = 0.3f, LossTiredFree = 0.8f;

        internal static FightState Shown;   // the local player's fight, for the bar and the keys
        private static float _noUseUntil, _noHideUntil;

        // ---- the game's members we use
        private static readonly FieldInfo FNview = AccessTools.Field(typeof(FishingFloat), "m_nview");
        private static readonly FieldInfo FBody = AccessTools.Field(typeof(FishingFloat), "m_body");
        private static readonly FieldInfo FMoveForce = AccessTools.Field(typeof(FishingFloat), "m_moveForce");
        private static readonly FieldInfo FMaxDistance = AccessTools.Field(typeof(FishingFloat), "m_maxDistance");
        private static readonly FieldInfo FSkillHookedMul = AccessTools.Field(typeof(FishingFloat), "m_fishingSkillImproveHookedMultiplier");
        private static readonly FieldInfo FMaxSlack = AccessTools.Field(typeof(FishingFloat), "m_maxLineSlack");
        internal static readonly FieldInfo FLineLength = AccessTools.Field(typeof(FishingFloat), "m_lineLength");
        private static readonly FieldInfo FRodLine = AccessTools.Field(typeof(FishingFloat), "m_rodLine");
        private static readonly FieldInfo FNibbleFx = AccessTools.Field(typeof(FishingFloat), "m_nibbleEffect");
        private static readonly FieldInfo FBreakFx = AccessTools.Field(typeof(FishingFloat), "m_lineBreakEffect");
        private static readonly FieldInfo FNextEscape = AccessTools.Field(typeof(Fish), "m_nextEscape");
        private static readonly FieldInfo FEscapeTime = AccessTools.Field(typeof(Fish), "m_escapeTime");
        private static readonly FieldInfo FFishTime = AccessTools.Field(typeof(Fish), "s_time");
        private static readonly FieldInfo FFishBody = AccessTools.Field(typeof(Fish), "m_body");
        private static readonly FieldInfo FFishNview = AccessTools.Field(typeof(Fish), "m_nview");

        internal static readonly Func<FishingFloat, Character> GetOwner = AccessTools.MethodDelegate<Func<FishingFloat, Character>>(AccessTools.Method(typeof(FishingFloat), "GetOwner"));
        internal static readonly Func<FishingFloat, Character, Transform> GetRodTop = AccessTools.MethodDelegate<Func<FishingFloat, Character, Transform>>(AccessTools.Method(typeof(FishingFloat), "GetRodTop"));
        internal static readonly Func<FishingFloat, Fish> GetCatch = AccessTools.MethodDelegate<Func<FishingFloat, Fish>>(AccessTools.Method(typeof(FishingFloat), "GetCatch"));
        private static readonly Action<FishingFloat, Fish> SetCatch = AccessTools.MethodDelegate<Action<FishingFloat, Fish>>(AccessTools.Method(typeof(FishingFloat), "SetCatch"));
        internal static readonly Action<FishingFloat, string, bool> Message = AccessTools.MethodDelegate<Action<FishingFloat, string, bool>>(AccessTools.Method(typeof(FishingFloat), "Message"));
        private static readonly Func<Fish, Character, string> Catch = AccessTools.MethodDelegate<Func<Fish, Character, string>>(AccessTools.Method(typeof(FishingFloat), "Catch"));
        private static readonly Func<Fish, bool> IsEscaping = AccessTools.MethodDelegate<Func<Fish, bool>>(AccessTools.Method(typeof(Fish), "IsEscaping"));
        private static readonly Func<Fish, Vector3, float> PointDepth = AccessTools.MethodDelegate<Func<Fish, Vector3, float>>(AccessTools.Method(typeof(Fish), "GetPointDepth"));
        private static readonly Action<Fish, FishingFloat> OnHooked = AccessTools.MethodDelegate<Action<Fish, FishingFloat>>(AccessTools.Method(typeof(Fish), "OnHooked"));

        internal static T G<T>(FieldInfo f, object o) { return (T)f.GetValue(o); }

        internal static bool Active { get { return Shown != null && Shown.Fish != null; } }
        internal static bool HangingNow { get { return Active && Shown.Hanging; } }

        // ------------------------------------------------------------ the hook into the game

        [HarmonyPatch(typeof(FishingFloat), "FixedUpdate"), HarmonyPrefix]
        private static bool Update(FishingFloat __instance)
        {
            ZNetView nv = G<ZNetView>(FNview, __instance);
            if (nv == null || !nv.IsValid() || !nv.IsOwner()) return true;
            Fish fish = GetCatch(__instance);
            FightState st = __instance.GetComponent<FightState>();
            if (fish == null || !Plugin.Fight.Value)
            {
                if (st != null) End(st, fish);
                return CastTweaks.EmptyLine(__instance);
            }
            Character owner = GetOwner(__instance);
            if (owner == null) return true;
            Transform rodTop = GetRodTop(__instance, owner);
            if (rodTop == null) return true;
            if (owner.InAttack() || owner.IsDrawingBow())
            {
                if (st != null) { Plugin.Detail("[fight] cancelled by an attack"); End(st, fish); }
                return true;   // the game cleans up
            }
            try
            {
                if (st == null || st.Fish != fish) st = Begin(__instance, fish, owner, rodTop);
                if (st.Hanging) Hang(__instance, nv, st, fish, owner, rodTop);
                else Step(__instance, nv, st, fish, owner, rodTop, Time.fixedDeltaTime);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[fight] error, the game's own fishing takes over: " + e);
                if (st != null) End(st, fish);
                return true;
            }
            return false;
        }

        // ------------------------------------------------------------ start and end

        private static float Flat(Character owner, Vector3 p)
        {
            Vector3 me = owner.transform.position;
            return new Vector2(p.x - me.x, p.z - me.z).magnitude;
        }

        private static FightState Begin(FishingFloat ff, Fish fish, Character owner, Transform rodTop)
        {
            FightState st = ff.GetComponent<FightState>() ?? ff.gameObject.AddComponent<FightState>();
            st.Fish = fish;
            ItemDrop d = fish.GetComponent<ItemDrop>();
            st.Quality = d != null ? Mathf.Max(1, d.m_itemData.m_quality) : 1;
            st.Common = TakesBasicBait(fish);
            ItemDrop.ItemData rodItem = owner is Humanoid ? ((Humanoid)owner).GetCurrentWeapon() : null;
            st.Tier = Rod.FishTier(fish);
            st.RodTier = Rod.Tier(rodItem);
            st.RodStrength = Rod.Strength(rodItem);
            st.Reel = Parts.ReelBonus(Parts.TierOn(rodItem, Parts.Slot.Reel));
            st.Grip = Parts.GripBonus(Parts.TierOn(rodItem, Parts.Slot.Grip));
            float dist = Flat(owner, fish.transform.position);
            float start = (st.Common ? StartLineCommon : StartLine) + (st.Quality - 1) * StartLinePerLevel;
            st.Line = st.StartLine = Mathf.Max(dist, start);
            st.Progress = 0f;
            st.Tension = 0.25f;
            st.OverTime = st.SlackTime = 0f;
            st.Phase = 0;
            st.Surges = 0;
            st.WasSurging = false;
            st.TiredUntil = 0f;
            st.Hanging = false;
            st.LoggedFirstReel = false;
            st.Act = 0; st.ActUntil = 0f; st.NextAct = Time.time + UnityEngine.Random.Range(2.5f, 4f);
            st.Started = Time.time;
            st.LastWater = fish.transform.position;
            Boats.FightStarts(fish, ff);
            Plugin.Detail("[fight] hooked " + fish.name + " level " + st.Quality + (st.Common ? " (common)" : "") + ", tier " + st.Tier + " on a rod for tier " + st.RodTier
                + " (line " + st.RodStrength + ", reel " + st.Reel + ", grip " + st.Grip + ")" + (st.Tier > st.RodTier ? ": too strong for this rod" : "") + " at " + dist.ToString("0.0")
                + " m, fight line starts at " + st.Line.ToString("0.0") + " m, skill " + owner.GetSkillFactor(Skills.SkillType.Fishing).ToString("0.00"));
            return st;
        }

        // the fight is over (caught, lost, snapped, let go): give the fish back its normal life
        private static void End(FightState st, Fish fish)
        {
            if (fish == null) fish = st.Fish;
            if (fish != null)
            {
                Rigidbody fb = G<Rigidbody>(FFishBody, fish);
                if (st.Hanging && fb != null) fb.isKinematic = st.WasKinematic;
                if (st.Freeing && fb != null) fb.isKinematic = st.FreeWasKinematic;
                Calm(fish);
            }
            if (Shown == st) Shown = null;
            UnityEngine.Object.Destroy(st);
        }

        // a fish that got away stops "escaping" (the game could leave it stuck fleeing and unhookable)
        private static void Calm(Fish fish)
        {
            if (fish == null) return;
            try
            {
                OnHooked(fish, null);
                FEscapeTime.SetValue(fish, 0f);
                FNextEscape.SetValue(fish, G<float>(FFishTime, null) + 5f);
                ZNetView nv = G<ZNetView>(FFishNview, fish);
                if (nv != null && nv.IsValid() && nv.IsOwner()) nv.GetZDO().Set(ZDOVars.s_escape, 0, false);
            }
            catch (Exception e) { Plugin.Log.LogWarning("[fight] could not calm the fish: " + e.Message); }
        }

        private static bool TakesBasicBait(Fish fish)
        {
            if (fish.m_baits == null) return false;
            foreach (Fish.BaitSetting b in fish.m_baits)
                if (b.m_bait != null && b.m_bait.name == "FishingBait") return true;
            return false;
        }

        // ------------------------------------------------------------ one physics step of the fight

        private static void Step(FishingFloat ff, ZNetView nv, FightState st, Fish fish, Character owner, Transform rodTop, float dt)
        {
            float skill = owner.GetSkillFactor(Skills.SkillType.Fishing);

            // phases: the game's own escape is the surge
            bool surging = IsEscaping(fish);
            if (surging && !st.WasSurging)
            {
                st.Surges++;
                EffectList fx = G<EffectList>(FNibbleFx, ff);
                if (fx != null) fx.Create(ff.transform.position, Quaternion.identity, ff.transform, 1f, -1, ZDOID.None);
                st.SurgeStartedAt = Time.time;
                Plugin.Detail("[fight] surge " + st.Surges + " (tension " + Pct(st.Tension) + ", line " + st.Line.ToString("0.0") + " m)");
            }
            if (!surging && st.WasSurging)
            {
                st.TiredUntil = Time.time + TiredSeconds;
                if (st.Common && st.Surges >= CommonSurges) FNextEscape.SetValue(fish, float.MaxValue);   // a common fish tires out
                Plugin.Detail("[fight] tired for " + TiredSeconds + " s");
            }
            st.WasSurging = surging;
            st.Phase = surging ? 1 : (Time.time < st.TiredUntil ? 2 : 0);
            if (surging && !st.WasSurgingShake) { Shake(owner, 1.2f); Sounds.Thrash(fish, 1f); }   // the fish yanks the line
            st.WasSurgingShake = surging;

            // our own moves, only when calm: a surge (the game's escape, while a common fish has some left),
            // a head shake or a rush at you; then a calm gap
            if (surging) st.ActUntil = 0f;
            if (st.Phase == 0 && Time.time >= st.NextAct)
            {
                float r = UnityEngine.Random.value;
                bool canSurge = !st.Common || st.Surges < CommonSurges;
                float len;
                if (canSurge && r < 0.3f)
                {
                    FNextEscape.SetValue(fish, G<float>(FFishTime, null));   // the game starts a surge on its next step
                    len = 3f;
                    Plugin.Detail("[fight] move: surge");
                }
                else
                {
                    st.Act = r < 0.65f ? 3 : 4;
                    len = st.Act == 3 ? UnityEngine.Random.Range(1.2f, 2.2f) : UnityEngine.Random.Range(1.5f, 2.5f);
                    st.ActUntil = Time.time + len;
                    st.NextJolt = Time.time;
                    Shake(owner, st.Act == 3 ? 0.8f : 0.5f);
                    Sounds.Thrash(fish, 1f);
                    EffectList fx = G<EffectList>(FNibbleFx, ff);
                    if (fx != null) fx.Create(ff.transform.position, Quaternion.identity, ff.transform, 1f, -1, ZDOID.None);
                    Plugin.Detail("[fight] move: " + (st.Act == 3 ? "head shake" : "rush at you") + " for " + len.ToString("0.0") + " s (tension " + Pct(st.Tension) + ")");
                }
                st.NextAct = Time.time + len + UnityEngine.Random.Range(1.5f, 3.5f);
            }
            if (!surging && Time.time < st.ActUntil) st.Phase = st.Act;

            bool reeling = owner.IsBlocking();
            if (reeling != st.Reeling)
            {
                Plugin.Detail("[fight] " + (reeling ? "reeling" : "let go") + " (" + PhaseName(st.Phase) + ", tension " + Pct(st.Tension) + ")");
                if (reeling && !st.LoggedFirstReel)
                {
                    st.LoggedFirstReel = true;
                    st.FirstReelAt = Time.time;
                    Plugin.Detail("[fight] first reel: player speed " + owner.GetVelocity().magnitude.ToString("0.0") + " m/s, on ground " + owner.IsOnGround()
                        + ", in attack " + owner.InAttack() + ", swimming " + owner.IsSwimming());
                }
            }
            st.Reeling = reeling;

            // tension: adds up a little each step (a percentage that fills and empties)
            float strength = (1f + 0.25f * (st.Quality - 1)) * (st.Common ? 0.8f : 1f) * Mathf.Lerp(1f, 0.7f, skill);
            float rate;
            if (st.Phase == 3)        // head shake: a steady pull plus jolts that kick the needle up
            {
                rate = reeling ? 0.1f * strength : -0.4f;
                if (Time.time >= st.NextJolt)
                {
                    st.NextJolt = Time.time + UnityEngine.Random.Range(0.18f, 0.3f);
                    st.Tension += UnityEngine.Random.Range(0.06f, 0.16f) * (reeling ? 1.6f : 0.6f) * strength;
                    Shake(owner, 0.45f);
                    Sounds.Thrash(fish, 0.4f);
                }
            }
            else if (st.Phase == 4)   // rush at you: the line goes slack fast unless you reel
                rate = reeling ? 0.35f * strength : -0.9f;
            // test 13: after a surge the needle sits near 0 and the slow tired gain wasted half the tired window
            // below the green; while tired and reeling it now climbs fast to the green, then slowly as before
            else if (reeling && st.Phase == 2 && st.Tension < TiredFloor) rate = 0.6f;
            else if (reeling) rate = (st.Phase == 1 ? GainSurgeReel : (st.Phase == 2 ? GainTiredReel : GainCalmReel)) * strength;
            else rate = -(st.Phase == 1 ? LossSurgeFree / strength : (st.Phase == 2 ? LossTiredFree : LossCalmFree)) * (1f + 0.3f * skill);
            st.Tension = Mathf.Clamp01(st.Tension + rate * dt);
            // Test 13 (the user lost a fish waiting out a surge: "what was I supposed to do? if I reeled, the line
            // snapped"): a surging fish pulls the line itself, so letting go never leaves it slack. The needle settles
            // in the green while you wait, and the slack count only starts again 1.5 s after the surge ends.
            if (st.Phase == 1 && !reeling && st.Tension < SurgeHold) st.Tension = Mathf.MoveTowards(st.Tension, SurgeHold, 0.4f * dt);
            if (st.Phase == 1) st.SurgeEndedAt = Time.time;
            if (st.Tension >= 1f) st.OverTime += dt; else st.OverTime = Mathf.Max(0f, st.OverTime - dt * 2f);
            bool slackCounts = st.Phase != 1 && Time.time - st.SurgeEndedAt > 1.5f;
            if (slackCounts && (!reeling || st.Phase == 4) && st.Tension < SlackTension) st.SlackTime += dt * (st.Phase == 4 ? 1.5f : 1f); else st.SlackTime = 0f;

            // the fight line: reeling shortens it (not during a surge), letting go gives the fish what it takes
            float now = Flat(owner, fish.transform.position);
            bool taut = st.Tension >= GreenFrom;
            // the hidden catch bar: seconds of good reeling it takes (a common fish ~7 s of reeling = a 10-15 s fight)
            float need = (st.Common ? CatchSecondsCommon : CatchSeconds) * (1f + 0.25f * (st.Quality - 1)) * Parts.FishNeed(st.Tier);   // higher tiers fight longer (the Reel answers)
            // a fish above the rod's tier (the user: a "virtual" impossible, not a forced loss): the rod is simply too
            // weak. Each tier over it drags in 60% slower and the fish takes 60% more line in a surge, so even a perfect
            // fight loses ground every cycle until the line runs out. One tier over is very hard, two is hopeless.
            float over = 1f + OverPerTier * Mathf.Max(0, st.Tier - st.RodTier);
            float fill = (1f + 0.3f * skill) * st.Reel / need / over;
            if (reeling && taut && st.Phase != 1)
                st.Progress += fill * (st.Phase == 2 ? 1.8f : (st.Phase == 4 ? 1.6f : (st.Phase == 3 ? 0.5f : 1f))) * dt;
            if (!reeling)
            {
                // not reeling: it wins some back (a lot in a surge, a little when calm, hardly when tired); a rush brings it in anyway
                if (st.Phase == 4) st.Progress += fill * 0.4f * dt;
                else st.Progress -= (st.Phase == 1 ? 0.07f * Parts.FishSurge(st.Tier) * st.Grip : (st.Phase == 2 ? 0.005f : 0.02f)) * strength * over * dt;
            }
            st.Progress = Mathf.Clamp(st.Progress, -0.6f, 1f);
            st.Line = LineFor(st);
            float target = st.Line;   // where the catch bar wants the fish
            float pull = Mathf.Clamp((now - st.Line) * 3f, 1.5f, 12f);   // the fish keeps up with the bar, fast when far behind

            // reeling at the wrong moment (a surge, or the bar in the red) shakes the camera, as when taming (Beastkeeper Tug)
            if (reeling && (st.Phase == 1 || st.Tension >= RedFrom) && Time.time > st.NextShake)
            {
                st.NextShake = Time.time + ShakeEvery;
                float hard = Mathf.InverseLerp(RedFrom, 1f, st.Tension);
                Shake(owner, 0.5f + 0.7f * hard + (st.Phase == 1 ? 0.3f : 0f));   // test 9: softer near 100%
            }
            st.Line = Mathf.Max(st.Line, now - LineAhead);   // never ahead of the fish: it has to come through the water

            // snagged: reeling with a taut line but the fish stays put (a log, a rock). Then the line tugs it free (see Move)
            // Test 8 (2026-11-26): the old check compared with the line, but the line is held back to the fish (LineAhead),
            // so a fish caught behind a wooden build never counted as snagged. Now it compares with where the catch bar
            // wants the fish. Once snagged, the fish is pulled straight through what holds it until its way is clear.
            bool stuck = reeling && taut && st.Phase != 1 && st.Phase != 4 && now > target + 1.5f && now > st.LastNow - 0.3f * dt;   // behind and not coming
            st.LastNow = now;
            st.SnagTime = stuck ? st.SnagTime + dt : Mathf.Max(0f, st.SnagTime - dt * 2f);
            if (!st.Freeing && st.SnagTime > 1.2f) StartFreeing(st, fish, now, target);
            if (st.Freeing)
            {
                st.Tension = Mathf.Min(st.Tension, 0.6f);   // the line holds while it is tugged free
                st.OverTime = 0f;
                if (now <= target + 0.3f || (Time.time > st.FreeUntil - 2.5f && WayClear(fish, owner)) || Time.time > st.FreeUntil) StopFreeing(st, fish, now);
            }

            if (reeling)
            {
                st.SkillTimer += dt * G<float>(FSkillHookedMul, ff);
                if (st.SkillTimer > 1f) { st.SkillTimer = 0f; owner.RaiseSkill(Skills.SkillType.Fishing, 1f); }
            }

            if (owner == Player.m_localPlayer) Shown = st;
            if (Plugin.DetailedLog.Value && Time.time > st.NextLog)
            {
                st.NextLog = Time.time + 1f;
                Plugin.Log.LogInfo("[fight] " + PhaseName(st.Phase) + " reeling=" + reeling + " catch " + Pct(st.Progress) + " tension " + Pct(st.Tension)
                    + " line " + st.Line.ToString("0.0") + " m, fish " + now.ToString("0.0") + " m, top " + st.OverTime.ToString("0.0")
                    + " s, slack " + st.SlackTime.ToString("0.0") + " s, wear " + st.Wear.ToString("0.0") + "/10");
            }

            // the line wears out (test 9, the user's idea): every mistake (reeling in a surge, reeling in the red)
            // frays it a little, on a hidden 0..10 count that never goes back down. The line on the rod turns yellow,
            // then red, with a creak at each step; at 10 it breaks. How fast depends on the fish against the line.
            // Test 10: the old rule (a second at 100% snaps it) broke the line 2 s after the hook, before the wear
            // could show; it is gone. At 100% the line wears fastest instead. No wear in the first 1.5 s: you hook
            // with the block key, so you are "reeling" when the fight starts.
            float wear = 0f;
            if (Time.time - st.Started < WearGrace) wear = 0f;
            else if (reeling && st.Tension >= 1f) wear = WearTop;
            else if (reeling && st.Phase == 1 && Time.time - st.SurgeStartedAt > SurgeReaction) wear = WearSurge * Parts.FishSurge(st.Tier) * st.Grip;   // test 13: each surge cost ~1 wear just in reaction time
            else if (reeling && st.Tension >= RedFrom) wear = WearRedMin + (WearRedMax - WearRedMin) * Mathf.InverseLerp(RedFrom, 1f, st.Tension);
            if (wear > 0f)
            {
                st.Wear += wear * Difficulty(st, owner, skill) * dt;
                int step = st.Wear >= 7f ? 2 : (st.Wear >= 5f ? 1 : 0);   // test 10: fibres snap at 5 and at 7
                if (step > st.WearStep) { st.WearStep = step; Sounds.Fray(step); Plugin.Detail("[fight] the line is " + (step == 1 ? "fraying" : "about to go") + " (wear " + st.Wear.ToString("0.0") + "/10)"); }
            }
            LineColor(ff, st);
            if (st.Wear >= 10f) { Snap(ff, nv, st, fish, "worn through"); return; }

            // the end of the fight
            if (st.Line > G<float>(FMaxDistance, ff)) { Snap(ff, nv, st, fish, "no line left"); return; }
            if (st.SlackTime > SlackSeconds) { Lose(ff, st, fish, "slack line"); return; }
            if (st.Progress >= 1f && now <= HangDistance + 1.5f) { StartHang(st, fish, owner); return; }

            Move(ff, st, fish, owner, rodTop, pull);
        }

        internal static void Shake(Character owner, float strength)
        {
            if (owner != Player.m_localPlayer || GameCamera.instance == null) return;
            strength *= ShakeBoost;   // as strong as Beastkeeper's lasso tug (1.2 to 3)
            GameCamera.instance.AddShake(owner.transform.position, 10f, strength, false);
            Tremble.Kick(strength);
            ShakeUntil = Time.time + 0.25f;
        }
        internal static float ShakeUntil;
        private const float ShakeBoost = 1.6f;   // the bar jitters too (FightHud)

        private const float CatchSeconds = 10f, CatchSecondsCommon = 7f;

        // the distance for the catch bar: far out a little progress is many metres, close in it is few
        private static float LineFor(FightState st)
        {
            float p = st.Progress;
            if (p < 0f) return st.StartLine - p * 12f;   // losing: it swims out, up to 7 m past the start
            float k = 1f - p;
            return HangDistance + (st.StartLine - HangDistance) * k * k;
        }

        private static string PhaseName(int p) { return p == 1 ? "SURGE" : (p == 2 ? "tired" : (p == 3 ? "HEAD SHAKE" : (p == 4 ? "RUSH" : "calm"))); }
        private static string Pct(float t) { return Mathf.RoundToInt(t * 100f) + "%"; }

        // ------------------------------------------------------------ moving the fish and the float

        private static void Move(FishingFloat ff, FightState st, Fish fish, Character owner, Transform rodTop, float reel)
        {
            Vector3 me = owner.transform.position;
            Vector3 fp = fish.transform.position;
            Vector3 flat = new Vector3(fp.x - me.x, 0f, fp.z - me.z);
            float now = flat.magnitude;
            if (now >= 3f && PointDepth(fish, fp) > 0.2f) st.LastWater = fp;
            Rigidbody fb = G<Rigidbody>(FFishBody, fish);
            if (fb != null && now > 0.01f)
            {
                Vector3 dir = flat / now;
                if (now < st.Line - 0.7f)
                {
                    // closer than the fight line (hooked at your feet, or swam in): push it out through water deep enough
                    float minDepth = Mathf.Max(0.3f, fish.m_minDepth * 0.8f);
                    for (float r = st.Line; r > now + 0.4f; r -= 0.5f)
                    {
                        Vector3 p = new Vector3(me.x + dir.x * r, fp.y, me.z + dir.z * r);
                        if (PointDepth(fish, p) < minDepth) continue;
                        Utils.Pull(fb, p, 0.5f, 3f, 0.6f, 1f, true, false, 1f);
                        break;
                    }
                }
                if (st.Freeing)
                {
                    // caught on something: slide it straight in through the obstacle (kinematic, so nothing stops it),
                    // keeping it at the water surface
                    Vector3 next = fp - dir * Mathf.Max(reel, 2.5f) * Time.fixedDeltaTime;
                    float w = CastTweaks.LiquidLevel(next, 1f, LiquidType.Water);
                    next.y = Mathf.MoveTowards(fp.y, Mathf.Min(fp.y, w - 0.3f), 1.5f * Time.fixedDeltaTime);
                    fb.MovePosition(next);
                }
                else if (now > st.Line + 0.2f)
                {
                    // farther than the line: the line drags it in through the water, at about the reel speed
                    Vector3 p = new Vector3(me.x + dir.x * st.Line, fp.y, me.z + dir.z * st.Line);
                    Utils.Pull(fb, p, 0.2f, reel * 1.4f + 1f, 0.6f, 1f, true, false, 1f);
                }
            }

            // the float rides on the fish's mouth; the rope from the rod is as long as the real distance
            Rigidbody body = G<Rigidbody>(FBody, ff);
            Utils.Pull(body, fish.transform.position, 0.2f, G<float>(FMoveForce, ff), 1f, 0.3f, false, false, 1f);
            float d = Vector3.Distance(rodTop.position, ff.transform.position);
            FLineLength.SetValue(ff, Mathf.Max(d, 0.5f));

            float slack = st.Reeling ? 0f : 1f - Mathf.Clamp01(st.Tension * 1.6f);
            LineConnect rl = G<LineConnect>(FRodLine, ff);
            if (rl != null) rl.SetSlack(slack * G<float>(FMaxSlack, ff));
        }

        // ------------------------------------------------------------ the fish hanging from the rod

        // ---- line wear and difficulty
        private const float OverPerTier = 0.6f;               // a fish above the rod: slower in, more line out
        private const float WearSurge = 3.3f;                  // per second reeling through a surge (test 11: +50%, a 3 s surge = 9.9)
        private const float WearRedMin = 1.2f, WearRedMax = 4.5f;  // per second reeling in the red, from its start to 100%
        private const float WearTop = 6.5f;                    // per second reeling with the bar at 100%
        private const float WearGrace = 1.5f;

        // how hard the fish is on the line: its kind and size against the line's strength and your skill.
        // Rod upgrades (the line slot) will raise LineStrength; for now every rod is the game's rod (1).
        internal static float Difficulty(FightState st, Character owner, float skill)
        {
            // rod step: the fish's tier counts too (meadows 0.75 ... deep north 1.65; it was 0.75 or 1)
            float fish = 0.75f * (1f + 0.2f * (Mathf.Max(1, st.Tier) - 1)) * (1f + 0.3f * (st.Quality - 1));
            float line = st.RodStrength * (1f + 0.5f * skill);
            return fish / line;
        }

        internal static float LineStrength(Character owner) { Humanoid h = owner as Humanoid; return Rod.Strength(h != null ? h.GetCurrentWeapon() : null); }

        private static readonly FieldInfo FLineRenderer = AccessTools.Field(typeof(LineConnect), "m_lineRenderer");
        private static readonly Color Yellow = new Color(1f, 0.85f, 0.2f), Red = new Color(0.95f, 0.15f, 0.1f);

        private static void LineColor(FishingFloat ff, FightState st)
        {
            LineConnect lc = G<LineConnect>(FRodLine, ff);
            LineRenderer lr = lc != null ? G<LineRenderer>(FLineRenderer, lc) : null;
            if (lr == null) return;
            if (!st.LineColorSaved)
            {
                st.LineColorSaved = true; st.LineColorA = lr.startColor; st.LineColorB = lr.endColor;
                Material sm = lr.sharedMaterial;
                Plugin.Detail("[line] rod line " + lr.name + ": shader " + (sm != null && sm.shader != null ? sm.shader.name : "none")
                    + ", colours " + lr.startColor + " -> " + lr.endColor + ", tint props:" + Props(sm));
            }
            // Test 10: "if the colour changed, it wasn't noticeable" (Standard shader, a thin line). Now: it turns
            // yellow by wear 3 and red by 7, glows (so it shows against the water and at night), gets thicker, and
            // from wear 7 the red throbs.
            float t = st.Wear / 10f;
            Color a = t < 0.3f ? Color.Lerp(st.LineColorA, Yellow, t / 0.3f) : Color.Lerp(Yellow, Red, Mathf.Clamp01((t - 0.3f) / 0.4f));
            Color b = a;
            float glow = Mathf.Clamp01(t / 0.3f) * (t >= 0.7f ? 0.9f + 0.6f * Mathf.Abs(Mathf.Sin(Time.time * 7f)) : 0.9f);
            if (t <= 0f) { a = st.LineColorA; b = st.LineColorB; glow = 0f; }
            if (!st.LineWidthSaved) { st.LineWidthSaved = true; st.LineWidth = lr.widthMultiplier; }
            lr.widthMultiplier = st.LineWidth * (1f + 1.2f * Mathf.Clamp01(t / 0.7f));
            lr.startColor = a; lr.endColor = b;   // works when the shader uses the line's own colours
            if (t <= 0f && !st.LineTinted) return;
            Material m = lr.material;              // and the material tint, whichever the shader has
            if (m == null) return;
            st.LineTinted = true;
            bool any = false;
            foreach (string n in TintProps) if (m.HasProperty(n)) { m.SetColor(n, a); any = true; }
            if (m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                m.SetColor("_EmissionColor", a * glow);
            }
            if (!any && !st.LineShaderSwapped)
            {
                // no tint at all: draw it with a plain shader that takes the line's colours
                Shader plain = Shader.Find("Sprites/Default");
                if (plain != null) { m.shader = plain; st.LineShaderSwapped = true; Plugin.Detail("[line] no tint on the rod line's shader: drawn with Sprites/Default"); }
            }
        }

        private static readonly string[] TintProps = { "_Color", "_TintColor", "_BaseColor", "_MainColor" };
        private static string Props(Material m)
        {
            if (m == null) return " none";
            string s = "";
            foreach (string n in TintProps) if (m.HasProperty(n)) s += " " + n + "=" + m.GetColor(n);
            return s.Length > 0 ? s : " none";
        }

        private static readonly int SolidMask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain", "vehicle");

        private static void StartFreeing(FightState st, Fish fish, float now, float target)
        {
            Rigidbody fb = G<Rigidbody>(FFishBody, fish);
            st.Freeing = true;
            st.FreeUntil = Time.time + 4f;
            if (fb != null) { st.FreeWasKinematic = fb.isKinematic; fb.linearVelocity = Vector3.zero; fb.isKinematic = true; }
            Plugin.Detail("[fight] snagged at " + now.ToString("0.0") + " m (the bar wants it at " + target.ToString("0.0") + " m): pulling it through");
        }

        private static void StopFreeing(FightState st, Fish fish, float now)
        {
            if (!st.Freeing) return;
            st.Freeing = false;
            st.SnagTime = 0f;
            Rigidbody fb = fish != null ? G<Rigidbody>(FFishBody, fish) : null;
            if (fb != null) fb.isKinematic = st.FreeWasKinematic;
            Plugin.Detail("[fight] free again at " + now.ToString("0.0") + " m");
        }

        // nothing solid between the fish and the next 2 m toward you
        private static bool WayClear(Fish fish, Character owner)
        {
            Vector3 fp = fish.transform.position;
            Vector3 to = owner.transform.position - fp; to.y = 0f;
            if (to.sqrMagnitude < 0.01f) return true;
            to.Normalize();
            foreach (Collider c in Physics.OverlapSphere(fp, 0.35f, SolidMask)) if (!c.isTrigger && !c.transform.IsChildOf(fish.transform) && !Boats.Is(c)) return false;
            foreach (RaycastHit hit in Physics.SphereCastAll(fp, 0.25f, to, 2f, SolidMask, QueryTriggerInteraction.Ignore))
                if (!hit.collider.transform.IsChildOf(fish.transform) && !Boats.Is(hit.collider)) return false;
            return true;
        }

        private static void StartHang(FightState st, Fish fish, Character owner)
        {
            StopFreeing(st, fish, Flat(owner, fish.transform.position));
            st.Hanging = true;
            st.HangStart = Time.time;
            st.HangFrom = fish.transform.position;
            st.HangRot = fish.transform.rotation;
            st.Tension = 0.5f;
            st.OverTime = st.SlackTime = 0f;
            Rigidbody fb = G<Rigidbody>(FFishBody, fish);
            if (fb != null) { st.WasKinematic = fb.isKinematic; fb.linearVelocity = Vector3.zero; fb.isKinematic = true; }
            if (owner == Player.m_localPlayer) { Shown = st; Journal.Measure(Player.m_localPlayer, st); }
            Plugin.Detail("[hang] " + fish.name + " is lifted from " + Flat(owner, st.HangFrom).ToString("0.0") + " m after "
                + (Time.time - st.Started).ToString("0.0") + " s, " + st.Surges + " surge(s); release spot " + st.LastWater.ToString("F1"));
        }

        private static void Hang(FishingFloat ff, ZNetView nv, FightState st, Fish fish, Character owner, Transform rodTop)
        {
            float t = Time.time - st.HangStart;
            if (t > HangSeconds) { LetGo(ff, nv, st, fish, owner, false); return; }
            if (owner == Player.m_localPlayer) Shown = st;

            // head up on the hook, a gentle sway; after ThrashAfter it wriggles a bit more each second
            float thrash = Mathf.Clamp01((t - ThrashAfter) / (HangSeconds - ThrashAfter));
            Vector3 side = owner.transform.right;
            float swing = Mathf.Sin(t * (1.6f + 2.4f * thrash)) * (0.05f + 0.1f * thrash);
            Vector3 hangAt = rodTop.position + Vector3.down * 0.7f + side * swing;
            Quaternion hangRot = Quaternion.LookRotation(Vector3.up, -owner.transform.forward)
                * Quaternion.AngleAxis(Mathf.Sin(t * (4f + 6f * thrash)) * (6f + 18f * thrash), Vector3.forward);

            // the lift: from where it was in the water up to the rod tip, smoothly
            float lift = Mathf.Clamp01(t / LiftSeconds);
            float e = lift * lift * (3f - 2f * lift);
            Vector3 pos = Vector3.Lerp(st.HangFrom, hangAt, e) + Vector3.up * Mathf.Sin(e * Mathf.PI) * 0.4f;
            Quaternion rot = Quaternion.Slerp(st.HangRot, hangRot, e);
            rot = Quaternion.Slerp(fish.transform.rotation, rot, 0.35f);   // no snapping from one step to the next

            Rigidbody fb = G<Rigidbody>(FFishBody, fish);
            if (fb != null) { fb.MovePosition(pos); fb.MoveRotation(rot); }
            else { fish.transform.position = pos; fish.transform.rotation = rot; }

            // the float sits by the fish's mouth
            FLineLength.SetValue(ff, Mathf.Max(0.5f, Vector3.Distance(rodTop.position, pos)));
            ff.transform.position = pos + rot * Vector3.forward * 0.25f;
            Rigidbody body = G<Rigidbody>(FBody, ff);
            if (body != null) body.linearVelocity = Vector3.zero;
            LineConnect rl = G<LineConnect>(FRodLine, ff);
            if (rl != null) rl.SetSlack(0f);
        }

        [HarmonyPatch(typeof(Fish), "CustomFixedUpdate"), HarmonyPrefix]
        private static bool HangingFishHoldsStill(Fish __instance)
        {
            if (Shown == null || !Shown.Hanging) return true;
            return Shown.Fish != __instance;
        }

        // Use / Hide while your fish hangs (after the lift)
        internal static void Keys()
        {
            if (!HangingNow || Time.time - Shown.HangStart < LiftSeconds) return;
            bool use = ZInput.GetButtonDown("Use") || ZInput.GetButtonDown("JoyUse");
            bool hide = ZInput.GetButtonDown("Hide") || ZInput.GetButtonDown("JoyHide");
            if (!use && !hide) return;
            FightState st = Shown;
            FishingFloat ff = st.GetComponent<FishingFloat>();
            ZNetView nv = ff != null ? G<ZNetView>(FNview, ff) : null;
            Character owner = ff != null ? GetOwner(ff) : null;
            if (ff == null || nv == null || owner == null) return;
            if (use) { _noUseUntil = Time.time + 0.3f; Keep(ff, nv, st, st.Fish, owner); }
            else { _noHideUntil = Time.time + 0.3f; LetGo(ff, nv, st, st.Fish, owner, true); }
        }

        [HarmonyPatch(typeof(Player), "Interact"), HarmonyPrefix]
        private static bool NoInteractWhileHanging(Player __instance)
        {
            return !(__instance == Player.m_localPlayer && (HangingNow || Time.time < _noUseUntil));
        }

        [HarmonyPatch(typeof(Humanoid), "HideHandItems"), HarmonyPrefix]
        private static bool NoHideWhileHanging(Humanoid __instance, ref bool __result)
        {
            if (__instance != Player.m_localPlayer || !(HangingNow || Time.time < _noHideUntil)) return true;
            __result = false;
            return false;
        }

        // ------------------------------------------------------------ while hooked: stand your ground

        [HarmonyPatch(typeof(Player), "SetControls"), HarmonyPrefix]
        private static void StandStill(Player __instance, ref Vector3 movedir, ref bool attack, ref bool attackHold, ref bool jump, ref bool run, ref bool autoRun, ref bool dodge)
        {
            if (__instance != Player.m_localPlayer || !Active) return;
            movedir *= Mathf.Clamp01(1f - (Time.time - Shown.Started) / 0.5f);   // a gentle stop, not a hard one
            jump = run = autoRun = dodge = false;
            if (Shown.Hanging) attack = attackHold = false;
        }

        // ------------------------------------------------------------ no forced jump while fishing
        // Seventh test, 2026-11-26 (the user's design): a hidden catch bar decides the fight, not metres of line.
    // Good reeling fills it (a normal fish in about 10-15 s), a surge you don't give line to... it takes some back.
    // The fish's distance follows the bar: far out it comes in fast, close in it comes slowly, so the fight lasts
    // the same whether it was hooked at 20 m or at 8 m. The fish moves quickly to keep up with the bar.
    // Sixth test, 2026-11-26: the jolt on the first pull is the mod Attack Cancel (AttackCancel 1.27): pressing block
        // during an attack cancels it with Character.ForceJump, and the rod's cast still counts as an attack. While the
        // local player's float is out with a rod in hand, the forced jump is skipped (Attack Cancel still stops the attack).

        private static int _jumpsLogged;
        private static readonly Func<Character, FishingFloat> FloatOf = AccessTools.MethodDelegate<Func<Character, FishingFloat>>(
            AccessTools.Method(typeof(FishingFloat), "FindFloat", new[] { typeof(Character) }));

        internal static bool FloatOut(Character c) { return FloatOf(c) != null; }

        [HarmonyPatch(typeof(Character), "ForceJump"), HarmonyPrefix]
        private static bool NoForcedJump(Character __instance, Vector3 vel)
        {
            Player p = __instance as Player;
            if (p == null || p != Player.m_localPlayer || !Plugin.Fight.Value) return true;
            ItemDrop.ItemData w = p.GetCurrentWeapon();
            if (!Baits.Rod(w) || FloatOf(p) == null) return true;
            if (_jumpsLogged < 5)
            {
                _jumpsLogged++;
                Plugin.Detail("[jump] skipped a forced jump " + vel.ToString("F1") + " while fishing");
            }
            return false;
        }

        // ------------------------------------------------------------ outcomes

        private static void Keep(FishingFloat ff, ZNetView nv, FightState st, Fish fish, Character owner)
        {
            Plugin.Detail("[hang] kept " + fish.name + " level " + st.Quality + " after " + (Time.time - st.Started).ToString("0.0") + " s");
            Rigidbody fb = G<Rigidbody>(FFishBody, fish);
            if (fb != null) fb.isKinematic = st.WasKinematic;
            if (owner == Player.m_localPlayer) Journal.Landed(Player.m_localPlayer, st, true);
            string msg = Catch(fish, owner);
            Message(ff, msg, true);
            SetCatch(ff, null);
            if (Shown == st) Shown = null;
            UnityEngine.Object.Destroy(st);
            nv.Destroy();
        }

        private static void LetGo(FishingFloat ff, ZNetView nv, FightState st, Fish fish, Character owner, bool released)
        {
            Plugin.Detail("[hang] " + fish.name + ": " + (released ? "you let it go" : "it thrashed off the hook") + ", back to the water at " + st.LastWater.ToString("F1"));
            Rigidbody fb = G<Rigidbody>(FFishBody, fish);
            if (fb != null)
            {
                fb.isKinematic = st.WasKinematic;
                fb.position = st.LastWater;
                fb.linearVelocity = Vector3.zero;
            }
            fish.transform.position = st.LastWater;
            Message(ff, released ? "You let the fish go" : "The fish thrashed off the hook!", true);
            if (released) owner.RaiseSkill(Skills.SkillType.Fishing, 2f);
            if (owner == Player.m_localPlayer)
            {
                if (released) Journal.Landed(Player.m_localPlayer, st, false);
                else Journal.Escaped(Player.m_localPlayer, fish);
            }
            SetCatch(ff, null);
            st.Hanging = false;
            End(st, fish);
            nv.Destroy();
        }

        private static void Snap(FishingFloat ff, ZNetView nv, FightState st, Fish fish, string why)
        {
            Plugin.Detail("[fight] line snapped (" + why + ") after " + (Time.time - st.Started).ToString("0.0") + " s");
            Message(ff, "$msg_fishing_linebroke", true);
            Vector3 pos = ff.transform.position;
            if (Shown == st) { Sounds.Crack(); Journal.Escaped(Player.m_localPlayer, fish); }   // a hard crack on top of the game's own line-break sound
            EffectList fx = G<EffectList>(FBreakFx, ff);
            End(st, fish);
            nv.Destroy();
            if (fx != null) fx.Create(pos, Quaternion.identity, null, 1f, -1, ZDOID.None);
        }

        private static void Lose(FishingFloat ff, FightState st, Fish fish, string why)
        {
            Plugin.Detail("[fight] the fish got away (" + why + ") after " + (Time.time - st.Started).ToString("0.0") + " s");
            if (Shown == st) Journal.Escaped(Player.m_localPlayer, fish);
            SetCatch(ff, null);
            Message(ff, "$msg_fishing_lost", true);
            End(st, fish);
        }
    }
}
