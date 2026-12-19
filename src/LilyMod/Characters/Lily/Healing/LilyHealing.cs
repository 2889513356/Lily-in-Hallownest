using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using HutongGames.PlayMaker;
using UnityEngine;

namespace LilyMod {
 public partial class LilyActor {
  readonly LilyHealTimeline healClock=new LilyHealTimeline();
  PlayMakerFSM healFsm;
  readonly Dictionary<FsmState,FsmStateAction[]> healOriginalActions=new Dictionary<FsmState,FsmStateAction[]>();
  readonly Dictionary<FsmTransition,string> healOriginalTransitions=new Dictionary<FsmTransition,string>();
  readonly Dictionary<FsmTransition,FsmState> healOriginalTargets=new Dictionary<FsmTransition,FsmState>();
  int healCycle;
  static readonly string[] HealStates={"Focus Start","Focus","Spore Cloud","Dung Cloud","Set HP Amount","Focus Heal"};
  string healAnimation;bool healInstallFailed;
  public bool HealingActive => healClock.Active;
  partial void BeginHealVisual();
  partial void CommitHealVisual();
  partial void EndHealVisual(bool immediate);
  partial void TickHealVisual();
  partial void ConfigureFlowerHealing();
  partial void BeginFlowerHealing(ref bool handled,ref bool allowed);
  partial void TickFlowerHealing(ref bool handled,ref int result);

  // A tap must finish exactly one recovery; a held cast repeats it. Reading the
  // native input binding (instead of FSM BUTTON UP) keeps the current cycle alive
  // when the player releases during the 1.5s recovery. Injectable for offline tests.
  public static Func<bool> CastHeldProvider {get=>castHeldProvider;set=>castHeldProvider=value??NativeCastHeld;}
  static Func<bool> castHeldProvider=NativeCastHeld;
  internal static bool CastHeld => castHeldProvider!=null && castHeldProvider();
  static Type inputType;static bool inputLookupDone;static FieldInfo inputInstance,inputActions,castAction;static PropertyInfo castPressed;
  static bool NativeCastHeld() {
   try {
    if(!inputLookupDone) {
     inputLookupDone=true;
     inputType=Type.GetType("InputHandler, Assembly-CSharp");
     if(inputType==null)foreach(var asm in AppDomain.CurrentDomain.GetAssemblies()){inputType=asm.GetType("InputHandler",false);if(inputType!=null)break;}
     if(inputType!=null) {
      inputInstance=inputType.GetField("Instance",BindingFlags.Public|BindingFlags.Static);
      inputActions=inputType.GetField("inputActions",BindingFlags.Public|BindingFlags.Instance);
     }
    }
    if(inputInstance==null||inputActions==null)return false;
    var handler=inputInstance.GetValue(null);if(handler==null)return false;
    var actions=inputActions.GetValue(handler);if(actions==null)return false;
    if(castAction==null)castAction=actions.GetType().GetField("cast",BindingFlags.Public|BindingFlags.Instance);
    var action=castAction?.GetValue(actions);if(action==null)return false;
    if(castPressed==null)castPressed=action.GetType().GetProperty("IsPressed",BindingFlags.Public|BindingFlags.Instance);
    return castPressed!=null && castPressed.GetValue(action,null) is bool held && held;
   } catch { return false; }
  }

