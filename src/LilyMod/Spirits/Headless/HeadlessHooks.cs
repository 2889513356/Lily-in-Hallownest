using System;using System.Reflection;using HarmonyLib;using UnityEngine;
namespace LilyMod{
 internal static class HeadlessHooks{
  static Harmony hooks;static readonly MethodInfo canDamage=AccessTools.Method(typeof(HeroController),"CanTakeDamage");
  internal static bool Installed=>hooks!=null;
  internal static void Install(){if(hooks!=null)return;var h=new Harmony("lily.headless-counter");try{
   h.Patch(AccessTools.Method(typeof(HeroController),"TakeDamage",new[]{typeof(GameObject),typeof(GlobalEnums.CollisionSide),typeof(int),typeof(int)}),prefix:new HarmonyMethod(typeof(HeadlessHooks),nameof(Damage)){priority=Priority.First});
   foreach(var n in new[]{"CanJump","CanDoubleJump","CanDash","CanWallJump","CanSuperDash","CanFocus"}){var m=AccessTools.Method(typeof(HeroController),n);if(m!=null)h.Patch(m,prefix:new HarmonyMethod(typeof(HeadlessHooks),nameof(InputGate)));}
   h.Patch(AccessTools.Method(typeof(LilyActor),"UpdateTargetAnimation"),prefix:new HarmonyMethod(typeof(HeadlessHooks),nameof(PoseGate)));
   h.Patch(AccessTools.Method(typeof(LilyActor),"SampleKnightPose"),postfix:new HarmonyMethod(typeof(HeadlessHooks),nameof(SamplePose)));hooks=h;
  }catch(Exception e){h.UnpatchSelf();ModLog.Error("Headless hooks unavailable: "+e);}}
  static bool InputGate(ref bool __result){var c=HeadlessCombat.Current;if(c==null||!c.Busy)return true;__result=false;return false;}
  static bool PoseGate(LilyActor __instance)=>HeadlessCombat.Current==null||!HeadlessCombat.Current.Busy||HeadlessCombat.Current.Owner!=__instance;
  static void SamplePose(LilyActor __instance){var c=HeadlessCombat.Current;if(c!=null&&c.Busy&&c.Owner==__instance)__instance.SampleHeadlessPose(c.Age);}
  static bool Damage(HeroController __instance,GameObject __0,GlobalEnums.CollisionSide __1,int __2,int __3){
   var c=HeadlessCombat.Current;
   if(c==null||!c.Busy||__2<=0||Time.timeScale<=0)return true;
   if(__3!=1){c.CancelCast();return true;}
   if(canDamage==null||!(bool)canDamage.Invoke(__instance,null))return true;
   var mode=AccessTools.Field(typeof(HeroController),"damageMode");
   if(mode!=null&&Convert.ToInt32(mode.GetValue(__instance))==1)return true;
   // HeroBox delivers contact damage again on every physics stay. Keep a
   // successful counter intact until its owned action ends; do not change
   // the host invulnerability state or extend protection beyond this cast.
   if(c.Countering)return false;
   return !c.Block();
  }
  internal static void Release(){HeadlessCombat.Current?.CancelCast();hooks?.UnpatchSelf();hooks=null;}
 }
 public partial class LilyActor{
  Spine.Animation headlessLilyClip;int headlessFace;
  internal void BeginHeadlessPose(int face){headlessFace=face;headlessLilyClip=_data?.FindAnimation("ATTACKS/summon_DEFAULT_A");if(headlessLilyClip==null||_state==null)return;var t=_state.SetAnimation(0,headlessLilyClip,false);t.MixDuration=.1f;t.TrackTime=0;_curAnim=headlessLilyClip.Name;_curLoop=false;}
  internal void SampleHeadlessPose(float age){if(headlessLilyClip==null||_state==null)return;var t=_state.GetCurrent(0);if(t==null||t.Animation!=headlessLilyClip)return;t.TrackTime=Mathf.Min(age,headlessLilyClip.Duration);t.MixTime=Mathf.Min(.1f,age);_curAnim=headlessLilyClip.Name;_curLoop=false;_faceSign=-headlessFace;}
  internal void EndHeadlessPose(){headlessLilyClip=null;}
 }
}
