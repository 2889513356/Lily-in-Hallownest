using System;
using System.Linq;
using System.Collections.Generic;
using HutongGames.PlayMaker;
using UnityEngine;
namespace LilyMod {
 public partial class LilyActor {
  partial void ConfigureFlowerHealing() {
   if(LilyVitals.Instance==null)throw new InvalidOperationException("Flower controller is not ready");
   foreach(string name in new[]{"Can Focus?","Full HP?","Can Cast?","Can Cast? QC","Set HP Amount"}) {
    var s=healFsm.FsmStates.Single(x=>x.Name==name);
    if(!healOriginalActions.ContainsKey(s))healOriginalActions.Add(s,s.Actions);
    SetHealActions(s,new List<FsmStateAction>{new FlowerGate(this,name)});
   }
  }
  partial void BeginFlowerHealing(ref bool handled,ref bool allowed) {
   handled=true;allowed=LilyVitals.Instance!=null && LilyVitals.Instance.CanHeal;
  }
  partial void TickFlowerHealing(ref bool handled,ref int result) {
   handled=true;result=0;
   if(healClock.Committed)return;
   if(healClock.Age(Time.timeAsDouble)<LilyHealTimeline.HealAt)return;
   var v=LilyVitals.Instance;
   if(v==null || !v.ConsumeFlower()) {result=-1;return;}
   healClock.RecordDrain(1);
   result=healClock.TryCommit(Time.timeAsDouble)?1:-1;
  }
  sealed class FlowerGate:FsmStateAction {
   readonly LilyActor owner;readonly string state;bool done;string lastRepeatDecision;
   public FlowerGate(LilyActor owner,string state){this.owner=owner;this.state=state;}
   public override void OnEnter(){done=false;}
   public override void OnUpdate(){
    if(done || Time.deltaTime<=0)return;done=true;
    if(state=="Can Cast?" || state=="Can Cast? QC") {Fsm.Event("CANCEL");return;}
    if(state=="Set HP Amount") {Fsm.Variables.FindFsmInt("Health Increase").Value=LilyVitalModel.HealMasks;Fsm.Event("FINISHED");return;}
    var v=LilyVitals.Instance;var hero=owner.Obj() as HeroController;
    if(state=="Full HP?") {
     // One recovery is already complete here. FINISHED chains into Focus for
     // another cycle while cast is held; CANCEL cleanly ends a tap or an
     // exhausted flower/full-HP state. Never restart from a failed/cancel path.
     bool repeat=v!=null && v.CanHeal && LilyActor.CastHeld && hero!=null && !owner.HealInterrupted() && !owner.ExclusiveAttackLocked;
     string decision=repeat?"held: next recovery":"single: released or no flowers";
     if(decision!=lastRepeatDecision){lastRepeatDecision=decision;ModLog.Info("EL heal cycle "+decision);}
     Fsm.Event(repeat?"FINISHED":"CANCEL");return;
    }
    bool permitted=v!=null && v.CanHeal && hero!=null && (state!="Can Focus?" || hero.CanFocus()) && !owner.HealInterrupted() && !owner.ExclusiveAttackLocked;
    Fsm.Event(permitted?"FINISHED":"CANCEL");
   }
  }
 }
}
