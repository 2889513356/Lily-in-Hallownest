namespace LilyMod
{
    // CAS_PileAttack, CA_s5050_PileAttack and CA_s5050_PileAttackGround[_Lv2/_Lv3].
    // Scaled game time drives the move, including invoker-side half-second landing recovery.
    internal sealed class LilyPoundTimeline
    {
        internal enum Phase { Idle, Charge, Dive, Land }
        internal const double ChargeTime = 0.233, LandLock = 0.5;
        internal const double InputBufferTime = 0.2;
        // Keep the wind-up intact: at constant dive speed, only time spent falling scales with height.
        const double FallHeightFactor = 0.70;
        internal const double Level2At = ChargeTime + (0.43 - ChargeTime) * FallHeightFactor;
        internal const double Level3At = ChargeTime + (0.52 - ChargeTime) * FallHeightFactor;
        internal const double ImpactStart = 0.04, ImpactEnd = 0.24;
        internal const double MaxDiveTime = 6.0; // Host escape hatch for a missing floor/scene transition.
        internal const float SourceDiveSpeed = 2000f, FallRate = 0.3f;
        internal Phase Stage { get; private set; }
        internal bool Active => Stage != Phase.Idle;
        internal int LandLevel { get; private set; }
        double start, executionStart;

        internal double Age(double now) => System.Math.Max(0.0, now - start);
        internal double ExecutionAge(double now) => System.Math.Max(0.0, now - executionStart);
        internal int Level(double now) => Stage == Phase.Land ? LandLevel :
            Active ? LevelAt(ExecutionAge(now)) : 1;
        // CAS_PileAttack.SampleChargeLevel compares the action execution clock.
        internal static int LevelAt(double executionAge) => executionAge >= Level3At ? 3 : executionAge >= Level2At ? 2 : 1;

        internal static float SourceChargeRise(double chargeAge)
        {
            // Integral of Curve_CA_EaseIn_A (the two cubic keys) times the
            // authored +200 source cm/s over the normalized 0.2-second move.
            double u = System.Math.Max(0, System.Math.Min(1, chargeAge / 0.2));
            double u2 = u * u, u3 = u2 * u, u4 = u3 * u;
            double area = 0.5 * u4 - u3 + u
                - 0.005083097 * (0.25 * u4 - (2.0 / 3.0) * u3 + 0.5 * u2)
                - 3.2597826 * (0.25 * u4 - (1.0 / 3.0) * u3);
            return (float)(40 * area);
        }
        internal static float GroundRate(int level) => 0.8f * level;
        internal static float GroundWidth(int level) => 100f * (4f + 0.5f * level);

        internal bool Begin(double now)
        {
            if (Active) return false;
            Stage = Phase.Charge;
            start = executionStart = now;
            LandLevel = 0;
            return true;
        }

        internal bool TryDive(double now)
        {
            if (Stage != Phase.Charge || Age(now) < ChargeTime) return false;
            Stage = Phase.Dive;
            start = now;
            return true;
        }

        internal bool TryLand(double now, bool supported)
        {
            if (Stage != Phase.Dive || !supported) return false;
            LandLevel = Level(now);
            Stage = Phase.Land;
            start = now;
            return true;
        }

        internal bool HasImpact(double now) => Stage == Phase.Land && Age(now) >= ImpactStart && Age(now) < ImpactEnd;
        internal bool Recovered(double now) => Stage == Phase.Land && Age(now) >= LandLock;
        internal bool DiveExpired(double now) => Stage == Phase.Dive && Age(now) >= MaxDiveTime;
        internal void Clear() { Stage = Phase.Idle; LandLevel = 0; }
    }
}
