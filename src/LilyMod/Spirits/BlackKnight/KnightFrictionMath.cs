using System;
namespace LilyMod {
internal static class KnightFrictionMath {
    internal const int PerCue = 52;
    internal static float Birth(float cue, int index) => cue + (index + .5f) / KnightFrictionData.Rate;
    internal static float Sample(float[] data, int channels, int channel, float age) {
        float q=Math.Max(0f,Math.Min(1f,age))*(data.Length/channels-1);
        int i=(int)q,j=Math.Min(i+1,data.Length/channels-1);
        return data[i*channels+channel]+(data[j*channels+channel]-data[i*channels+channel])*(q-i);
    }
    // Exact linear-drag integration: dv/dt = acceleration - drag * velocity.
    internal static float Travel(float velocity,float acceleration,float drag,float age) {
        if(drag<1e-5f)return velocity*age+.5f*acceleration*age*age;
        float integral=(1f-(float)Math.Exp(-drag*age))/drag;
        return velocity*integral+acceleration/drag*(age-integral);
    }
    internal static float Velocity(float velocity,float acceleration,float drag,float age) {
        if(drag<1e-5f)return velocity+acceleration*age;
        float e=(float)Math.Exp(-drag*age);return velocity*e+acceleration/drag*(1f-e);
    }
}
}
