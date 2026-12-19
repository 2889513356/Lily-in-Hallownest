using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
namespace LilyMod {
 public partial class LilyActor {
  static bool landingPatched,landingPatchFailed;
  static MethodInfo landingReset,landingCancelEffects;
  static FieldInfo landingRumble,landingVibration;
  void InstallLanding() {
   if(landingPatched||landingPatchFailed)return;
   var h=new Harmony("com.lilymod.no-hard-landing");var type=Obj().GetType();
   try {
    var fall=AccessTools.Method(type,"FallCheck",Type.EmptyTypes);
    var should=AccessTools.Method(type,"ShouldHardLand");
    var force=AccessTools.Method(type,"ForceHardLanding",Type.EmptyTypes);
    var hard=AccessTools.Method(type,"DoHardLanding",Type.EmptyTypes);
    var rumble=AccessTools.Method(type,"StartFallRumble",Type.EmptyTypes);
    landingReset=AccessTools.Method(type,"ResetHardLandingTimer",Type.EmptyTypes);
    landingCancelEffects=AccessTools.Method(type,"CancelFallEffects",Type.EmptyTypes);
    landingRumble=Field(type,"fallRumble");landingVibration=Field(type,"vibrationCtrl");
    var soft=landingVibration==null?null:AccessTools.Method(landingVibration.FieldType,"PlaySoftLand",Type.EmptyTypes);
    if(fall==null||should==null||force==null||hard==null||rumble==null||landingReset==null||landingCancelEffects==null||landingRumble==null||soft==null)
     throw new MissingMethodException("Verified landing hooks unavailable");
    h.Patch(fall,transpiler:new HarmonyMethod(typeof(LilyActor),nameof(LandingFallTranspiler)));
    h.Patch(should,prefix:new HarmonyMethod(typeof(LilyActor),nameof(LandingShouldPrefix)));
    h.Patch(force,prefix:new HarmonyMethod(typeof(LilyActor),nameof(LandingHardPrefix)));
    h.Patch(hard,prefix:new HarmonyMethod(typeof(LilyActor),nameof(LandingHardPrefix)));
    h.Patch(rumble,prefix:new HarmonyMethod(typeof(LilyActor),nameof(LandingRumblePrefix)));
    h.Patch(soft,prefix:new HarmonyMethod(typeof(LilyActor),nameof(LandingSoftVibrationPrefix)));
    landingPatched=true;
    ClearNativeHardLanding();
    ModLog.Info("Lily landing installed: no height-triggered hard landing, fall rumble or landing vibration; normal ground collision preserved.");
   } catch(Exception e) {
    h.UnpatchSelf();landingPatched=false;landingPatchFailed=true;
    ModLog.Warn("Lily landing hooks not installed: "+e);
   }
  }
  // Filter only the long-fall threshold, never gravity, velocity or the ground reset.
  // Infinity disables this branch at every height; it is not a larger finite limit.
  public static IEnumerable<CodeInstruction> LandingFallTranspiler(IEnumerable<CodeInstruction> instructions) {
   var code=new List<CodeInstruction>(instructions);int count=0;
   var filter=AccessTools.Method(typeof(LilyActor),nameof(LandingFallThreshold));
   for(int i=0;i<code.Count;i++) {
    var c=code[i];
    if(c.opcode==OpCodes.Ldfld && c.operand is FieldInfo f && f.DeclaringType.Name=="HeroController" && f.Name=="BIG_FALL_TIME") {
     code.Insert(i+1,new CodeInstruction(OpCodes.Ldarg_0));
     code.Insert(i+2,new CodeInstruction(OpCodes.Call,filter));count++;i+=2;
    }
   }
   if(count!=1)throw new InvalidOperationException("Expected one FallCheck.BIG_FALL_TIME read, got "+count);
   return code;
  }
  public static float LandingFallThreshold(float original,object hero) {
   return DodgeOwner(hero)==null?original:float.PositiveInfinity;
  }
  void ClearNativeHardLanding() {
   var hero=Obj();
   landingReset.Invoke(hero,null);
   if((bool)landingRumble.GetValue(hero))landingCancelEffects.Invoke(hero,null);
  }
  public static bool LandingShouldPrefix(object __instance,ref bool __result) {
   var a=DodgeOwner(__instance);if(a==null)return true;
   a.ClearNativeHardLanding();__result=false;return false;
  }
  public static bool LandingHardPrefix(object __instance) {
   var a=DodgeOwner(__instance);if(a==null)return true;
   a.ClearNativeHardLanding();return false;
  }
  public static bool LandingRumblePrefix(object __instance) {
   return DodgeOwner(__instance)==null;
  }
  public static bool LandingSoftVibrationPrefix(object __instance) {
   var a=Instance;
   return a==null||!a.isActiveAndEnabled||!ReferenceEquals(landingVibration.GetValue(a.Obj()),__instance);
  }
 }
}