  void InstallHealing() {
   if(healFsm!=null||healInstallFailed)return;
   var f=_hero.GetComponents<PlayMakerFSM>().FirstOrDefault(x=>x.FsmName=="Spell Control");
   if(f==null)return;
   try {
    string[] names={"Focus Start","Focus","Focus Heal","Focus Cancel","Focus Get Finish","Spore Cloud","Set HP Amount","Regain Control","Button Down","Can Focus?"};
    var states=names.ToDictionary(n=>n,n=>f.FsmStates.Single(s=>s.Name==n));
    if(_data.FindAnimation("ACTION/recovery")==null || Math.Abs(_data.FindAnimation("ACTION/recovery").Duration-1.5f)>.001f)throw new InvalidOperationException("EL recovery clip missing or duration mismatch");
    if(!states["Focus Heal"].Actions.Any(a=>a.GetType().Name=="CallMethodProper"))throw new InvalidOperationException("Native healing action missing");
    healFsm=f;
    foreach(string n in new[]{"Focus Start","Focus","Focus Heal","Focus Cancel","Focus Get Finish"})healOriginalActions.Add(states[n],states[n].Actions);
    var startTransition=states["Focus Start"].Transitions.Single(t=>t.EventName=="FINISHED");
    RedirectHealTransition(startTransition,states["Spore Cloud"]);
    foreach(var t in states["Focus"].Transitions.Where(t=>t.EventName=="BUTTON UP"||t.EventName=="LEFT GROUND"))RedirectHealTransition(t,states["Focus Cancel"]);
    // Native tap = BUTTON UP -> Can Cast? (spell); held cast = FOCUS START -> Can Focus?.
    // Both must now start one recovery, otherwise short presses do nothing because
    // native spells are disabled by the flower economy.
    foreach(var t in states["Button Down"].Transitions.Where(t=>t.EventName=="BUTTON UP"))RedirectHealTransition(t,states["Can Focus?"]);
    // Keep original permission checks, state flags and controller lock calls.
    // No TK2D focus pose, focus particles, camera zoom or original timing.
    // GetPosition snapshots Camera Start Z; native cancellation still reads it.
    // Never remove this read while removing the focus zoom writers.
    // ListenForCast emitted BUTTON UP on release and cancelled the in-progress
    // cycle. Dropping it lets a tap complete exactly one recovery; Full HP?
    // decides whether to chain another one based on the live cast binding.
    var start=KeepActions(states["Focus Start"],"SetFloatValue","SetBoolValue","CallMethodProper","GetPosition","SendMessage","SetVelocity2d");
    start.Add(new ELHealCharge(this,"FINISHED"));SetHealActions(states["Focus Start"],start);
    var repeat=KeepActions(states["Focus"],"GetPlayerDataInt","SetBoolValue");
    repeat.Add(new ELHealCharge(this,"FOCUS COMPLETED"));SetHealActions(states["Focus"],repeat);
    // These are the ORIGINAL StopMPDrain / AddHealth(Health Increase) actions.
    // Spore Cloud -> Set HP Amount keeps Deep Focus and native modifiers.
    var healed=KeepActions(states["Focus Heal"],"SetFloatValue","SetBoolValue","CallMethodProper","GetPlayerDataInt","SetVector3Value");
    healed.Add(new ELHealRecovery(this));SetHealActions(states["Focus Heal"],healed);
    foreach(string n in new[]{"Focus Cancel","Focus Get Finish"}) {
     var cleanup=KeepActions(states[n],"FadeAudio","VibrationPlayerStop","CallMethodProper","SendEventByName","SetParticleEmissionRate","SetFsmBool","SetBoolValue");
     cleanup.Add(new ELHealFinish(this));SetHealActions(states[n],cleanup);
    }
    ConfigureFlowerHealing();
    ModLog.Info("EL heal installed: ACTION/recovery 1x, heal at 1.0s, end at 1.5s; tap=one cycle, held cast=consecutive cycles; flower economy when available");
   } catch(Exception e) { RestoreHealing();healInstallFailed=true;ModLog.Error("EL heal installation failed, original focus retained: "+e); }
  }
  void RedirectHealTransition(FsmTransition transition,FsmState target) {
   healOriginalTransitions.Add(transition,transition.ToState);
   healOriginalTargets.Add(transition,transition.ToFsmState);
   // PlayMaker caches this separately; setting ToState alone does NOT refresh it.
   transition.ToState=target.Name;transition.ToFsmState=target;
  }
  static List<FsmStateAction> KeepActions(FsmState s,params string[] names) {return s.Actions.Where(a=>names.Contains(a.GetType().Name)).ToList();}
  static void SetHealActions(FsmState s,List<FsmStateAction> actions) {s.Actions=actions.ToArray();foreach(var a in s.Actions)a.Init(s);}
  bool HealInterrupted() {return !isActiveAndEnabled || PoundActive || CS("dead")||CS("recoiling")||CS("hazardDeath")||CS("hazardRespawning")||CS("transitioning")||CS("dashing")||CS("shadowDashing")||TraversalOwnsMovement||IsSitting()||(!CS("onGround")&&!CS("swimming"));}
  bool BeginELHeal() {
   var hero=Obj() as HeroController;
   if(hero==null||HealInterrupted()||ExclusiveAttackLocked)return false;
   bool flowerHandled=false,flowerAllowed=false;BeginFlowerHealing(ref flowerHandled,ref flowerAllowed);
   int cost=flowerHandled?1:PlayerData.instance.GetInt("focusMP_amount");
   if(flowerHandled?!flowerAllowed:(cost<=0||PlayerData.instance.GetInt("MPCharge")<cost))return false;
   CancelKnightCombat();
   hero.StopMPDrain();
   healCycle++;healClock.Begin(Time.timeAsDouble,cost);
   healAnimation=CS("swimming")?"ACTION/recovery_dive":"ACTION/recovery";
   _curAnim=null;_landTimer=0;
   BeginHealVisual();
   return true;
  }
  // Return -1 to cancel, 0 to continue, 1 to enter native amount calculation.
  int TickELHeal() {
   if(!healClock.Active||HealInterrupted())return -1;
   if(Time.deltaTime<=0)return 0;
   var hero=Obj() as HeroController;if(hero==null)return -1;
   bool flowerHandled=false;int flowerResult=0;TickFlowerHealing(ref flowerHandled,ref flowerResult);
   if(flowerHandled)return flowerResult;
   int due=healClock.DrainDue(Time.timeAsDouble);
   if(due>0) {
    if(PlayerData.instance.GetInt("MPCharge")<due)return -1;
    // Native focus drains one point and sends MP DRAIN for EVERY point.
    // TakeMP(1) alone never notifies the soul orb; larger batches use MP LOSE,
    // which is the spell path, not the focus/reserve-transfer path.
    for(int i=0;i<due;i++) {
     hero.TakeMP(1);healClock.RecordDrain(1);
     var orb=GameManager.instance!=null?GameManager.instance.soulOrb_fsm:null;
     if(orb!=null)orb.SendEvent("MP DRAIN");
    }
   }
   return healClock.TryCommit(Time.timeAsDouble)?1:0;
  }
  void UpdateHealing() {
   InstallHealing();
   TickHealVisual();
   if(!healClock.Active)return;
   if(healFsm==null||HealInterrupted()||!HealStates.Contains(healFsm.ActiveStateName))EndELHeal();
  }
  void SyncHealAnimation() {
   if(!healClock.Active||_curAnim!=healAnimation)return;
   var t=_state.GetCurrent(0);if(t!=null){t.MixDuration=0;t.TrackTime=(float)Math.Min(LilyHealTimeline.EndAt,healClock.Age(Time.timeAsDouble));}
  }
  void EndELHeal() {
   bool finished=healClock.Active&&healClock.Committed&&healClock.Complete(Time.timeAsDouble)&&!HealInterrupted();
   EndHealVisual(!finished);healClock.Cancel();
  }
  void FinishELHeal() {
   EndELHeal();
   // Cancellation/failure must not immediately restart while cast is held.
   // Successful consecutive heals use Full HP? -> Focus, not this exit path.
   var repeat=healFsm?.FsmVariables.FindFsmBool("Didnt Hit Full HP");
   if(repeat!=null)repeat.Value=false;
  }
  void RestoreHealing() {
   EndHealVisual(true);
   if(healFsm!=null&&healClock.Active){healClock.Cancel();healFsm.SendEvent("FSM CANCEL");}
   healClock.Cancel();
   foreach(var kv in healOriginalActions)kv.Key.Actions=kv.Value;healOriginalActions.Clear();
   foreach(var kv in healOriginalTransitions){kv.Key.ToState=kv.Value;kv.Key.ToFsmState=healOriginalTargets[kv.Key];}
   healOriginalTransitions.Clear();healOriginalTargets.Clear();
   healFsm=null;
  }

