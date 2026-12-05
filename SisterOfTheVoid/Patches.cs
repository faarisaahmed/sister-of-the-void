using System;
using GlobalEnums;
using HarmonyLib;
using UnityEngine;

namespace SisterOfTheVoid
{
    /// <summary>
    /// Game-side wiring for the void mechanics.
    ///
    /// Every patch is a no-op unless the crest is equipped, and every one is
    /// wrapped - a throw out of a Harmony patch on a combat path would take the
    /// whole fight down with it.
    /// </summary>
    internal static class Patched
    {
        public static bool CrestEquipped
        {
            get
            {
                var pd = PlayerData.instance;
                return pd != null && pd.CurrentCrestID == VoidCrest.CrestId;
            }
        }
    }

    /// <summary>
    /// Void does not burn her. The game turns any hit flagged as void into
    /// a flat two masks (and lays void acid on her); with the crest on the
    /// flag is taken off before the game looks, so a black-threaded enemy
    /// costs her exactly what it would have un-threaded.
    /// </summary>
    [HarmonyPatch(typeof(HeroController), nameof(HeroController.TakeDamage))]
    internal static class VoidWard
    {
        private static void Prefix(ref DamagePropertyFlags damagePropertyFlags)
        {
            try
            {
                if (Patched.CrestEquipped && Plugin.VoidWard.Value)
                    damagePropertyFlags &= ~DamagePropertyFlags.Void;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("VoidWard: " + e);
            }
        }
    }

    /// <summary>The bind's end.</summary>
    [HarmonyPatch(typeof(HeroController), nameof(HeroController.BindCompleted))]
    internal static class BindEnd
    {
        private static void Postfix(HeroController __instance)
        {
            try
            {
                if (Patched.CrestEquipped)
                    VoidState.OnBindCompleted(__instance);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("BindEnd: " + e);
            }
        }
    }

    /// <summary>
    /// Needle damage while she is void-fed, and the spending of it.
    ///
    /// Hooked on TakeDamage, where every hit on an enemy arrives. The
    /// obvious place is ApplyDamageScaling, where the game folds the needle
    /// level in - but that is three lines long, the runtime inlines it into
    /// TakeDamage, and a patch on it silently never runs. The bonus is a
    /// plain multiplier, so applying it before the game's own scaling
    /// instead of after comes to the same number.
    /// </summary>
    [HarmonyPatch(typeof(HealthManager), "TakeDamage", typeof(HitInstance))]
    internal static class VoidDamage
    {
        private static void Prefix(HealthManager __instance, ref HitInstance hitInstance)
        {
            try
            {
                if (!Patched.CrestEquipped || !hitInstance.IsUsingNeedleDamageMult)
                    return;

                int before = hitInstance.DamageDealt;
                // The charged attack's later hits are the same strike still
                // landing: they are as strong as its first was, and the
                // whole attack spends one charge, not one a hit.
                bool followOn = hitInstance.HitEffectsType == EnemyHitEffectsProfile.EffectsTypes.LagHit
                    && VoidMoveset.IsCharge(hitInstance.Source);
                int fedBefore = VoidState.FedHits;
                bool fed = followOn ? VoidMoveset.ChargeWasFed : VoidState.Fed;
                float m = VoidState.DamageMultiplier(__instance, fed);
                if (!Mathf.Approximately(m, 1f))
                    hitInstance.DamageDealt = Mathf.Max(1, Mathf.RoundToInt(hitInstance.DamageDealt * m));
                if (!followOn && VoidMoveset.IsCharge(hitInstance.Source))
                    VoidMoveset.ChargeWasFed = fed;
                if (fed && !followOn)
                    VoidState.Spend();
                if (Plugin.LogSlashes.Value)
                    Plugin.Log.LogInfo($"[hit] {__instance.name} hp={__instance.hp} fed={fedBefore}->{VoidState.FedHits} base damage {before} -> {hitInstance.DamageDealt} silk={HeroController.instance.playerData.silk}");
                VoidParticles.Hit(HeroController.instance, __instance.transform.position);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("VoidDamage: " + e);
            }
        }
    }

    /// <summary>
    /// The charged attack strikes each enemy once and lets its follow-on
    /// hits do the rest. It is two damagers, switched on in turn; without
    /// this an enemy standing in both would be struck by each and take the
    /// follow-on hits twice over.
    /// </summary>
    [HarmonyPatch(typeof(HealthManager), nameof(HealthManager.Hit), typeof(HitInstance))]
    internal static class ChargeOnce
    {
        private static bool Prefix(HealthManager __instance, HitInstance hitInstance,
                                   ref IHitResponder.HitResponse __result)
        {
            try
            {
                if (hitInstance.HitEffectsType == EnemyHitEffectsProfile.EffectsTypes.LagHit
                    || !VoidMoveset.IsCharge(hitInstance.Source))
                    return true;
                if (VoidMoveset.ChargeFirstStrike(__instance))
                    return true;
                __result = IHitResponder.Response.None;
                return false;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("ChargeOnce: " + e);
                return true;
            }
        }
    }

    /// <summary>
    /// The sprint attack's second half. For a moment after the rising slash
    /// an attack is not an attack but the dive - the way the Wanderer's
    /// sprint attack hands its follow-up to the same button.
    /// </summary>
    [HarmonyPatch(typeof(HeroController), "Attack")]
    internal static class DashFollowUp
    {
        private static bool Prefix(HeroController __instance)
        {
            try
            {
                if (Patched.CrestEquipped && VoidDash.TryFollowUp(__instance))
                    return false;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("DashFollowUp: " + e);
            }
            return true;
        }
    }

