using System;
namespace LilyMod {
 internal static class ShadowMotion {
  // User-approved fallback only when native enemy facing is unknown.
  // WarpX is negative: facing toward Lily places the summon beyond the target.
  public static float FallbackTargetFacing(float heroX,float targetX,float heroFacing) {
   float delta=targetX-heroX;
   if(Math.Abs(delta)>.0001f)return delta>0?-1f:1f;
   return heroFacing<0?1f:-1f;
  }
  // Unweighted cubic Hermite keys exported from the original CurveFloat assets.
  public static float Sample(float[] keys,float time) {
   if(keys==null || keys.Length<8 || keys.Length%4!=0)throw new ArgumentException("Invalid curve");
   if(time<=keys[0])return keys[1];
   int last=keys.Length-4;if(time>=keys[last])return keys[last+1];
   for(int i=0;i<last;i+=4) {
    float a=keys[i],b=keys[i+4];if(time>b)continue;
    float d=b-a,u=(time-a)/d,u2=u*u,u3=u2*u;
    return (2*u3-3*u2+1)*keys[i+1]+(u3-2*u2+u)*d*keys[i+3]+(-2*u3+3*u2)*keys[i+5]+(u3-u2)*d*keys[i+6];
   }
   return keys[last+1];
  }
  // Exact integral avoids frame-rate-dependent displacement. Caller explicitly supplies
  // phase end: a cooked To=0 must never be treated as a zero-length movement.
  public static float Integrate(float[] keys,float from,float to) {
   if(to<=from)return 0;
   if(keys==null || keys.Length<8 || keys.Length%4!=0)throw new ArgumentException("Invalid curve");
   float result=0;int last=keys.Length-4;
   if(from<keys[0])result+=(Math.Min(to,keys[0])-from)*keys[1];
   for(int i=0;i<last;i+=4) {
    float a=keys[i],b=keys[i+4],lo=Math.Max(from,a),hi=Math.Min(to,b);
    if(hi<=lo)continue;float d=b-a;
    result+=d*(Primitive(keys,i,(hi-a)/d,d)-Primitive(keys,i,(lo-a)/d,d));
   }
   if(to>keys[last])result+=(to-Math.Max(from,keys[last]))*keys[last+1];
   return result;
  }
  static float Primitive(float[] k,int i,float u,float d) {
   float u2=u*u,u3=u2*u,u4=u3*u;
   return (.5f*u4-u3+u)*k[i+1]+(.25f*u4-2f/3f*u3+.5f*u2)*d*k[i+3]+(-.5f*u4+u3)*k[i+5]+(.25f*u4-u3/3f)*d*k[i+6];
  }
  public static float PhaseDistance(ShadowData.Move m,float age,float end) {
   if(end<=m.From || age<=m.From)return 0;
   float span=end-m.From,u=Math.Min(1,(age-m.From)/span);
   return Integrate(m.Curve,0,u)*span;
  }
  // End clock includes warp + command duration. A source notify is animation-local.
  public static float EffectLateness(float now,float castEnd,float commandDuration,float animationStart,float notifyTime) {
   float due=castEnd-commandDuration+notifyTime-animationStart;
   return Math.Max(0,now-due);
  }
  public static bool InHitWindow(float commandAge) => commandAge>=ShadowData.HitFrom && commandAge<ShadowData.HitTo;
 }
}
