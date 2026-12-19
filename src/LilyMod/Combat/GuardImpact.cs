using UnityEngine;

namespace LilyMod
{
    // Both guards enter the counter one frame after contact. The first
    // 100 ms of animation play at one fifth speed, with no extra pose hold.
    internal sealed class GuardImpact : MonoBehaviour
    {
        const double Duration = 0.5;
        const float WorldSpeed = 0.2f;
        TimeManager.TimeControlInstance control;
        GuardFlash flash;
        double until;
        int contactFrame = -1;

        internal bool ContactFrame => contactFrame == Time.frameCount;

        internal void Begin(LilyActor owner, MeshRenderer reference, int face, float unit)
        {
            if (control != null || Paused()) return;
            contactFrame = Time.frameCount;
            until = Time.realtimeSinceStartupAsDouble + Duration;
            control = TimeManager.CreateTimeControl(WorldSpeed, TimeManager.TimeControlInstance.Type.MinValue);
            enabled = true;
            if (!LilyPlugin.AttackFx || reference == null) return;

            // The flash belongs to the guarded player, not the moving spirit.
            GerrodCameraShake.Play(false, unit);
            if (flash == null) flash = new GuardFlash();
            flash.Play(owner.SpiritSkeletonOrigin + Vector3.up * (65f * unit), reference, face, unit);
        }

        static bool Paused()
        {
            var gm = GameManager.UnsafeInstance;
            return Time.timeScale <= 0f || (gm != null && gm.isPaused) ||
                   (SpiritMenu.Instance != null && SpiritMenu.Instance.Open);
        }

        void Update()
        {
            if (Paused()) return;
            if (control != null && Time.realtimeSinceStartupAsDouble >= until) ReleaseSpeed();
            if (flash != null) flash.Tick();
            if (control == null && (flash == null || !flash.Visible)) enabled = false;
        }

        internal void Cancel()
        {
            contactFrame = -1;
            flash?.Hide();
            // A menu may have saved the slow rate before pausing Unity. Wait
            // for it to restore that value before recomputing the host rate.
            until = 0;
            if (control != null && Paused()) return;
            enabled = false;
        }

        void ReleaseSpeed()
        {
            var token = control;
            control = null;
            token?.Release();
        }

        void OnDisable()
        {
            contactFrame = -1;
            flash?.Hide();
            ReleaseSpeed();
        }

        void OnDestroy() => flash?.Dispose();
    }
}
