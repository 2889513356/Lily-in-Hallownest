using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
namespace LilyMod {
 public partial class LilyActor {
  readonly LilyDodgeWindow elDodge=new LilyDodgeWindow();
  int naturalDashFinishDepth;
  static bool dodgePatched,dodgePatchFailed;
  static FieldInfo shadowTimerField;
  static readonly string[] ShadeOnlyFields={"shadowRechargePrefab","sharpShadowPrefab"};
  static LilyActor DodgeOwner(object hero) {
   var a=Instance;
   return a!=null && a.isActiveAndEnabled && ReferenceEquals(a.Obj(),hero)?a:null;
  }
  void InstallDodge() {
   if(dodgePatched||dodgePatchFailed)return;
   var type=Obj().GetType(); var h=new Harmony("com.lilymod.el-dodge");
   try {
    var start=AccessTools.Method(type,"HeroDash",Type.EmptyTypes);
    var damage=AccessTools.Method(type,"TakeDamage");
    var cancel=AccessTools.Method(type,"CancelDash",Type.EmptyTypes);
    var finish=AccessTools.Method(type,"FinishedDashing",Type.EmptyTypes);
    var update=AccessTools.Method(type,"Update",Type.EmptyTypes);
    shadowTimerField=Field(type,"shadowDashTimer");
    if(start==null||damage==null||cancel==null||finish==null||update==null||shadowTimerField==null)
     throw new MissingMethodException("EL dodge requires the verified HeroController hooks");
    h.Patch(damage,prefix:new HarmonyMethod(typeof(LilyActor),nameof(DodgeDamagePrefix)));
    h.Patch(cancel,postfix:new HarmonyMethod(typeof(LilyActor),nameof(DodgeCancelPostfix)));
    h.Patch(finish,prefix:new HarmonyMethod(typeof(LilyActor),nameof(DodgeFinishPrefix)),
     finalizer:new HarmonyMethod(typeof(LilyActor),nameof(DodgeFinishFinalizer)));
    h.Patch(update,prefix:new HarmonyMethod(typeof(LilyActor),nameof(DodgeUpdatePrefix)));
    h.Patch(start,prefix:new HarmonyMethod(typeof(LilyActor),nameof(DodgeStartPrefix)),
     postfix:new HarmonyMethod(typeof(LilyActor),nameof(DodgeStartPostfix)),
     transpiler:new HarmonyMethod(typeof(LilyActor),nameof(DodgeStartTranspiler)));
    dodgePatched=true;
    ModLog.Info("EL dodge installed: every accepted dash, attack window [0,0.34), enemy-body window [0,0.44); Shade Cloak disabled without editing PlayerData.");
   } catch(Exception e) {
    h.UnpatchSelf();dodgePatchFailed=true;elDodge.Cancel();
    ModLog.Warn("EL dodge hooks not installed: "+e);
   }
  }
  public static IEnumerable<CodeInstruction> DodgeStartTranspiler(IEnumerable<CodeInstruction> instructions) {
   var code=new List<CodeInstruction>(instructions);int count=0;
   var filter=AccessTools.Method(typeof(LilyActor),nameof(DodgeAllowNativeShade));
   for(int i=0;i<code.Count;i++) {
    var c=code[i];
    if(c.opcode==OpCodes.Ldfld && c.operand is FieldInfo f && f.DeclaringType.Name=="PlayerData" && f.Name=="hasShadowDash") {
     code.Insert(i+1,new CodeInstruction(OpCodes.Ldarg_0));
     code.Insert(i+2,new CodeInstruction(OpCodes.Call,filter));
     count++;i+=2;
    }
   }
   if(count!=1)throw new InvalidOperationException("Expected exactly one HeroDash.hasShadowDash read, got "+count);
   return code;
  }
  public static bool DodgeAllowNativeShade(bool unlocked,object hero) { return DodgeOwner(hero)==null && unlocked; }
  public static void DodgeStartPrefix(object __instance,bool __runOriginal) {
   var a=DodgeOwner(__instance);var hero=__instance as HeroController;
   if(!__runOriginal||a==null||hero==null)return;
   a.PrepareWallDashFacing(hero);
   a.SuppressNativeShade();
  }
  public static void DodgeStartPostfix(object __instance,bool __runOriginal) {
   var a=DodgeOwner(__instance);var hero=__instance as HeroController;
   if(!__runOriginal||a==null||hero==null||!hero.cState.dashing)return;
   a.CompleteWallDashFacing(hero);
   SpiritMenu.Instance?.NotifySilvaAirReset(a,"CA_Dodge");
   SpiritMenu.Instance?.NotifyGerrodAirReset(a,"CA_Dodge");
   a.elDodge.Begin(Time.timeAsDouble);
   a.BeginMovementDodge();
   a.SuppressNativeShade();a.SuppressMovementVisuals();
  }
  bool DodgeInterrupted() {
   return CS("dead")||CS("hazardDeath")||CS("hazardRespawning")||CS("recoiling")
    ||CS("transitioning")||LedgeClimbing||WallGrabbing||IsSitting();
  }
  public static bool DodgeDamagePrefix(object __instance,GameObject go,int hazardType) {
   var a=DodgeOwner(__instance);if(a==null)return true;
   if(a.DodgeInterrupted()){a.elDodge.Cancel();return true;}
   // Only a collider on the HealthManager object is confidently an enemy body.
   // Do NOT classify an entire hierarchy: child weapon hitboxes may be attacks.
   bool enemyBody=go!=null && go.GetComponent<HealthManager>()!=null;
   if(hazardType==1 && enemyBody && a.PoundIgnoresBodyContact)return false;
   return !a.elDodge.Blocks(Time.timeAsDouble,hazardType,enemyBody);
  }
  public static void DodgeCancelPostfix(object __instance) {
   var a=DodgeOwner(__instance);if(a==null)return;
   if(a.naturalDashFinishDepth==0)a.elDodge.Cancel();
  }
  public static void DodgeFinishPrefix(object __instance,out LilyActor __state) {
   __state=DodgeOwner(__instance);if(__state!=null)__state.naturalDashFinishDepth++;
  }
  public static Exception DodgeFinishFinalizer(Exception __exception,LilyActor __state) {
   if(__state!=null) {
    __state.naturalDashFinishDepth=Math.Max(0,__state.naturalDashFinishDepth-1);
    if(__exception!=null)__state.elDodge.Cancel();
   }
   return __exception;
  }
  public static void DodgeUpdatePrefix(object __instance) {
   var a=DodgeOwner(__instance);if(a==null)return;
   a.RefreshWallDashContext(__instance as HeroController);
   a.SuppressNativeShade();
   if(a.DodgeInterrupted())a.elDodge.Cancel();
  }
  void SuppressNativeShade() {
   // A zero timer cannot cross from positive to zero and emit the recharge event.
   shadowTimerField?.SetValue(Obj(),0f);
   var state=_fiCState?.GetValue(Obj());
   if(state!=null && _cStateBools.TryGetValue("shadowDashing",out var flag))flag.SetValue(state,false);
   foreach(var name in ShadeOnlyFields) {
    var go=Field(Obj().GetType(),name)?.GetValue(Obj()) as GameObject;
    if(go!=null && go.scene.IsValid() && go.activeSelf)go.SetActive(false);
   }
   var particles=Field(Obj().GetType(),"shadowdashParticlesPrefab")?.GetValue(Obj()) as GameObject;
   if(particles!=null && particles.scene.IsValid()) {
    var ps=particles.GetComponent<ParticleSystem>();
    if(ps!=null && (ps.isPlaying||ps.particleCount>0))ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
   }
  }
  void ResetDodge() { elDodge.Cancel();naturalDashFinishDepth=0;ConsumeWallDashOverride(); }
 }
}
