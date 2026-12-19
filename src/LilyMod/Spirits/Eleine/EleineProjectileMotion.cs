using System;
namespace LilyMod
{
    // Source: AbilityHitbox_s5040_AttackA_Projectile and AttackC_Projectile.
    // World-distance fit: five original-video projectiles give .02069-.02136
    // host/source units after Lily-height + PTS/camera calibration. This is a
    // cross-game distance adapter, independent of WitchFx's retained head size.
    internal static class EleineProjectileMotion
    {
        internal const float UnitsPerSourceUnit = .021f;
        internal const float SearchRange = 2000f * UnitsPerSourceUnit;
        // Zenith UHomingComponent ctor + Launch: InitialAngularSpeed=100,
        // AngularAcceleration=0, MaxAngularSpeed=0. The asset's 200 is the
        // straight-to-target threshold, not the ordinary angular speed.
        internal const float AngularSpeed = 100f;
        internal const float StraightToTargetAngularSpeed = 200f;
        // AAbility::Tick RVA 0xCBEE00 uses MaxExecutionTime when runtime
        // override=0 (all A/B/C containers). OnStop deactivates the trail.
        internal static float SourceMaxExecutionTime(int stage) => stage == 2 ? .6f : .8f;
        internal static float Lifetime(int stage) => SourceMaxExecutionTime(stage);
        internal static float InitialSpeed(int stage) => (stage == 2 ? 1500f : 10f) * UnitsPerSourceUnit;
        internal static float Acceleration(int stage) => (stage == 2 ? 0f : 2500f) * UnitsPerSourceUnit;
        internal static float MaxSpeed(int stage) => (stage == 2 ? 3000f : 4000f) * UnitsPerSourceUnit;

        // Host feet-to-core calibration from the two original-video A casts.
        // Relative B/C offsets match both cooked containers and the video. C is
        // +50 high relative to A; adding a second CA_C +50 double-counts it.
        internal static void SpawnOffset(int stage, out float forward, out float up)
        {
            forward=2.44f+(stage==1?60f:stage==2?20f:0f)*UnitsPerSourceUnit;
            up=2.40f+(stage==1?30f:stage==2?50f:0f)*UnitsPerSourceUnit;
        }

        // Shipping native tick RVA 0xCC0BC0: update/clamp speed first, then
        // multiply the new speed by dt. Preserve its semi-implicit Euler step.
        internal static float Advance(int stage, ref float speed, float dt)
        {
            if (dt <= 0f) return 0f;
            float acceleration = Acceleration(stage), cap = MaxSpeed(stage);
            speed = Math.Max(0f, speed + acceleration * dt);
            if (cap > 0f) speed = Math.Min(cap, speed);
            return speed * dt;
        }

        // Native predicts from CURRENT separation / this tick's UPDATED speed.
        internal static void PredictedSeparation(float dx, float dy, float vx, float vy,
            float currentSpeed, out float aimX, out float aimY)
        {
            float time = currentSpeed > 0f ? (float)Math.Sqrt(dx * dx + dy * dy) / currentSpeed : 0f;
            aimX = dx + vx * time;
            aimY = dy + vy * time;
        }

        // Native FindBetweenVectors -> axis-angle step -> constrain to UE YZ.
        // Its antiparallel fallback rotates out of plane, then projection can
        // preserve the old direction; a 2D MoveTowardsAngle invents a U-turn.
        internal static void Turn(float x, float y, float aimX, float aimY, float dt,
            out float nextX, out float nextY)
        {
            nextX=x; nextY=y;
            float fromLength=(float)Math.Sqrt(x*x+y*y);
            float targetSquared=aimX*aimX+aimY*aimY;
            if(dt<=0 || fromLength<1e-8f)return;
            // Native wanted.SafeNormal uses source-world squared length1e-8.
            // Scale this distance threshold, not quaternion/plane unit vectors.
            if(targetSquared<1e-8f*UnitsPerSourceUnit*UnitsPerSourceUnit)
            { nextX=nextY=0;return; }
            float targetLength=(float)Math.Sqrt(targetSquared);
            x/=fromLength; y/=fromLength;
            float tx=aimX/targetLength,ty=aimY/targetLength;
            float dot=Math.Max(-1f,Math.Min(1f,x*tx+y*ty));
            float axisX=x*ty-y*tx,axisY=0,axisZ=0;
            float w=1+dot;
            if(w<1e-6f) { axisX=0;axisY=-y;axisZ=x;w=0; }
            float qLength=(float)Math.Sqrt(axisX*axisX+axisY*axisY+axisZ*axisZ+w*w);
            if(qLength<1e-8f)return;
            axisX/=qLength;axisY/=qLength;axisZ/=qLength;w/=qLength;
            float angle=2*(float)Math.Acos(Math.Max(-1f,Math.Min(1f,w)));
            float budget=AngularSpeed*((float)Math.PI/180f)*dt;
            if(angle<=budget){nextX=tx;nextY=ty;return;}
            float step=budget;
            // Native SafeNormal normalizes quaternion.xyz independently. Using
            // sqrt(1-w*w) loses precision and exceeds the budget at tiny angles.
            float axisSquared=axisX*axisX+axisY*axisY+axisZ*axisZ;
            if(axisSquared<1e-8f)return;
            float axisLength=(float)Math.Sqrt(axisSquared);
            axisX/=axisLength;axisY/=axisLength;axisZ/=axisLength;
            // Rodrigues on source vector (0,hostX,hostY), then drop depth X.
            float c=(float)Math.Cos(step),sn=(float)Math.Sin(step);
            float ad=axisY*x+axisZ*y;
            float ry=x*c-axisX*y*sn+axisY*ad*(1-c);
            float rz=y*c+axisX*x*sn+axisZ*ad*(1-c);
            float lengthSquared=ry*ry+rz*rz;
            if(lengthSquared<1e-8f){nextX=nextY=0;return;}
            float length=(float)Math.Sqrt(lengthSquared);
            nextX=ry/length;nextY=rz/length;
        }
    }
}
