using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace LilyMod
{
    // Replace only flash prefabs spawned within Lily's own pogo hit. Damage,
    // bounce, audio, blood and the pooled objects' native logic stay in place.
    internal static class NativePogoImpactFx
    {
        internal sealed class Scope
        {
            internal GameObject strike, slash, orange;
            internal bool Matches(GameObject prefab) => prefab != null &&
                (prefab == strike || prefab == slash || prefab == orange);
        }
        internal struct SavedScope { internal Scope previous; internal bool entered; }
        [ThreadStatic] static Scope current;
        static FieldInfo strikeField, slashField, receiverField, orangeField;
        static bool attempted;
        static bool warned;
        internal static int SuppressedSpawns { get; private set; }
        internal static int RestoredRenderers { get; set; }
        static readonly HashSet<string> loggedPrefabs = new HashSet<string>();

        internal static void Install()
        {
            if (attempted) return; attempted = true;
            var hooks = new Harmony("com.lilymod.pogo-impact-presentation");
            try
            {
                strikeField = AccessTools.Field(typeof(HealthManager), "strikeNailPrefab");
                slashField = AccessTools.Field(typeof(HealthManager), "slashImpactPrefab");
                receiverField = AccessTools.Field(typeof(HealthManager), "hitEffectReceiver");
                var infected = AccessTools.TypeByName("InfectedEnemyEffects");
                if (infected != null) orangeField = AccessTools.Field(infected, "hitFlashOrangePrefab");
                var pool = AccessTools.TypeByName("ObjectPool");
                var spawn = pool == null ? null : AccessTools.Method(pool, "Spawn",
                    new[] { typeof(GameObject), typeof(Transform), typeof(Vector3), typeof(Quaternion) });
                var hit = AccessTools.Method(typeof(HealthManager), "Hit", new[] { typeof(HitInstance) });
                if (strikeField == null || slashField == null || receiverField == null || spawn == null || hit == null)
                    throw new MissingMethodException("Verified native impact scope or pool method missing");
                hooks.Patch(hit, prefix: new HarmonyMethod(typeof(NativePogoImpactFx), nameof(Begin)),
                    finalizer: new HarmonyMethod(typeof(NativePogoImpactFx), nameof(End)));
                hooks.Patch(spawn, postfix: new HarmonyMethod(typeof(NativePogoImpactFx), nameof(Spawned)));
                ModLog.Info("Pogo impact presentation: scoped native flash replacement installed");
            }
            catch (Exception e)
            { hooks.UnpatchSelf(); ModLog.Warn("Pogo native flash replacement unavailable: " + e.Message); }
        }

        static void Begin(HealthManager __instance, HitInstance __0, out SavedScope __state)
        {
            __state = new SavedScope { previous = current, entered = true }; current = null;
            try
            {
            var lily = LilyActor.Instance; var hero = HeroController.instance;
            if (lily == null || !lily.isActiveAndEnabled || !LilyPlugin.AttackFx || !lily.PogoEffectsActive ||
                hero == null || __0.Source == null || __0.Source.name != "DownSlash" ||
                !__0.Source.transform.IsChildOf(hero.transform)) return;
            var receiver = receiverField.GetValue(__instance);
            current = new Scope {
                strike = strikeField.GetValue(__instance) as GameObject,
                slash = slashField.GetValue(__instance) as GameObject,
                orange = receiver != null && orangeField != null && orangeField.DeclaringType.IsInstanceOfType(receiver)
                    ? orangeField.GetValue(receiver) as GameObject : null
            };
            }
            catch (Exception e) { current = null; Warn(e); }
        }
        static Exception End(Exception __exception, SavedScope __state)
        {
            if (__state.entered) current = __state.previous;
            return __exception;
        }
        static void Spawned(GameObject __0, GameObject __result)
        {
            if (__result == null) return;
            PogoImpactRendererLease lease = null;
            try
            {
            lease = __result.GetComponent<PogoImpactRendererLease>();
            // A later ordinary hit must never inherit the pooled override.
            if (lease != null) lease.Restore();
            if (current == null || !current.Matches(__0)) return;
            if (lease == null) lease = __result.AddComponent<PogoImpactRendererLease>();
            lease.Hide(); SuppressedSpawns++;
            if (loggedPrefabs.Add(__0.name)) ModLog.Info("Pogo native flash replaced: " + __0.name);
            }
            catch (Exception e)
            {
                try { if (lease != null) lease.Restore(); } catch { }
                Warn(e);
            }
        }
        static void Warn(Exception e)
        { if (!warned) { warned = true; ModLog.Warn("Pogo flash presentation fell back to native effects: " + e.Message); } }
    }

    internal sealed class PogoImpactRendererLease : MonoBehaviour
    {
        Renderer[] renderers;
        bool[] original;
        internal void Hide()
        {
            Restore();
            renderers = GetComponentsInChildren<Renderer>(true); original = new bool[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
            { original[i] = renderers[i].forceRenderingOff; renderers[i].forceRenderingOff = true; }
        }
        internal void Restore()
        {
            if (renderers == null) return;
            for (int i = 0; i < renderers.Length; i++) if (renderers[i] != null)
            { renderers[i].forceRenderingOff = original[i]; NativePogoImpactFx.RestoredRenderers++; }
            renderers = null; original = null;
        }
        void LateUpdate()
        {
            if (renderers == null) return;
            for (int i = 0; i < renderers.Length; i++) if (renderers[i] != null) renderers[i].forceRenderingOff = true;
        }
        void OnDisable() => Restore();
        void OnDestroy() => Restore();
    }
}
