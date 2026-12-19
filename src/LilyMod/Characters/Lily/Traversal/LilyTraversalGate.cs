using System;
using HarmonyLib;
namespace LilyMod {
 public partial class LilyActor {
  static bool traversalGatePatched,traversalGateFailed;
  void InstallTraversalGate() {
   if(traversalGatePatched||traversalGateFailed||Obj()==null)return;
   var harmony=new Harmony("com.lilymod.traversal-focus");
   try {
    var method=AccessTools.Method(Obj().GetType(),"CanFocus",Type.EmptyTypes);
    if(method==null)throw new MissingMethodException("HeroController.CanFocus");
    harmony.Patch(method,postfix:new HarmonyMethod(typeof(LilyActor),nameof(TraversalCanFocusPostfix)));
    traversalGatePatched=true;
    ModLog.Info("Traversal lifecycle installed: owned physics, stable landing, focus entry guard");
   } catch(Exception e) {
    harmony.UnpatchSelf();traversalGateFailed=true;
    ModLog.Error("Traversal focus guard unavailable; ledge acquisition disabled: "+e);
   }
  }
  public static void TraversalCanFocusPostfix(object __instance,ref bool __result) {
   var actor=Instance;
   if(actor!=null && actor.isActiveAndEnabled && ReferenceEquals(actor.Obj(),__instance) && actor.TraversalOwnsMovement)
    __result=false;
  }
 }
}
