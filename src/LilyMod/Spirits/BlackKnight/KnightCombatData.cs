using System;

namespace LilyMod
{
    /// <summary>Lv3 s5000 summoner command rules, exported from the installed EL pak.
    /// Values use the command's source timeline, in seconds. Evidence and unverified
    /// inherited defaults are recorded in outputs/knight-feel-20261126/native-rules.
    /// These are Lily's command locks; spirit damage windows are a separate timeline.</summary>
    internal static class KnightCombatData
    {
        public const float BufferTTL = .25f;
        // No serialized playback-rate override was found in the s5000 command chain.
        // Native constructor defaults have not been measured: 1 is the host baseline.
        public const float SpiritPlaybackRate = 1f;
        public const bool RemoveIfNotStartable = false;

        static readonly float[] GroundAttackLock = { .37f, .27f, .38f, .40f, .70f };
        static readonly float[] AirAttackLock = { .37f, .27f, .38f, .40f, .52f };
        static readonly float[] AllInputLock = { .34f, .24f, .35f, .37f, .52f };
        static readonly float[] AirMoveAndGravityLock = { .44f, .34f, .45f, .50f, .62f };
        static readonly string[] InPlaceAnimations =
        {
            "ATTACKS/summon_DEFAULT_A", "ATTACKS/summon_DEFAULT_B",
            "ATTACKS/summon_DEFAULT_A", "ATTACKS/summon_DEFAULT_B",
            "ATTACKS/summon_DEFAULT_C_start"
        };
        static readonly string[] ForwardAnimations =
        {
            "ATTACKS/attack_DEFAULT_A", "ATTACKS/attack_DEFAULT_B",
            "ATTACKS/attack_DEFAULT_A", "ATTACKS/attack_DEFAULT_B",
            "ATTACKS/summon_DEFAULT_C_start"
        };
        static readonly string[] AirAnimations =
        {
            "ATTACKS/summon_air_DEFAULT_A", "ATTACKS/summon_air_DEFAULT_B",
            "ATTACKS/summon_air_DEFAULT_A", "ATTACKS/summon_air_DEFAULT_B",
            "ATTACKS/summon_air_DEFAULT_C"
        };

        public static KnightCombatProfile Get(bool air, bool forward, int idx)
        {
            idx = Index(idx);
            // Ground StateLockMove (hits 1-4) / LockMoveInput (hit 5) is 0..0.
            // Native StateTimeline never expires To<=0 entries. Command End
            // removes every active entry, so these remain until the action ends
            // or is overridden. The host uses the source animation/sequence
            // duration; attack, jump and dodge keep their separate cutoffs.
            float moveLock = air ? AirMoveAndGravityLock[idx] : GetGroundAnimationDuration(forward, idx);
            return new KnightCombatProfile((air ? AirAttackLock : GroundAttackLock)[idx],
                moveLock, AllInputLock[idx], 0f);
        }

        public static string LilyAnimation(bool air, bool forward, int idx)
            => (air ? AirAnimations : forward ? ForwardAnimations : InPlaceAnimations)[Index(idx)];

        public static float LilyAnimationStartTime(bool air, bool forward, int idx)
        {
            idx = Index(idx);
            return !air && forward && (idx == 1 || idx == 3) ? .06f : 0f;
        }

        // Ground hit 5 is a three-part sequence. EndTime on loop is a source
        // animation segment duration, never an extra lock or combo cooldown.
        public static string LilyLoopAnimation(bool air, bool forward, int idx)
            => !air && Index(idx) == 4 ? "ATTACKS/summon_DEFAULT_C_loop" : null;
        public static float LilyLoopDuration(bool air, bool forward, int idx)
            => !air && Index(idx) == 4 ? (forward ? .2f : .3f) : 0f;
        public static string LilyReleaseAnimation(bool air, bool forward, int idx)
            => !air && Index(idx) == 4 ? (forward ? "ATTACKS/attack_DEFAULT_C" :
                "ATTACKS/summon_DEFAULT_C_release") : null;
        public static float LilyAnimationEndTime(bool air, bool forward, int idx)
            => air && Index(idx) == 4 ? .55f : 0f;
        public static float GetGroundAnimationDuration(bool forward, int idx)
        {
            idx = Index(idx);
            if (idx == 4) return 1.3f; // start + source loop cap + release.
            return forward ? .76666665f - ((idx == 1 || idx == 3) ? .06f : 0f) : .8333333f;
        }

        public static float GetGravityDuration(bool air, bool forward, int idx)
            => air ? AirMoveAndGravityLock[Index(idx)] : 0f;
        public static float GetGravityDuration(int idx)
            => AirMoveAndGravityLock[Index(idx)];

        // Explicit additive movement in Lily's Forward CACSummonEntry. Source
        // UE velocity units; convert once at the caller's existing UE/world scale.
        // These values exclude animation root motion and the spirit's DashDistance.
        public static float GetMoveStart(bool air, bool forward, int idx)
        {
            idx = Index(idx);
            return air || !forward || idx == 0 ? 0f : idx == 4 ? .35f : .05f;
        }
        public static float GetMoveDuration(bool air, bool forward, int idx)
        {
            idx = Index(idx);
            return air || !forward || idx == 0 ? 0f : idx == 4 ? .10f : .05f;
        }
        public static float GetMoveSpeed(bool air, bool forward, int idx)
        {
            idx = Index(idx);
            return air || !forward || idx == 0 ? 0f : (idx == 1 || idx == 3) ? 800f : 600f;
        }

        public static float EvaluateMoveCurve(float normalizedTime)
        {
            float t = Math.Max(0f, Math.Min(1f, normalizedTime));
            float t2 = t * t, t3 = t2 * t;
            // Curve_CA_EaseIn_A, RCIM_Cubic / RCTWM_WeightedNone.
            return (2f * t3 - 3f * t2 + 1f) +
                (-.005083097f) * (t3 - 2f * t2 + t) +
                (-3.2597826f) * (t3 - t2);
        }

        static int Index(int idx)
        {
            if (idx < 0 || idx >= 5) throw new ArgumentOutOfRangeException(nameof(idx));
            return idx;
        }
    }
}
