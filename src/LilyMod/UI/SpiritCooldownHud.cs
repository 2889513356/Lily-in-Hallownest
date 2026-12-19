using System;

namespace LilyMod
{
    // Presentation only: never admits/rejects a cast or advances the gameplay clock.
    public struct SpiritCooldownFrame
    {
        public bool Cooling, Exhausted, Completing;
        public float Progress, CastAge, ReadyAge;
    }
    public static class SpiritCooldownHud
    {
        public static SpiritCooldownFrame Sample(float now,float started,float readyAt,float left,float duration,int uses)
        {
            bool valid=!float.IsNaN(started) && !float.IsInfinity(started) && duration>0f;
            bool cooling=valid && left>0f;
            float age=valid?Math.Max(0f,now-started):float.PositiveInfinity;
            float readyAge=valid?now-readyAt:float.PositiveInfinity;
            return new SpiritCooldownFrame {
                Cooling=cooling, Exhausted=uses==0, CastAge=age, ReadyAge=readyAge,
                Progress=valid?Math.Max(0f,Math.Min(1f,1f-left/duration)):1f,
                Completing=valid && !cooling && uses!=0 && readyAge>=0f && readyAge<1f
            };
        }
        // UE MovieScene float channels: exact per-key interpolation and tangents.
        public static float Curve(float time,float[] times,float[] values,int[] modes,float[] arrive,float[] leave)
        {
            if(times.Length==0) return 0f;
            if(time<=times[0])return values[0];
            for(int i=0;i<times.Length-1;i++)
            {
                if(time>=times[i+1])continue;
                float dt=times[i+1]-times[i],u=(time-times[i])/dt;
                if(modes[i]==1)return values[i];
                if(modes[i]!=2)return values[i]+(values[i+1]-values[i])*u;
                float u2=u*u,u3=u2*u;
                return (2*u3-3*u2+1)*values[i]+(u3-2*u2+u)*dt*leave[i]+(-2*u3+3*u2)*values[i+1]+(u3-u2)*dt*arrive[i+1];
            }
            return values[values.Length-1];
        }
    }
}
