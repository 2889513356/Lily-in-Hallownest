using System;
using System.Collections.Generic;
using UnityEngine;

namespace LilyMod {
 public partial class LilyActor {
  LilyHealParticles healChargeFx,healExecuteFx;
  readonly List<LilyHealParticles> healVisualTails=new List<LilyHealParticles>();
  int healVisualCycle=-1,healExecutedVisualCycle=-1;
  bool healVisualFailureLogged;

  // Pure presentation: no FSM events, physics constraints, resource changes or locks.
  partial void BeginHealVisual() {
   try {
    if(healChargeFx!=null)healChargeFx.Stop(true);
    if(healExecuteFx!=null)RetainHealTail(healExecuteFx);
    healChargeFx=null;healExecuteFx=null;
    healVisualCycle=healCycle;healExecutedVisualCycle=-1;
    healChargeFx=LilyHealParticles.Create(this,_renderer,false);
   } catch(Exception e) { ReportHealVisualFailure(e); }
  }
  partial void CommitHealVisual() {
   if(healVisualCycle!=healCycle || healExecutedVisualCycle==healCycle)return;
   healExecutedVisualCycle=healCycle;
   try {healExecuteFx=LilyHealParticles.Create(this,_renderer,true);}
   catch(Exception e){ReportHealVisualFailure(e);}
  }
  void RetainHealTail(LilyHealParticles fx) {
   if(fx==null)return;
   fx.Stop();healVisualTails.Add(fx);
  }
  partial void EndHealVisual(bool immediate) {
   try {
    if(healChargeFx!=null)healChargeFx.Stop(immediate);
    if(!immediate) {
     if(healChargeFx!=null)healVisualTails.Add(healChargeFx);
     RetainHealTail(healExecuteFx);
    } else {
     if(healExecuteFx!=null)healExecuteFx.Stop(true);
     foreach(var fx in healVisualTails)if(fx!=null)fx.Stop(true);
     healVisualTails.Clear();
    }
    healChargeFx=null;healExecuteFx=null;healVisualCycle=-1;
   } catch(Exception e){ReportHealVisualFailure(e);}
  }
  partial void TickHealVisual() {
   healVisualTails.RemoveAll(fx=>fx==null);
   if(healVisualTails.Count>0 && (!isActiveAndEnabled || CS("dead") || CS("hazardDeath") || CS("hazardRespawning") || CS("transitioning")))EndHealVisual(true);
  }
  void ReportHealVisualFailure(Exception e) {
   // Presentation failure must never prevent healing or leave a movement lock.
   if(healVisualFailureLogged)return;healVisualFailureLogged=true;
   ModLog.Error("EL healing visual failed (healing gameplay retained): "+e);
  }
 }
}
