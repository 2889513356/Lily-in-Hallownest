using System;
using UnityEngine;

namespace LilyMod
{
    // Crow-only entry points. The runtime consumes the original Cascade
    // systems and material identities; no hand-authored head, dust, or ribbon.
    internal static class WesternMerchantFx
    {
        internal static void Warm() => WesternMerchantCascade.Warm();
        internal static void ClearAll() => WesternMerchantCascade.ClearAll();
        internal static void ReleaseResources() => WesternMerchantCascade.ReleaseResources();

        internal static WesternMerchantCascade CreateLaunchCue(CrowFxPose eventPose,
            Func<CrowFxPose> followSampler, int sortingLayerId, int sortingOrder, float lateness)
        {
            return Create("PS_S2102_B", eventPose, followSampler, sortingLayerId, sortingOrder, lateness, true);
        }

        internal static WesternMerchantCascade CreateProjectile(CrowFxPose eventPose,
            int sortingLayerId, int sortingOrder)
        {
            // Movement owns this clock, including sub-frame launch and contact.
            return Create("PS_S2102_Projectile", eventPose, null, sortingLayerId, sortingOrder, 0f, false);
        }

        internal static WesternMerchantCascade CreateImpact(CrowFxPose pose,
            int sortingLayerId, int sortingOrder, float lateness = 0f)
        {
            return Create("PS_Hit_Sp_Projectile_01", pose, null, sortingLayerId, sortingOrder, lateness, true);
        }

        internal static WesternMerchantCascade CreateLiquid(CrowFxPose pose,
            int sortingLayerId, int sortingOrder, float lateness = 0f)
        {
            return Create("PS_Liquid02", pose, null, sortingLayerId, sortingOrder, lateness, true);
        }

        // EL AE_FXOnTrigger uses To.BaseFXComponent's default Hip world
        // position, To's root quaternion and To's root scale. HK enemies have
        // no EL Hip: their actual body hurtbox center is the explicit host
        // anchor adapter. Never substitute contact position or incoming aim.
        internal static CrowFxPose TargetPose(HealthManager target, Collider2D contact)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));
            var body = WesternMerchantProjectile.FindAimCollider(target) ?? contact;
            Vector3 position = body != null ? body.bounds.center : target.transform.position;
            float facing;
            bool authoredFacing = ShadowActor.TryTargetFacing(body, out facing);
            if (!authoredFacing) facing = target.transform.lossyScale.x < 0f ? -1f : 1f;
            // Host Z rotation corresponds to source X rotation. Facing comes
            // from the existing per-prefab Walker/FSM adapter when available;
            // scale-sign fallback is a host limit for unknown enemy controllers.
            Quaternion rotation = Quaternion.AngleAxis(target.transform.eulerAngles.z, Vector3.right) *
                CrowFxPose.Rotator(0f, facing * 90f, 0f);
            Vector3 scale = target.transform.lossyScale;
            var pose = new CrowFxPose(position, rotation, new Vector3(
                Mathf.Abs(scale.z), Mathf.Abs(scale.x), Mathf.Abs(scale.y)));
            ModLog.Info($"Western Merchant FX target-anchor target={target.name} position={position} facing={facing} authoredFacing={authoredFacing} rootScale={scale}");
            return pose;
        }

        static WesternMerchantCascade Create(string system, CrowFxPose pose,
            Func<CrowFxPose> followSampler, int layer, int order, float late, bool automatic)
        {
            if (!LilyPlugin.AttackFx) return null;
            try { return WesternMerchantCascade.Create(system, pose, followSampler, layer, order, late, automatic); }
            catch (Exception error)
            {
                ModLog.Error("Western Merchant source FX failed system=" + system + ": " + error);
                return null;
            }
        }
    }
}
