using UnityEngine;

namespace LilyMod
{
    internal static class WesternMerchantData
    {
        public const string Id = "s2102";
        public const string DisplayName = "西方商人";
        public const int AttackCount = 50;
        public const float Cooldown = 1f;
        // Manual end; the serialized ten-second auto-end field is inactive.
        public const float AttackCooldown = .4f;
        public const float AttackTokenTime = .67f;
        public const float FadeTime = .5f;
        public const float PlayerMovingSpeedSquared = 10f * SourceUnitsToHost * 10f * SourceUnitsToHost;
        public const float SearchRange = 1000f * SourceUnitsToHost;
        public const int DefaultSkillLevel = 5;
        public const float SourceUnitsToHost = .021f;
        public const float AttackCueTime = .5836532f;
        public const float SkeletonScale = .2f * SourceUnitsToHost;
        public const float FollowBlendSpeed = 3f;
        public const float FollowOffsetX = -100f;
        public const float FollowOffsetZ = 150f;
        public const float FollowDepthAmplitude = 50f;
        public const float FollowDepthFrequency = 1f;
        public const float FollowVerticalAmplitude = 25f;
        public const float FollowVerticalFrequency = 5f;
        public const float ProjectileHitRadius = 25f * SourceUnitsToHost;
        // HomingComponent's native default is 100 source units/sec.  The
        // ability assets do not override InitialSpeed, so keep that default
        // instead of deriving it from MaxSpeed.
        public const float ProjectileInitialSpeed = 100f;
        public const float AngularSpeedForStraightToTarget = 1000f;
        public static int TerrainMask
        {
            get
            {
                int layer = LayerMask.NameToLayer("Terrain");
                return 1 << (layer >= 0 ? layer : 8);
            }
        }

        // The six EL upgrade levels select three action/hitbox variants.
        public static readonly float[] AttackFactors = { 1f, 1.2f, 1.4f, 1.6f, 1.8f, 2f };
        public static readonly float[] ProjectileAccelerations = { 3000f, 4000f, 5000f };
        public static readonly float[] ProjectileSpeeds = { 1500f, 2000f, 2500f };
        public static readonly float[] ProjectileTurnSpeeds = { 350f, 260f, 250f };
        public static readonly float[] ProjectileLifetimes = { 1.4f, 1.2f, 1f };

        public static readonly string[] AttackAnimations =
        {
            "s2102_Crow/attack_B",
            "s2102_Crow/attack_B_Lv2",
            "s2102_Crow/attack_B_Lv3"
        };
        public static readonly float[][] ProjectileTimes =
        {
            new[] { .67f },
            new[] { .66f, .68f, .70f },
            new[] { .66f, .68f, .70f, .72f, .74f }
        };
        // EL stores rotations as Unreal Y-axis quaternions. In the host's 2D
        // plane, positive elevation points up; preserve elevation while mirroring X.
        public static readonly float[][] ProjectileSpreadAngles =
        {
            new[] { 0f },
            new[] { -95f, 0f, 95f },
            new[] { 0f, 80f, -80f, -100f, 100f }
        };
        public static readonly float[][] DamageRates =
        {
            new[] { .45f },
            new[] { .18f, .22f, .20f },
            new[] { .15f, .17f, .13f, .16f, .14f }
        };

        public static int ClampLevel(int level) => Mathf.Clamp(level, 1, 6);
        public static int AttackStage(int level) => (ClampLevel(level) + 1) / 2;
        public static float AttackFactor(int level) => AttackFactors[ClampLevel(level) - 1];
        public static string AttackAnimation(int level) => AttackAnimations[AttackStage(level) - 1];
        public static float[] GetProjectileTimes(int level) => ProjectileTimes[AttackStage(level) - 1];
        public static float[] GetProjectileSpreadAngles(int level) => ProjectileSpreadAngles[AttackStage(level) - 1];
        public static float[] GetDamageRates(int level) => DamageRates[AttackStage(level) - 1];
        public static float ProjectileAcceleration(int level) => ProjectileAccelerations[AttackStage(level) - 1] * SourceUnitsToHost;
        public static float ProjectileSpeed(int level) => ProjectileSpeeds[AttackStage(level) - 1] * SourceUnitsToHost;
        public static float ProjectileTurnSpeed(int level) => ProjectileTurnSpeeds[AttackStage(level) - 1];
        public static float ProjectileLifetime(int level) => ProjectileLifetimes[AttackStage(level) - 1];

        public static Vector2 ProjectileDirection(float facing, float elevationDegrees)
        {
            float side = facing < 0f ? -1f : 1f;
            float radians = elevationDegrees * Mathf.Deg2Rad;
            return new Vector2(side * Mathf.Cos(radians), Mathf.Sin(radians)).normalized;
        }

        // LaunchAbilityFromDescription composes Description.Offset *
        // GlobalOffset: rotate the global translation by each shot's cooked
        // spread quaternion, then add its entry translation. LV3 inherits
        // the base Z=-30; LV2 overrides it to zero, with entry 2 adding -30.
        // Return right-facing local host coordinates; the caller mirrors X.
        public static Vector3 ProjectileSpawnOffset(int level, int projectileIndex)
        {
            int stage = AttackStage(level);
            float angle = GetProjectileSpreadAngles(level)[projectileIndex] * Mathf.Deg2Rad;
            float c = Mathf.Cos(angle), s = Mathf.Sin(angle), globalZ = stage == 2 ? 0f : -30f;
            float x = 20f * c - globalZ * s;
            float y = 20f * s + globalZ * c + (stage == 2 && projectileIndex == 2 ? -30f : 0f);
            return new Vector3(x, y, 0f) * SourceUnitsToHost;
        }
    }
}