    /// <summary>
    /// The tendrils. Drawn once the slash has settled its size (the game
    /// rescales it here for the Long Needle), so they are sized off the
    /// hitbox the swing will really have. Called with the crest off too:
    /// that is what hands the slash back to the Hunter crest.
    /// </summary>
    [HarmonyPatch(typeof(NailAttackBase), nameof(NailAttackBase.OnSlashStarting))]
    internal static class VoidSwing
    {
        private static void Postfix(NailAttackBase __instance)
        {
            try
            {
                // void-fed, the needle reaches a little further: the swing's
                // own scale is what both the hitbox and the tendrils follow
                float m = Patched.CrestEquipped ? VoidState.RangeMultiplier : 1f;
                if (!Mathf.Approximately(m, 1f))
                {
                    Vector3 s = __instance.transform.localScale;
                    __instance.transform.localScale = new Vector3(s.x * m, s.y * m, s.z);
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("VoidReach: " + e);
            }
            try
            {
                VoidFx.OnSlash(__instance);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("VoidFx: " + e);
            }
        }
    }

    /// <summary>Void-fed, she swings a little faster: the wait after each swing is cut.</summary>
    [HarmonyPatch(typeof(HeroController), "DidAttack")]
    internal static class VoidHaste
    {
        private static readonly System.Reflection.FieldInfo Cooldown =
            AccessTools.Field(typeof(HeroController), "attack_cooldown");

        private static void Postfix(HeroController __instance)
        {
            try
            {
                if (!Patched.CrestEquipped || Cooldown == null)
                    return;
                float m = VoidState.HasteMultiplier;
                if (!Mathf.Approximately(m, 1f))
                    Cooldown.SetValue(__instance, (float)Cooldown.GetValue(__instance) / m);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("VoidHaste: " + e);
            }
        }
    }

    /// <summary>
    /// The crest's pogo carries her when it bounces. Every bounce off the
    /// down attack - an enemy, a spike, a bell - goes through DownspikeBounce.
    /// </summary>
    [HarmonyPatch(typeof(HeroController), nameof(HeroController.DownspikeBounce))]
    internal static class PogoBounceDrift
    {
        private static void Postfix(HeroController __instance)
        {
            try
            {
                if (!Patched.CrestEquipped
                    || __instance.Config == null
                    || __instance.Config.DownSlashType != HeroControllerConfig.DownSlashTypes.Slash)
                    return;
                VoidFx.Drift(__instance, Plugin.PogoBounceDrift.Value, 5f);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("PogoBounceDrift: " + e);
            }
        }
    }

    /// <summary>
    /// The fan reaches up beside her as well as under her, and anything it
    /// touched used to bounce her - so catching an enemy level with her, on
    /// the top edge of the fan, popped her upward as if she had landed on
    /// it. A pogo is for what is beneath her: the bounce is now only given
    /// when the thing struck is actually below. Everything else the fan
    /// hits still takes the damage, she just keeps falling.
    /// </summary>
    internal static class PogoOnlyBelow
    {
        /// <summary>
        /// Below means: the nearest part of the target is under her waist -
        /// the Wanderer's down slash, which this is built from, starts 0.4
        /// under her and bounces off anything it touches - and not so far
        /// out to the side that it is really beside her. That second test
        /// was once steeper than 40 degrees, which refused every target on
        /// the diagonal a Hunter player aims a pogo along; it is now about
        /// 20, enough only to stop the fan's top edge lifting her off
        /// something level with her.
        /// </summary>
        public static bool IsBelow(GameObject target)
        {
            HeroController hero = HeroController.instance;
            if (hero == null || target == null)
                return true;
            Collider2D col = target.GetComponent<Collider2D>() ?? target.GetComponentInChildren<Collider2D>();
            Vector2 from = hero.transform.position;
            Vector2 at = col != null ? col.ClosestPoint(from) : (Vector2)target.transform.position;
            Vector2 d = at - from;
            return d.y < -0.4f && -d.y >= Mathf.Abs(d.x) * Mathf.Max(0f, Plugin.PogoLeniency.Value);
        }

        public static bool IsVoidPogo(Component attack) =>
            attack != null && Patched.CrestEquipped && attack.name.StartsWith(VoidMoveset.DownSlashName);
    }

    [HarmonyPatch(typeof(HeroDownAttack), "OnHitResponded")]
    internal static class PogoOnlyBelow_Hit
    {
        private static bool Prefix(HeroDownAttack __instance, DamageEnemies.HitResponse hitResponse)
        {
            try
            {
                if (PogoOnlyBelow.IsVoidPogo(__instance) && !PogoOnlyBelow.IsBelow(hitResponse.Target))
                    return false;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("PogoOnlyBelow_Hit: " + e);
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(HeroDownAttack), "ContinueBounceTrigger")]
    internal static class PogoOnlyBelow_Trigger
    {
        private static bool Prefix(HeroDownAttack __instance, GameObject otherObj)
        {
            try
            {
                if (PogoOnlyBelow.IsVoidPogo(__instance) && !PogoOnlyBelow.IsBelow(otherObj))
                    return false;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("PogoOnlyBelow_Trigger: " + e);
            }
            return true;
        }
    }
}
