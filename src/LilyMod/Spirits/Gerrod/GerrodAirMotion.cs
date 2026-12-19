using System;
namespace LilyMod {
    // Original CharacterMovement GravityScale=3, acceleration 2940 cm/s^2.
    // Displacement integration keeps the source acceleration independent of
    // the host fixed step. GerrodAirGate supplies the observed release frame.
    internal static class GerrodAirMotion {
        internal const float Acceleration=2940f;
        internal static float Offset(float age,float gate){float t=Math.Max(0,age-gate);return -.5f*Acceleration*t*t;}
        internal static float IntervalVelocity(float from,float to,float gate,float delta){
            if(delta<=0||to<=from)return 0;
            return (Offset(to,gate)-Offset(from,gate))/delta;
        }
    }
    internal sealed class GerrodAirGate {
        internal float ReleasedFrom {get;private set;}=float.PositiveInfinity;
        float applied;
        internal void Reset(){ReleasedFrom=float.PositiveInfinity;applied=0;}
        internal void Tick(float age,float scaledFrameSeconds,float gate){
            if(!float.IsPositiveInfinity(ReleasedFrom)||age+1e-5f<gate)return;
            // EL expires the lock before integrating this frame's movement.
            // Keep the actual scaled frame interval, including slow motion.
            ReleasedFrom=Math.Max(0,age-Math.Max(0,scaledFrameSeconds));
        }
        internal float VelocityTo(float age,float physicsSeconds){
            if(physicsSeconds<=0)return 0;
            float target=GerrodAirMotion.Offset(age,ReleasedFrom);
            // A render update can reveal release after a fixed tick. Carry
            // the unapplied displacement into the next collision-aware step.
            float velocity=(target-applied)/physicsSeconds;applied=target;return velocity;
        }
    }
}
