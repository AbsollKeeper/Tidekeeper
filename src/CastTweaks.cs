using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Tidekeeper
{
    // Keeps the float's own reel speeds (the fight uses them) and lets an empty line come back slowly.
    internal class FloatInfo : MonoBehaviour
    {
        public float PullSpeed, PullSpeedMax;
        public bool Gliding;
        public float CastAt;
        public bool Landed;
        public float Predicted;
    }

    // Casting: a slower draw with a bar (CastHud), an empty line reeled in glides back over the water,
    // and the log of every cast, nibble and bait return.
    [HarmonyPatch]
    internal static class CastTweaks
    {
        internal const float DrawSeconds = 2.5f;          // full cast power after this long
        private const float GlideSpeed = 1.2f, GlideSpeedMax = 2f;

        private static readonly FieldInfo FPullSpeed = AccessTools.Field(typeof(FishingFloat), "m_pullLineSpeed");
        private static readonly FieldInfo FPullSpeedMax = AccessTools.Field(typeof(FishingFloat), "m_pullLineSpeedMaxSkill");
        private static readonly FieldInfo FNview = AccessTools.Field(typeof(FishingFloat), "m_nview");
        private static readonly FieldInfo FBody = AccessTools.Field(typeof(FishingFloat), "m_body");
        private static readonly Func<FishingFloat, string> GetBait = AccessTools.MethodDelegate<Func<FishingFloat, string>>(AccessTools.Method(typeof(FishingFloat), "GetBait"));

        internal static float PullSpeed(FishingFloat ff) { FloatInfo i = ff.GetComponent<FloatInfo>(); return i != null ? i.PullSpeed : Fight.G<float>(FPullSpeed, ff); }
        internal static float PullSpeedMax(FishingFloat ff) { FloatInfo i = ff.GetComponent<FloatInfo>(); return i != null ? i.PullSpeedMax : Fight.G<float>(FPullSpeedMax, ff); }

        [HarmonyPatch(typeof(FishingFloat), "Awake"), HarmonyPostfix]
        private static void Remember(FishingFloat __instance)
        {
            FloatInfo i = __instance.gameObject.AddComponent<FloatInfo>();
            i.PullSpeed = Fight.G<float>(FPullSpeed, __instance);
            i.PullSpeedMax = Fight.G<float>(FPullSpeedMax, __instance);
            i.CastAt = Time.time;
        }

        // called from the float's FixedUpdate when no fish is on: slow glide while reeling an empty line
        internal static bool EmptyLine(FishingFloat ff)
        {
            FloatInfo i = ff.GetComponent<FloatInfo>();
            if (i == null) return true;
            bool glide = Plugin.Cast.Value && Fight.GetCatch(ff) == null;
            if (glide != i.Gliding)
            {
                i.Gliding = glide;
                FPullSpeed.SetValue(ff, glide ? GlideSpeed : i.PullSpeed);
                FPullSpeedMax.SetValue(ff, glide ? GlideSpeedMax : i.PullSpeedMax);
            }
            if (!i.Landed && Time.time - i.CastAt > 0.15f)
            {
                Rigidbody b = Fight.G<Rigidbody>(FBody, ff);
                ZNetView nv = Fight.G<ZNetView>(FNview, ff);
                Character owner = Fight.GetOwner(ff);
                float water = LiquidLevel(ff.transform.position, 1f, LiquidType.Water);
                bool down = ff.transform.position.y <= water + 0.15f || (!b.isKinematic && b.linearVelocity.magnitude < 0.5f && Time.time - i.CastAt > 0.5f);
                if (b != null && owner != null && nv != null && nv.IsOwner() && down)
                {
                    i.Landed = true;
                    Plugin.Detail("[cast] float landed " + Flat(owner.transform.position, ff.transform.position).ToString("0.0") + " m away (predicted " + i.Predicted.ToString("0.0") + " m), "
                        + (Time.time - i.CastAt).ToString("0.0") + " s after the cast");
                    FishList.DumpWater(ff.transform.position);
                    Alerts.Landed(ff, owner as Player);
                }
            }
            return true;
        }

        // ---- the slower draw

        [HarmonyPatch(typeof(ObjectDB), "Awake"), HarmonyPostfix]
        private static void SlowDraw(ObjectDB __instance)
        {
            if (!Plugin.Cast.Value) return;
            GameObject rod = __instance.GetItemPrefab("FishingRod");
            ItemDrop d = rod != null ? rod.GetComponent<ItemDrop>() : null;
            if (d == null) return;
            Attack a = d.m_itemData.m_shared.m_attack;
            Plugin.Detail("[cast] rod draw " + a.m_drawDurationMin + " s -> " + DrawSeconds + " s (bowDraw " + a.m_bowDraw + ")");
            a.m_drawDurationMin = DrawSeconds;
        }

        // the draw while you hold the rod back, kept every frame: the game resets it before the float is set up
        internal static float LastPct, LastPredicted;
        internal static Vector3 LastLanding;
        internal static bool LastHit;

        internal static bool Drawing(out float pct)
        {
            pct = 0f;
            Player p = Player.m_localPlayer;
            if (p == null || !Plugin.Cast.Value || !p.IsDrawingBow()) return false;
            ItemDrop.ItemData w = p.GetCurrentWeapon();
            if (!Tidekeeper.Baits.Rod(w)) return false;
            pct = p.GetAttackDrawPercentage();
            LastPct = pct;
            LastHit = Predict(p, w.m_shared.m_attack, pct, out LastLanding);
            LastPredicted = LastHit ? Flat(p.transform.position, LastLanding) : 0f;
            return true;
        }

        // ---- where the float will land, worked out the way the game does it (read from its code, 2026-11-26):
        // - Attack.FireProjectileBurst: the bait you carry has its own attack, and its projectile and speeds are
        //   ADDED to the rod's (that is why the old guess said 14 m when the float went 21 m);
        //   speed = Lerp(velMin, vel, the bait's draw curve at the draw %), from GetProjectileSpawnPoint
        //   (the attack joint + height/range/offset along the player), along GetAimDir, turned up by the launch angle;
        // - Projectile.FixedUpdate: each physics step v += down * gravity * dt, then a drag of |v|^2 * drag * dt
        //   against the motion, then it moves; it stops in water (liquid level, waves included) or on the first
        //   solid its ray (or sphere) meets; the float is born where it stopped.
        // Only the small random spread of the aim (the accuracy) can't be known in advance.

        private static readonly FieldInfo FVel = AccessTools.Field(typeof(Attack), "m_projectileVel");
        private static readonly FieldInfo FVelMin = AccessTools.Field(typeof(Attack), "m_projectileVelMin");
        private static readonly FieldInfo FVelCurve = AccessTools.Field(typeof(Attack), "m_drawVelocityCurve");
        private static readonly FieldInfo FLaunchAngle = AccessTools.Field(typeof(Attack), "m_launchAngle");
        private static readonly FieldInfo FHeight = AccessTools.Field(typeof(Attack), "m_attackHeight");
        private static readonly FieldInfo FRange = AccessTools.Field(typeof(Attack), "m_attackRange");
        private static readonly FieldInfo FOffset = AccessTools.Field(typeof(Attack), "m_attackOffset");
        private static readonly FieldInfo FProjectile = AccessTools.Field(typeof(Attack), "m_attackProjectile");
        private static readonly FieldInfo FJoint = AccessTools.Field(typeof(Attack), "m_attackOriginJoint");
        private static readonly FieldInfo FBowDraw = AccessTools.Field(typeof(Attack), "m_bowDraw");
        private static readonly FieldInfo FRandomVel = AccessTools.Field(typeof(Attack), "m_randomVelocity");
        private static readonly FieldInfo FUseFacing = AccessTools.Field(typeof(Attack), "m_useCharacterFacing");
        private static readonly FieldInfo FUseFacingY = AccessTools.Field(typeof(Attack), "m_useCharacterFacingYAim");
        private static readonly FieldInfo PGravity = AccessTools.Field(typeof(Projectile), "m_gravity");
        private static readonly FieldInfo PDrag = AccessTools.Field(typeof(Projectile), "m_drag");
        private static readonly FieldInfo PRayRadius = AccessTools.Field(typeof(Projectile), "m_rayRadius");
        private static readonly FieldInfo PCanHitWater = AccessTools.Field(typeof(Projectile), "m_canHitWater");
        private static readonly FieldInfo PTtl = AccessTools.Field(typeof(Projectile), "m_ttl");
        private static readonly FieldInfo PSpawnOnTtl = AccessTools.Field(typeof(Projectile), "m_spawnOnTtl");
        private static readonly FieldInfo PMask = AccessTools.Field(typeof(Projectile), "s_rayMaskSolids");
        private static readonly Func<Humanoid, Vector3, Vector3> AimDir = AccessTools.MethodDelegate<Func<Humanoid, Vector3, Vector3>>(AccessTools.Method(typeof(Humanoid), "GetAimDir"));
        private static readonly Func<Humanoid, ItemDrop.ItemData, ItemDrop.ItemData> FindAmmo = AccessTools.MethodDelegate<Func<Humanoid, ItemDrop.ItemData, ItemDrop.ItemData>>(AccessTools.Method(typeof(Attack), "FindAmmo"));
        internal static readonly Func<Vector3, float, LiquidType, float> LiquidLevel = AccessTools.MethodDelegate<Func<Vector3, float, LiquidType, float>>(AccessTools.Method(typeof(Floating), "GetLiquidLevel"));
        private const LiquidType AnyLiquid = (LiquidType)10;   // what the projectile asks for
        private static readonly RaycastHit[] Hits = new RaycastHit[32];
        private static string _flightLogged = "";

        internal static float Flat(Vector3 a, Vector3 b) { return new Vector2(a.x - b.x, a.z - b.z).magnitude; }

        // the flight numbers of the projectile the game will throw
        internal struct Flight { public float Gravity, Drag, Radius, Ttl; public bool Water, SpawnOnTtl; public int Mask; }

        private static Flight FlightOf(GameObject proj)
        {
            Flight f = new Flight();
            Projectile pr = proj != null ? proj.GetComponent<Projectile>() : null;
            if (pr != null)
            {
                f.Gravity = Fight.G<float>(PGravity, pr);
                f.Drag = Fight.G<float>(PDrag, pr);
                f.Radius = Fight.G<float>(PRayRadius, pr);
                f.Ttl = Fight.G<float>(PTtl, pr);
                f.Water = Fight.G<bool>(PCanHitWater, pr);
                f.SpawnOnTtl = Fight.G<bool>(PSpawnOnTtl, pr);
            }
            f.Mask = PMask != null ? (int)PMask.GetValue(null) : 0;
            if (f.Mask == 0) f.Mask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "piece_nonsolid", "terrain", "character", "character_net", "character_ghost", "hitbox", "character_noenv", "vehicle");
            string key = (proj != null ? proj.name : "none") + " g " + f.Gravity + " drag " + f.Drag + " ray " + f.Radius + " ttl " + f.Ttl + " water " + f.Water;
            if (key != _flightLogged) { _flightLogged = key; Plugin.Detail("[cast] the float's projectile: " + key + " spawnOnTtl " + f.SpawnOnTtl + " mask " + f.Mask); }
            return f;
        }

        internal static bool Predict(Player p, Attack a, float pct, out Vector3 landing)
        {
            landing = Vector3.zero;
            if (a == null) return false;
            Vector3 pos, v;
            Flight f;
            if (!Launch(p, a, pct, out pos, out v, out f)) return false;
            Vector3 start = p.GetCenterPoint(); start.y = pos.y;   // Projectile.Setup: its first ray starts there
            return Fly(p, start, pos, v, f, out landing);
        }

        private static Transform _origin; private static GameObject _originOf; private static string _originJoint;

        // Attack.GetAttackOrigin: the named joint of the model, or the player itself
        private static Transform Origin(Player p, string joint)
        {
            if (string.IsNullOrEmpty(joint)) return p.transform;
            GameObject vis = p.GetVisual();
            if (vis == null) return p.transform;
            if (_origin == null || _originOf != vis || _originJoint != joint)
            {
                _origin = Utils.FindChild(vis.transform, joint, Utils.IterativeSearchType.DepthFirst);
                _originOf = vis; _originJoint = joint;
            }
            return _origin != null ? _origin : p.transform;
        }

        // what the game will throw: from its spawn point, at its speed, with the bait's projectile
        internal static bool Launch(Player p, Attack a, float pct, out Vector3 pos, out Vector3 v, out Flight f)
        {
            ItemDrop.ItemData w = p.GetCurrentWeapon();
            ItemDrop.ItemData ammo = w != null && FindAmmo != null ? FindAmmo(p, w) : null;
            GameObject proj = Fight.G<GameObject>(FProjectile, a);
            float vel = Fight.G<float>(FVel, a), velMin = Fight.G<float>(FVelMin, a);
            AnimationCurve curve = Fight.G<AnimationCurve>(FVelCurve, a);
            Attack aa = ammo != null ? ammo.m_shared.m_attack : null;
            GameObject ammoProj = aa != null ? Fight.G<GameObject>(FProjectile, aa) : null;
            if (ammoProj != null)
            {
                proj = ammoProj;
                vel += Fight.G<float>(FVel, aa);
                velMin += Fight.G<float>(FVelMin, aa);
                curve = Fight.G<AnimationCurve>(FVelCurve, aa);
            }
            f = FlightOf(proj);

            Transform t = p.transform;
            pos = Origin(p, Fight.G<string>(FJoint, a)).position + t.up * Fight.G<float>(FHeight, a) + t.forward * Fight.G<float>(FRange, a) + t.right * Fight.G<float>(FOffset, a);
            Vector3 dir = AimDir(p, pos);
            if (Fight.G<bool>(FUseFacing, a))
            {
                Vector3 fw = Vector3.forward;
                if (Fight.G<bool>(FUseFacingY, a)) fw.y = dir.y;
                dir = t.TransformDirection(fw);
            }
            float angle = Fight.G<float>(FLaunchAngle, a);
            if (angle != 0f) dir = Quaternion.AngleAxis(angle, Vector3.Cross(Vector3.up, dir)) * dir;
            float speed = vel;
            if (Fight.G<bool>(FBowDraw, a)) speed = Mathf.Lerp(velMin, vel, curve != null ? curve.Evaluate(pct) : pct);
            if (Fight.G<bool>(FRandomVel, a)) speed = (velMin + speed) * 0.5f;   // the game picks at random between them
            v = dir * speed;
            return proj != null;
        }

        // Projectile.FixedUpdate, step by step; prev is where the first ray starts
        internal static bool Fly(Player owner, Vector3 prev, Vector3 pos, Vector3 v, Flight f, out Vector3 landing)
        {
            landing = Vector3.zero;
            float dt = Time.fixedDeltaTime > 0f ? Time.fixedDeltaTime : 0.02f;
            float ttl = f.Ttl;
            bool first = true;
            for (int i = 0; i < 1500; i++)
            {
                if (!first) prev = pos;
                v += Vector3.down * (f.Gravity * dt);
                float d = v.sqrMagnitude * f.Drag * dt;
                v += -v.normalized * d;
                pos += v * dt;
                if (f.Water && pos.y < LiquidLevel(pos, 1f, AnyLiquid)) { landing = pos; return true; }
                Vector3 step = pos - prev;
                float len = step.magnitude;
                if (len > 0.0001f)
                {
                    Vector3 from = first ? prev : prev - step * 0.5f;
                    Vector3 dir = step / len;
                    int n = f.Radius == 0f
                        ? Physics.RaycastNonAlloc(from, dir, Hits, len * 1.5f, f.Mask)
                        : Physics.SphereCastNonAlloc(from, f.Radius, dir, Hits, len, f.Mask);
                    float best = float.MaxValue;
                    bool got = false;
                    for (int k = 0; k < n; k++)
                    {
                        Collider c = Hits[k].collider;
                        if (c == null || c.isTrigger || (owner != null && c.transform.IsChildOf(owner.transform))) continue;
                        float dist = Hits[k].distance;
                        if (dist < best) { best = dist; landing = dist != 0f ? Hits[k].point : from; got = true; }
                    }
                    if (got) return true;
                }
                first = false;
                if (ttl > 0f)
                {
                    ttl -= dt;
                    if (ttl <= 0f) { landing = pos; return f.SpawnOnTtl; }
                }
            }
            return false;
        }

        // ---- the hook window: the game gives 0.5 s after a nibble to block; we give 1 s

        private const float HookWindow = 1f;
        private static readonly FieldInfo FNibbler = AccessTools.Field(typeof(FishingFloat), "m_nibbler");
        private static readonly FieldInfo FNibbleTime = AccessTools.Field(typeof(FishingFloat), "m_nibbleTime");

        [HarmonyPatch(typeof(FishingFloat), "TryToHook"), HarmonyPrefix]
        private static void LongerHookWindow(FishingFloat __instance)
        {
            if (!Plugin.Fight.Value || FNibbler.GetValue(__instance) == null) return;
            float since = Time.time - Fight.G<float>(FNibbleTime, __instance);
            // the Hook part gives more time (Parts)
            Humanoid h = Fight.GetOwner(__instance) as Humanoid;
            // higher-tier fish are warier (less time), the Hook part gives it back
            Fish nib = FNibbler.GetValue(__instance) as Fish;
            float window = HookWindow - Parts.FishWary(Rod.FishTier(nib)) + Parts.HookExtra(Parts.TierOn(h != null ? h.GetCurrentWeapon() : null, Parts.Slot.Hook));
            if (since >= 0.5f && since < window)
            {
                FNibbleTime.SetValue(__instance, Time.time - 0.4f);   // the game's own check then passes
                Plugin.Detail("[cast] hooked " + since.ToString("0.00") + " s after the nibble (the game alone allows 0.5 s)");
            }
        }

        // ---- the log of every cast, nibble and bait return

        // the throw itself: the projectile the game really launched, next to what we worked out
        private static Vector3 _thrownAt, _ourLanding;
        private static float _thrownTime = -10f;

        [HarmonyPatch(typeof(Projectile), "Setup"), HarmonyPostfix]
        private static void Thrown(Projectile __instance, Character owner, Vector3 velocity, ItemDrop.ItemData item)
        {
            Player p = owner as Player;
            if (p == null || p != Player.m_localPlayer || !Tidekeeper.Baits.Rod(item)) return;
            _thrownAt = __instance.transform.position;
            _thrownTime = Time.time;
            Attack atk = item.m_shared.m_attack;
            Vector3 pp, pv; Flight f;
            bool ok = Launch(p, atk, LastPct, out pp, out pv, out f);
            Vector3 start = p.GetCenterPoint(); start.y = _thrownAt.y;
            bool lands = ok && Fly(p, start, _thrownAt, velocity, f, out _ourLanding);
            Plugin.Detail("[cast] thrown: real " + velocity.magnitude.ToString("0.0") + " m/s at " + Pitch(velocity).ToString("0") + " deg from " + _thrownAt.ToString("F2")
                + "; ours " + pv.magnitude.ToString("0.0") + " m/s at " + Pitch(pv).ToString("0") + " deg from " + pp.ToString("F2")
                + " (" + (pp - _thrownAt).magnitude.ToString("0.00") + " m off, aim off " + Vector3.Angle(pv, velocity).ToString("0.0") + " deg)"
                + "; marker said " + (LastHit ? Flat(p.transform.position, LastLanding).ToString("0.0") + " m" : "none")
                + "; flight from the real throw lands " + (lands ? Flat(p.transform.position, _ourLanding).ToString("0.0") + " m" : "none"));
        }

        private static float Pitch(Vector3 v) { return Mathf.Atan2(v.y, new Vector2(v.x, v.z).magnitude) * Mathf.Rad2Deg; }

        [HarmonyPatch(typeof(FishingFloat), "Setup"), HarmonyPostfix]
        private static void Cast(FishingFloat __instance, Character owner, Vector3 velocity, ItemDrop.ItemData ammo)
        {
            if (owner != Player.m_localPlayer) return;
            FloatInfo fi = __instance.GetComponent<FloatInfo>();
            if (fi != null) fi.Predicted = LastHit ? LastPredicted : -1f;
            Player p = (Player)owner;
            Vector3 born = __instance.transform.position;
            Plugin.Detail("[cast] float born at " + born.ToString("F2") + ", " + Flat(p.transform.position, born).ToString("0.0") + " m away"
                + (Time.time - _thrownTime < 10f ? ", " + (Time.time - _thrownTime).ToString("0.00") + " s after the throw; our flight of that throw ended " + Flat(born, _ourLanding).ToString("0.00") + " m from it" : "")
                + "; the marker was " + (LastHit ? Flat(born, LastLanding).ToString("0.00") + " m from it" : "not shown"));
            Plugin.Detail("[cast] speed " + velocity.magnitude.ToString("0.0") + " m/s, draw " + (LastPct * 100f).ToString("0")
                + "%, predicted landing " + (LastHit ? LastPredicted.ToString("0.0") + " m" : "none") + ", bait " + (ammo != null ? ammo.m_dropPrefab.name : "?") + ", baits in the bag " + Baits(p));
        }

        [HarmonyPatch(typeof(FishingFloat), "ReturnBait"), HarmonyPrefix]
        private static void BeforeReturn(FishingFloat __instance, out string __state)
        {
            Player p = Fight.GetOwner(__instance) as Player;
            __state = p != null ? Baits(p) : "";
        }

        [HarmonyPatch(typeof(FishingFloat), "ReturnBait"), HarmonyPostfix]
        private static void AfterReturn(FishingFloat __instance, string __state)
        {
            Player p = Fight.GetOwner(__instance) as Player;
            if (p == null || p != Player.m_localPlayer) return;
            Plugin.Detail("[cast] bait returned (" + GetBait(__instance) + "): bag " + __state + " -> " + Baits(p));
        }

        [HarmonyPatch(typeof(FishingFloat), "RPC_Nibble"), HarmonyPostfix]
        private static void Nibble(FishingFloat __instance, ZDOID fishID, bool correctBait)
        {
            ZNetView nv = Fight.G<ZNetView>(FNview, __instance);
            if (nv == null || !nv.IsOwner()) return;
            GameObject g = ZNetScene.instance != null ? ZNetScene.instance.FindInstance(fishID) : null;
            Plugin.Detail("[cast] nibble by " + (g != null ? g.name : "?") + (correctBait ? " (can be hooked)" : " (wrong bait)"));
        }

        private static string Baits(Player p)
        {
            string s = "";
            foreach (ItemDrop.ItemData it in p.GetInventory().GetAllItems())
                if (it.m_dropPrefab != null && it.m_dropPrefab.name.StartsWith("FishingBait"))
                    s += (s.Length > 0 ? ", " : "") + it.m_dropPrefab.name + " x" + it.m_stack;
            return s.Length > 0 ? s : "none";
        }
    }
}
