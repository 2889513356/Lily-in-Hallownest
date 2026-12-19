using System;
namespace LilyMod {
 internal static class DashSparkProfile {
  // Source PS_Dodge10: 40/s. User 2026-11-09 23:53 requests two more sparks.
  // Host density fit: 62.5/s gives 11 instead of 9 per .275s dash
  // across the full initial jitter range. Cutoff and delay remain unchanged.
  internal const float Delay=.10f, Rate=62.5f, MaxEmission=.50f;
  internal const float InitialJitter=.0125f;
  // User 2026-11-09: make successive flashes readable without reducing count.
  // Host fit: schedule peak times independently of birth; do not stretch curves.
  internal const float FlashPeakInterval=.025f;
  internal static float FlashStart(float birth,float life,float previousPeak) {
   return Math.Max(birth,previousPeak+FlashPeakInterval-life*PeakFraction);
  }
  // User finding 2026-11-09, checked against the 60FPS EL recording:
  // individual sparks are visible only 2-9 frames (0.03-0.15s), and the emitter
  // follows the dash, so short-lived sparks light up successively along the path.
  // The previous one-second lifetime lit the whole trail at once and destroyed that
  // forward progression. These are host-side fits, not decoded UE lifetimes.
  // User 2026-11-10 00:03: enlarge the whole particle by 15% from .7.
  // Rays, halo and appended gold dot scale together; other effects unchanged.
  internal const float SizeMultiplier=.805f;
  // User 2026-11-09 16:38: restore the earlier source lifetime; one second was far too long.
  internal const float MinLife=.22f, MaxLife=.44f;
  // User 2026-11-09 16:57: the 35%-cutoff version vanished before it could be read.
  // Re-checked the EL contact sheet: yellow sparks keep appearing at different spots
  // from frame 28 to 49 (~0.35s). Keep the fast snap-on, then hold a clearly visible
  // cross, then a short fade. Peak 15% of life, hold to 65%, fade over the last 35%.
  internal const float PeakFraction=.15f;
  internal const float HoldEnd=.65f;   // cross holds to 65%, then collapses into a gold dot
  internal const float TravelWindow=.275f;  // typical dash duration, for birth-point advance
  internal const float RiseFraction=51f/127f;
  internal const int Capacity=64;
  internal static float BirthInterval(float random) { return 1f/Rate; }
  // Active LOD GPU QuantizedMiscSamples.R / 255, normalized to its peak.
  // Only the rise/peak silhouette is reused here; the source tail is not UE-accurate.
  static readonly float[] SizeSamples={
   .4f,.4f,.4f,.4f,.4f,.4f,.4f,.4f,.4f,.4f,.4f,.4f,.4f,.4f,.4f,.4f,
   .4f,.4f,.4f,.4f,.4f,.4f,.4f,.4f,.4f,.4f,.4f,.4f,.4f,.4f,.4f,.4f,
   .4f,.4f,.4f,.4f,.4f,.4f,.4f,.4156863f,.4509804f,.4980392f,.5529412f,.6196078f,.6862745f,.7568627f,
   .8235294f,.8823529f,.9333333f,.9725490f,.9960784f,1f,.9803922f,.9450980f,.8941176f,.8313725f,.7647059f,.6941176f,.6235294f,.5529412f,.4941176f,.4470588f,.4117647f,.4f,
   .3921569f,.3843137f,.3803922f,.3725490f,.3686275f,.3607843f,.3529412f,.3490196f,.3411765f,.3372549f,.3294118f,.3254902f,.3176471f,.3098039f,.3058824f,.2980392f,
   .2941176f,.2862745f,.2784314f,.2745098f,.2666667f,.2627451f,.2549020f,.2470588f,.2431373f,.2352941f,.2313725f,.2235294f,.2156863f,.2117647f,.2039216f,.2f,
   .1921569f,.1843137f,.1803922f,.1725490f,.1686275f,.1607843f,.1529412f,.1490196f,.1411765f,.1372549f,.1294118f,.1215686f,.1176471f,.1098039f,.1058824f,.0980392f,
   .0901961f,.0862745f,.0784314f,.0745098f,.0666667f,.0588235f,.0549020f,.0470588f,.0431373f,.0352941f,.0274510f,.0235294f,.0156863f,.0117647f,.0039216f,0f};
  internal static float Smooth(float v) { v=Math.Max(0,Math.Min(1,v));return v*v*(3-2*v); }
  static void Shape(float u,out float size,out float flare) {
   u=Math.Max(0,Math.Min(1,u));
   float index=u*(SizeSamples.Length-1);int i=(int)index;float f=index-i;
   if(i>=SizeSamples.Length-1){size=SizeSamples[SizeSamples.Length-1];flare=0;return;}
   size=SizeSamples[i]+(SizeSamples[i+1]-SizeSamples[i])*f;
   flare=Math.Max(0,(size-.4f)/.6f);
  }
  // User 2026-11-09 22:57: APPEND the gold point after the original lifetime.
  // Do not stretch the initial rise/hold or steal their time for a dot phase.
  // User 2026-11-09 23:16: gold-dot tail .80s; original flash unchanged.
  // Host fit: preserve hold/fade ratio 1:2; appended after original life.
  internal const float DotTail=.80f, DotHold=DotTail/3f;
  internal static float TotalLife(float life) {return life+DotTail;}
  internal static void EvaluateAge(float age,float life,out float size,out float light) {
   float t=age/life;
   if(age<0||age>=TotalLife(life)) {size=0;light=0;return;}
   if(t<=PeakFraction) {
    float flare;Shape(t/PeakFraction*RiseFraction,out size,out flare);
    light=.32f+.68f*flare;
   } else if(t<=HoldEnd) {
    float v=(t-PeakFraction)/(HoldEnd-PeakFraction);
    size=1f-.22f*v;light=1f-.12f*v;
   } else if(t<1f) {
    // Collapse during the existing tail, but keep enough energy for the dot.
    float v=Smooth((t-HoldEnd)/(1-HoldEnd));
    size=.78f-.26f*v;light=.88f-.16f*v;
   } else if(age<life+DotHold) {
    size=.52f;light=.72f;
   } else {
    float v=Smooth((age-life-DotHold)/(DotTail-DotHold));
    size=.52f-.12f*v;light=.72f*(1-v);
   }
  }
  // Pure gold begins at the end of the ORIGINAL life and survives in DotTail.
  internal static float DotWeight(float age,float life) {
   float t=age/life;
   if(t<=HoldEnd)return 0;
   return Smooth((t-HoldEnd)/(1-HoldEnd));
  }
  // Audited normalized form; delegates to production so profile.csv is the real age curve.
  internal static void Evaluate(float t,out float size,out float light) { EvaluateAge(t*MinLife,MinLife,out size,out light); }
 }
}
