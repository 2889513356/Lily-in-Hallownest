using System;
namespace LilyMod
{
    // Source curves drive the visual pivot. Full HK collider takes a separate safe route.
    // Curve axis binding and collider clearance timing remain adaptation choices, not recovered UE code.
    internal static class LedgeMotion
    {
        public static bool CanCatch(float verticalSpeed) => verticalSpeed < -0.15f;
        public static float AnimationTime(float age, float movementDuration, float animationDuration)
            => Clamp(age / Math.Max(0.001f, movementDuration)) * animationDuration;
        static float Clamp(float n) => Math.Max(0f, Math.Min(1f, n));
        public static float Duration(LedgeData.Profile p)
            => Math.Max(p.Times[1][p.Times[1].Length - 1], p.Times[2][p.Times[2].Length - 1]);
        public static float Vertical(LedgeData.Profile p, float t) => Clamp(LedgeData.Sample(p, 2, t));
        public static float Horizontal(LedgeData.Profile p, float t) => Clamp(LedgeData.Sample(p, 1, t));
        // High curve's horizontal plateau ends at .1666. Low has no plateau;
        // its clearance allocation is an HK adaptation, not an EL marker.
        public static float ClearanceTime(LedgeData.Profile p) => p.UseIK ? p.Times[1][2] : Duration(p) * 0.3f;
        public static float BodyLift(LedgeData.Profile p, float t)
        {
            float u = Clamp(t / Math.Max(0.001f, ClearanceTime(p)));
            return u * u * (3f - 2f * u);
        }
        public static float BodyTransfer(LedgeData.Profile p, float t)
        {
            float start = Horizontal(p, ClearanceTime(p));
            return Clamp((Horizontal(p, t) - start) / Math.Max(0.001f, 1f - start));
        }
        public static float TotalDuration(LedgeData.Profile p, float animationDuration)
            => Math.Max(Duration(p), animationDuration);
        public static float ClimbAnimationTime(LedgeData.Profile p, float age, float animationDuration)
            => Math.Max(0f, Math.Min(age, animationDuration));
    }
}
