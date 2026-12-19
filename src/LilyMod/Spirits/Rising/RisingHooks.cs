using System;using HarmonyLib;using UnityEngine;
namespace LilyMod{
 internal static class RisingHooks{
  static Harmony hooks;static readonly System.Reflection.MethodInfo canDamage=AccessTools.Method(typeof(HeroController),"CanTakeDamage");
  internal static void Install(){if(hooks!=null)return;var h=new Harmony("lily.rising-warrior");try{
   foreach(var name in new[]{"CanJump","CanDoubleJump","CanDash","CanWallJump","CanSuperDash","CanFocus"}){var method=AccessTools.Method(typeof(HeroController),name);if(method!=null)h.Patch(method,prefix:new HarmonyMethod(typeof(RisingHooks),nameof(Gate)));}
   h.Patch(AccessTools.Method(typeof(HeroController),"TakeDamage",new[]{typeof(GameObject),typeof(GlobalEnums.CollisionSide),typeof(int),typeof(int)}),prefix:new HarmonyMethod(typeof(RisingHooks),nameof(Damage)){priority=Priority.First});
   h.Patch(AccessTools.Method(typeof(LilyActor),"UpdateTargetAnimation"),prefix:new HarmonyMethod(typeof(RisingHooks),nameof(PoseGate)));h.Patch(AccessTools.Method(typeof(LilyActor),"SampleKnightPose"),postfix:new HarmonyMethod(typeof(RisingHooks),nameof(Sample)));hooks=h;
  }catch(Exception e){h.UnpatchSelf();ModLog.Error("Rising warrior hooks unavailable: "+e);}}
  static bool Gate(ref bool __result){var a=RisingCombat.Current;if(a==null||!a.LocksLily)return true;__result=false;return false;}
  static bool Damage(HeroController __instance,int __2,int __3){var a=RisingCombat.Current;if(a==null||!a.LocksLily||a.Owner==null||a.Owner.SpiritUnavailable||a.Owner.SpiritSummonSuspended||__2<=0||Time.timeScale<=0||canDamage==null||!(bool)canDamage.Invoke(__instance,null))return true;if(__3!=1){a.CancelCast();return true;}return false;}
  static bool PoseGate(LilyActor __instance){var a=RisingCombat.Current;return a==null||!a.LocksLily||a.Owner!=__instance;}
  static void Sample(LilyActor __instance){var a=RisingCombat.Current;if(a!=null&&a.LocksLily&&a.Owner==__instance)__instance.SampleRisingPose(a.Age);}
  internal static void Release(){RisingCombat.Current?.CancelCast();hooks?.UnpatchSelf();hooks=null;}
 }
 public partial class LilyActor{
  Spine.Animation risingPose;Spine.Skeleton risingMotionPose;int risingFace;
  internal void BeginRisingPose(int face){risingFace=face;risingPose=_data?.FindAnimation("ATTACKS/attack_DEFAULT_B");if(risingPose==null||_state==null)return;var t=_state.SetAnimation(0,risingPose,false);t.AnimationStart=0;t.AnimationEnd=.7f;t.MixDuration=.1f;t.TrackTime=0;_curAnim=risingPose.Name;_curLoop=false;}
  internal void SampleRisingPose(float age){if(risingPose==null||_state==null)return;var t=_state.GetCurrent(0);if(t==null||t.Animation!=risingPose)return;t.TrackTime=Mathf.Min(age,risingPose.Duration);t.MixTime=Mathf.Min(.1f,age);_curAnim=risingPose.Name;_curLoop=false;_faceSign=-risingFace;}
  internal Vector2 RisingRootAt(float age,int face){
   var clip=_data?.FindAnimation("ATTACKS/attack_DEFAULT_B");if(clip==null)return Vector2.zero;
   if(risingMotionPose==null)risingMotionPose=new Spine.Skeleton(_data);risingMotionPose.SetToSetupPose();
   clip.Apply(risingMotionPose,0,Mathf.Min(clip.Duration,Mathf.Max(0,age)),false,null,1,Spine.MixBlend.Setup,Spine.MixDirection.In);
   var root=risingMotionPose.FindBone("root");return root==null?Vector2.zero:new Vector2(-face*root.X,root.Y)*(SpiritSkeletonUnit/1.196f);
  }
  internal void EndRisingPose(){risingPose=null;}
 }
}
