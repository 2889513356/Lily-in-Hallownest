using System;
using HarmonyLib;
using UnityEngine;

namespace LilyMod {
 // Restore once after a successful save load, after native scene entry and
 // both mod profiles. Ordinary room transitions never create a request.
 [DefaultExecutionOrder(-9500)]
 internal sealed class LilyLoadRecovery:MonoBehaviour {
  static LilyLoadRecovery instance;
  Harmony hooks;int generation,slot=-1;PlayerData pending;bool entered;
  internal int Completed {get;private set;}
  void Awake(){
   instance=this;hooks=new Harmony("com.lilymod.load-recovery");
   hooks.Patch(AccessTools.Method(typeof(GameManager),"LoadGame",new[]{typeof(int),typeof(Action<bool>)}),prefix:new HarmonyMethod(typeof(LilyLoadRecovery),nameof(Loading)));
   hooks.Patch(AccessTools.Method(typeof(HeroController),"FinishedEnteringScene"),postfix:new HarmonyMethod(typeof(LilyLoadRecovery),nameof(Entered)));
   hooks.Patch(AccessTools.Method(typeof(GameManager),"ReturnToMainMenu"),prefix:new HarmonyMethod(typeof(LilyLoadRecovery),nameof(Cancel)));
   hooks.Patch(AccessTools.Method(typeof(GameManager),"StartNewGame",new[]{typeof(bool),typeof(bool)}),prefix:new HarmonyMethod(typeof(LilyLoadRecovery),nameof(Cancel)));
  }
  void ResetRequest(){generation++;pending=null;slot=-1;entered=false;}
  static void Cancel(){instance?.ResetRequest();}
  static void Loading(int __0,ref Action<bool> __1){
   var self=instance;if(self==null)return;self.ResetRequest();
   int token=self.generation,id=__0;var callback=__1;
   __1=success=>{
    if(instance==self&&self.generation==token){
     self.pending=success?PlayerData.instance:null;self.slot=success?id:-1;
    }
    callback?.Invoke(success);
   };
  }
  static void Entered(HeroController __instance){
   var self=instance;if(self!=null&&__instance==HeroController.SilentInstance&&self.pending!=null&&ReferenceEquals(self.pending,PlayerData.instance))self.entered=true;
  }
  void Update(){
   if(pending==null||!entered)return;
   var pd=PlayerData.instance;var gm=GameManager.UnsafeInstance;var lily=LilyActor.Instance;
   if(!ReferenceEquals(pending,pd)){ResetRequest();return;}
   var vitals=LilyVitals.Instance;var menu=SpiritMenu.Instance;
   if(gm==null||gm.profileID!=slot||!gm.IsGameplayScene()||lily==null||!lily.isActiveAndEnabled||lily.SpiritSummonSuspended||lily.SpiritSummonDead||vitals==null||!vitals.ProfileLoaded(pd,slot)||menu==null||!menu.ProfileLoaded(slot))return;
   // Consume before applying, so gameplay never becomes a refill loop.
   int restoredSlot=slot;ResetRequest();
   pd.MaxHealth();
   vitals.RefillOnLoad();
   menu.Loadout.RefillAtRest();
   Completed++;
   ModLog.Info("Load recovery: full health, marks, soul and skill inventory slot="+restoredSlot+" marks="+vitals.Model.Flowers+" soul="+pd.MPCharge);
  }
  void OnDestroy(){hooks?.UnpatchSelf();ResetRequest();if(instance==this)instance=null;}
 }
}
