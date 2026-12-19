using System;using System.Reflection;using HarmonyLib;using UnityEngine;
namespace LilyMod{
 internal static class MimicHooks{
  static Harmony hooks;static readonly MethodInfo canDamage=AccessTools.Method(typeof(HeroController),"CanTakeDamage");
  internal static bool Installed=>hooks!=null;
  internal static void Install(){if(hooks!=null)return;var h=new Harmony("lily.mimic-counter");try{
   h.Patch(AccessTools.Method(typeof(HeroController),"TakeDamage",new[]{typeof(GameObject),typeof(GlobalEnums.CollisionSide),typeof(int),typeof(int)}),prefix:new HarmonyMethod(typeof(MimicHooks),nameof(Damage)){priority=Priority.First});
   foreach(var n in new[]{"CanJump","CanDoubleJump","CanDash","CanWallJump","CanSuperDash","CanFocus"}){var m=AccessTools.Method(typeof(HeroController),n);if(m!=null)h.Patch(m,prefix:new HarmonyMethod(typeof(MimicHooks),nameof(InputGate)));}
   h.Patch(AccessTools.Method(typeof(LilyActor),"UpdateTargetAnimation"),prefix:new HarmonyMethod(typeof(MimicHooks),nameof(PoseGate)));
   h.Patch(AccessTools.Method(typeof(LilyActor),"SampleKnightPose"),postfix:new HarmonyMethod(typeof(MimicHooks),nameof(SamplePose)));hooks=h;
  }catch(Exception e){h.UnpatchSelf();ModLog.Error("Mimic hooks unavailable: "+e);}}
  static bool InputGate(ref bool __result){var c=MimicCombat.Current;if(c==null||!c.LocksLily)return true;__result=false;return false;}
  static bool PoseGate(LilyActor __instance)=>MimicCombat.Current==null||!MimicCombat.Current.LocksLily||MimicCombat.Current.Owner!=__instance;
  static void SamplePose(LilyActor __instance){var c=MimicCombat.Current;if(c!=null&&c.LocksLily&&c.Owner==__instance)__instance.SampleHeadlessPose(c.Age);}
  static bool Damage(HeroController __instance,GameObject __0,GlobalEnums.CollisionSide __1,int __2,int __3){var c=MimicCombat.Current;if(c==null||!c.Busy||__2<=0||Time.timeScale<=0)return true;if(__3!=1){c.CancelCast();return true;}if(canDamage==null||!(bool)canDamage.Invoke(__instance,null))return true;var mode=AccessTools.Field(typeof(HeroController),"damageMode");if(mode!=null&&Convert.ToInt32(mode.GetValue(__instance))==1)return true;if(c.SuccessProtection)return false;return !c.Block();}
  internal static void Release(){MimicCombat.Current?.CancelCast();hooks?.UnpatchSelf();hooks=null;}
 }
}
