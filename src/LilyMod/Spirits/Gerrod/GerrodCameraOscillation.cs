using System;
namespace LilyMod {
 internal static class GerrodCameraOscillation {
  internal static float Axis(float age,bool heavy,float phase){
   return Axis(age,heavy,phase,.3f-age);
  }
  // A native single-instance restart extends remaining time, keeping both
  // phase and initial blend age. Restarting during blend-out restores weight.
  internal static float Axis(float age,bool heavy,float phase,float remaining){
   if(age<=0||remaining<=0)return 0;
   float weight=Math.Min(1,Math.Min(age/.1f,remaining/.1f));
   return (heavy?50:5)*(float)Math.Sin(phase+age*(heavy?100:50))*weight;
  }
 }
}
