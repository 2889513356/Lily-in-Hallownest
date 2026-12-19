using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace LilyMod
{
    // Feedback belongs to a registered knight strike. Damage, native enemy recoil,
    // charm effects, terrain contacts and vertical nail bounces retain their host paths.
    internal static class KnightImpact
    {
        internal const float HitStopSeconds = .1f; // AbilityHitbox_s5000_Medium/Airborne.
        static readonly FieldInfo SlashAngle = typeof(NailSlash).GetField(
            "slashAngle", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly Dictionary<KnightActor, int> stopped = new Dictionary<KnightActor, int>();
        static readonly List<KnightActor> stale = new List<KnightActor>();
        static Func<GameObject, KnightActor> sourceOwner;
        static bool installed;
        [ThreadStatic] static int suppressHorizontalRecoil;

        struct HitObservation
        {
            internal KnightActor Knight;
            internal int Generation, Health;
        }

        internal static int HitStopCount { get; private set; }
        internal static int SuppressedRecoilCount { get; private set; }

        // The resolver is owned by AttackPatch's slash registry. A reused native
        // slash, an expired damage window or any other spirit must resolve to null.
        internal static void Warm(Func<GameObject, KnightActor> resolveSource)
        {
            if (resolveSource == null) throw new ArgumentNullException(nameof(resolveSource));
            sourceOwner = resolveSource;
            if (installed) return;
            var harmony = new Harmony("lily.knight.impact");
            try
            {
                harmony.Patch(AccessTools.Method(typeof(HealthManager), "Hit", new[] { typeof(HitInstance) }),
                    prefix: new HarmonyMethod(typeof(KnightImpact), nameof(BeforeHit)),
                    postfix: new HarmonyMethod(typeof(KnightImpact), nameof(AfterHit)));
                harmony.Patch(AccessTools.Method(typeof(NailSlash), "OnTriggerEnter2D", new[] { typeof(Collider2D) }),
                    prefix: new HarmonyMethod(typeof(KnightImpact), nameof(BeforeSlashContact)),
                    finalizer: new HarmonyMethod(typeof(KnightImpact), nameof(EndSlashContact)));
                // Only these short horizontal enemy-contact kicks are suppressed.
                // Long mushroom launches, clash FSMs, Bounce/Up/Down and damage recoil
                // are not intercepted. The finalizer restores the scope on exceptions too.
                foreach (string name in new[] { "RecoilLeft", "RecoilRight" })
                    harmony.Patch(AccessTools.Method(typeof(HeroController), name),
                        prefix: new HarmonyMethod(typeof(KnightImpact), nameof(PlayerRecoilPrefix)));
                installed = true;
            }
            catch
            {
                harmony.UnpatchSelf();
                throw;
            }
        }

        static bool Horizontal(float angle) => angle == 0f || angle == 180f;

        [HarmonyPriority(Priority.Last)]
        static void BeforeHit(HealthManager __instance, HitInstance __0, out HitObservation __state)
        {
            __state = default;
            if (__instance == null || __0.Source == null || !Horizontal(__0.Direction)) return;
            var knight = sourceOwner?.Invoke(__0.Source);
            if (knight == null || !knight.DamageWindowActive) return;
            __state = new HitObservation { Knight = knight, Generation = knight.StrikeGeneration, Health = __instance.hp };
        }

        static void AfterHit(HealthManager __instance, HitObservation __state)
        {
            var knight = __state.Knight;
            // Native invulnerability, blocked contacts and other mods which reject a
            // hit do not create a stop. A native lethal hit may destroy the target.
            if (knight == null || __state.Health <= 0 || (__instance != null && __instance.hp >= __state.Health)) return;
            if (stopped.TryGetValue(knight, out int generation) && generation == __state.Generation) return;
            var gm = GameManager.UnsafeInstance;
            if (gm == null || gm.isPaused) return;
            stopped[knight] = __state.Generation;
            stale.Clear();
            foreach (var pair in stopped) if (pair.Key == null) stale.Add(pair.Key);
            foreach (var key in stale) stopped.Remove(key);
            // Use the host's existing freeze coroutine (as Silva does), rather than
            // writing Time.timeScale or restoring another skill's clock ourselves.
            // One stop per strike also prevents multi-collider/group contacts stacking.
            gm.StartCoroutine(gm.FreezeMoment(0f, HitStopSeconds, 0f, 0f));
            HitStopCount++;
            ModLog.Info($"Knight impact hitstop generation={__state.Generation} seconds={HitStopSeconds:F3} hp={__state.Health}->{(__instance != null ? __instance.hp : 0)}");
        }

        static void BeforeSlashContact(NailSlash __instance, Collider2D __0, out int __state)
        {
            __state = suppressHorizontalRecoil;
            if (__instance == null || __0 == null || __0.gameObject.layer != 11 || SlashAngle == null) return;
            if (!(SlashAngle.GetValue(__instance) is float angle) || !Horizontal(angle)) return;
            var knight = sourceOwner?.Invoke(__instance.gameObject);
            if (knight == null || !knight.DamageWindowActive) return;
            // Do not require hp > 0: native damage and OnTrigger callbacks may be
            // ordered either way on a killing blow. Layer and actor identity suffice.
            if (__0.GetComponentInParent<HealthManager>() == null || __0.GetComponent<BounceShroom>() != null) return;
            suppressHorizontalRecoil++;
        }

        static Exception EndSlashContact(Exception __exception, int __state)
        {
            suppressHorizontalRecoil = __state;
            return __exception;
        }

        static bool PlayerRecoilPrefix(HeroController __instance)
        {
            if (suppressHorizontalRecoil <= 0 || __instance != HeroController.instance) return true;
            SuppressedRecoilCount++;
            ModLog.Info("Knight impact suppressed native horizontal contact recoil");
            return false;
        }
    }
}