  sealed class ELHealCharge:FsmStateAction {
   readonly LilyActor owner;readonly string complete;bool handedOff,exited,beginFailed;int cycle;
   public ELHealCharge(LilyActor owner,string complete){this.owner=owner;this.complete=complete;}
   public override void OnEnter(){
    handedOff=false;exited=false;beginFailed=!owner.BeginELHeal();cycle=owner.healCycle;
    if(beginFailed)owner.FinishELHeal();
   }
   public override void OnUpdate(){
    if(exited||Time.deltaTime<=0)return;
    int state=beginFailed?-1:owner.TickELHeal();
    if(state<0){exited=true;if(cycle==owner.healCycle)owner.FinishELHeal();Fsm.Event("BUTTON UP");}
    else if(state>0){handedOff=true;exited=true;Fsm.Event(complete);}
   }
   public override void OnExit(){if(!handedOff&&cycle==owner.healCycle)owner.EndELHeal();exited=true;}
  }
  sealed class ELHealRecovery:FsmStateAction {
   readonly LilyActor owner;int cycle;bool exited;
   public ELHealRecovery(LilyActor owner){this.owner=owner;}
   public override void OnEnter(){cycle=owner.healCycle;exited=false;if(owner.healClock.Active&&owner.healClock.Committed)owner.CommitHealVisual();}
   void Leave(string eventName){
    if(exited)return;exited=true;
    if(cycle==owner.healCycle)owner.EndELHeal();
    // Event can synchronously enter the next charge. Do not touch its clock afterwards.
    Fsm.Event(eventName);
   }
   public override void OnUpdate(){
    if(exited)return;
    if(owner.HealInterrupted()){Leave("FSM CANCEL");return;}
    if(!owner.healClock.Active||owner.healClock.Complete(Time.timeAsDouble))Leave("WAIT");
   }
   public override void OnExit(){if(!exited&&cycle==owner.healCycle)owner.EndELHeal();exited=true;}
  }
  sealed class ELHealFinish:FsmStateAction {
   readonly LilyActor owner;bool exited;
   public ELHealFinish(LilyActor owner){this.owner=owner;}
   public override void OnEnter(){exited=false;owner.FinishELHeal();}
   public override void OnUpdate(){
    if(exited||Time.deltaTime<=0)return;
    exited=true;Fsm.Event("ANIM END");
   }
   public override void OnExit(){exited=true;}
  }
 }
}
