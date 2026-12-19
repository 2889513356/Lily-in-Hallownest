using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
namespace LilyMod {
 public partial class LilyActor {
  static bool movementPatched;
  float doubleJumpUntil, movementScanAt, dodgeDuration;
  string dodgeAnimation;
  bool movementWasDashing;
  LilyDashEffects activeDodgeStars;
  int movementDodgeStartFrame=-1;
  void EndMovementStars() {
   // The authored fire-and-forget system finishes its own emission and tails.
   activeDodgeStars=null;
  }
  readonly Dictionary<Renderer,bool> movementHidden=new Dictionary<Renderer,bool>();
  readonly HashSet<string> movementFxNames=new HashSet<string>();
  static readonly string[] MovementFields={"dJumpWingsPrefab","dJumpFlashPrefab","dJumpFeathers","dashBurst","dashEffect","shadowdashDownBurstPrefab","shadowdashBurstPrefab","shadowdashParticlesPrefab","dashParticlesPrefab","backDashPrefab","shadowRechargePrefab","shadowRingPrefab","sharpShadowPrefab"};
  void InstallMovement() {
   InstallDodge();
   InstallLanding();
   if(movementPatched)return;
   var h=new Harmony("com.lilymod.movement");var type=Obj().GetType();
   var jump=AccessTools.Method(type,"DoDoubleJump");
   if(jump==null){ModLog.Warn("DoDoubleJump missing; movement hook unavailable");return;}
   h.Patch(jump,null,new HarmonyMethod(typeof(LilyActor).GetMethod(nameof(MovementJumpPostfix))));
   movementPatched=true;
  }
  public static void MovementJumpPostfix(object __instance) {
   var a=Instance;if(a==null||!a.isActiveAndEnabled||!ReferenceEquals(a.Obj(),__instance))return;
   if(!a.CS("doubleJumping"))return;
   SpiritMenu.Instance?.NotifySilvaAirReset(a,"CA_JumpAir");
   SpiritMenu.Instance?.NotifyGerrodAirReset(a,"CA_JumpAir");
   a.doubleJumpUntil=Time.time+a._data.FindAnimation("locomotion/jump_up_air").Duration;
   a._curAnim=null;
   EleineFx.CreateMovement(a.transform,0,a.GetComponent<MeshRenderer>());
   a.movementScanAt=0;a.SuppressMovementVisuals();
  }
  void SuppressMovementVisuals() {
   foreach(var name in MovementFields) {
    var field=Field(Obj().GetType(),name);var value=field?.GetValue(Obj());
    var go=value as GameObject; if(go==null && value is Component c)go=c.gameObject;
    if(go==null)continue;
    movementFxNames.Add(go.name);
    if(go.scene.IsValid())HideMovementRenderers(go);
   }
   foreach(var pair in movementHidden)if(pair.Key!=null)pair.Key.enabled=false;
   if(Time.time<movementScanAt)return;
   movementScanAt=Time.time+0.1f;
   // Pool-created wings/bursts are not necessarily children of HeroController.
   foreach(var r in UnityEngine.Object.FindObjectsOfType<Renderer>()) {
    for(var t=r.transform;t!=null;t=t.parent) {
     string n=t.name.Replace("(Clone)","");
     if(movementFxNames.Contains(n)){HideMovementRenderer(r);break;}
    }
   }
  }
  void HideMovementRenderer(Renderer r) {
   if(r==_renderer || r.name.StartsWith("EL-") || r.GetComponentInParent<EleineFx>()!=null)return;
   if(!movementHidden.ContainsKey(r))movementHidden[r]=r.enabled;
   r.enabled=false;
  }
  void HideMovementRenderers(GameObject go) { foreach(var r in go.GetComponentsInChildren<Renderer>(true))HideMovementRenderer(r); }
  void RestoreMovementVisuals() {
   foreach(var p in movementHidden)if(p.Key!=null)p.Key.enabled=p.Value;
   EndMovementStars();movementDodgeStartFrame=-1;
   LilyDashEffects.Cancel(this);
   movementHidden.Clear();movementFxNames.Clear();doubleJumpUntil=0;movementWasDashing=false;
   ResetDodge();
  }
  void BeginMovementDodge() {
   if(movementDodgeStartFrame==Time.frameCount)return;
   movementDodgeStartFrame=Time.frameCount;EndMovementStars();
   dodgeDuration=Mathf.Max(0.01f,Num(Field(Obj().GetType(),"DASH_TIME")));
   movementScanAt=0;dodgeAnimation=CS("onGround")?"locomotion/dodge":"locomotion/dodge_air";
   _curAnim=null;doubleJumpUntil=0;movementWasDashing=true;
   if(!CS("swimming"))activeDodgeStars=LilyDashEffects.Create(this);
  }
  void UpdateMovement() {
   bool dash=CS("dashing")||CS("shadowDashing")||CS("backDashing");
   // Visual fallback only. Immunity is NEVER granted just by observing a state.
   if(dash&&!movementWasDashing)BeginMovementDodge();
   if(!dash && movementWasDashing)EndMovementStars();
   movementWasDashing=dash;
   if(CS("onGround")||CS("dead")||CS("recoiling")||LedgeClimbing)doubleJumpUntil=0;
   SuppressMovementVisuals();
  }
 }
}
