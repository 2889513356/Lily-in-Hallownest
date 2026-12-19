using System;
using System.Collections;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace LilyMod
{
    // A menu load is an arrival, not a request to start another rest session.
    // Keep the native respawn iterator (ground placement, health and scene events).
    internal static class LilyLoadArrival
    {
        static Harmony hooks;
        static int generation, requestedSlot=-1, loadedSlot=-1;
        static PlayerData loadedData;

        internal static void Install()
        {
            if(hooks!=null)return;
            hooks=new Harmony("com.lilymod.load-arrival");
            hooks.Patch(AccessTools.Method(typeof(GameManager),"LoadGameFromUI",new[]{typeof(int)}),prefix:new HarmonyMethod(typeof(LilyLoadArrival),nameof(Requested)));
            hooks.Patch(AccessTools.Method(typeof(GameManager),"LoadGame",new[]{typeof(int),typeof(Action<bool>)}),prefix:new HarmonyMethod(typeof(LilyLoadArrival),nameof(Loading)));
            hooks.Patch(AccessTools.Method(typeof(HeroController),"Respawn"),postfix:new HarmonyMethod(typeof(LilyLoadArrival),nameof(Respawning)));
            hooks.Patch(AccessTools.Method(typeof(HeroController),"FinishedEnteringScene"),postfix:new HarmonyMethod(typeof(LilyLoadArrival),nameof(Clear)));
            hooks.Patch(AccessTools.Method(typeof(GameManager),"StartNewGame",new[]{typeof(bool),typeof(bool)}),prefix:new HarmonyMethod(typeof(LilyLoadArrival),nameof(Clear)));
            hooks.Patch(AccessTools.Method(typeof(GameManager),"ReturnToMainMenu"),prefix:new HarmonyMethod(typeof(LilyLoadArrival),nameof(Clear)));
        }
        internal static void Release(){hooks?.UnpatchSelf();hooks=null;Clear();}
        static void Clear(){generation++;requestedSlot=loadedSlot=-1;loadedData=null;}
        static void Requested(int __0){Clear();requestedSlot=__0;}
        static void Loading(int __0,ref Action<bool> __1)
        {
            if(requestedSlot!=__0){Clear();return;}
            int token=generation,slot=__0;requestedSlot=-1;var callback=__1;
            __1=success=>{
                if(token==generation){loadedData=success?PlayerData.instance:null;loadedSlot=success?slot:-1;}
                callback?.Invoke(success);
            };
        }
        static void Respawning(HeroController __instance,ref IEnumerator __result)
        {
            var pd=PlayerData.instance;var gm=GameManager.UnsafeInstance;
            bool arrival=pd!=null&&ReferenceEquals(pd,loadedData)&&gm!=null&&gm.profileID==loadedSlot;
            Clear();
            if(pd==null||pd.respawnType!=1||__result==null)return;
            var marker=GameObject.FindGameObjectsWithTag("RespawnPoint").FirstOrDefault(go=>go.name==pd.respawnMarkerName);
            var bench=marker!=null?marker.GetComponents<PlayMakerFSM>().FirstOrDefault(f=>f.FsmName=="Bench Control"):null;
            var resting=bench!=null?bench.FsmVariables.GetFsmBool("RespawnResting"):null;
            if(resting==null){ModLog.Info("Load arrival: saved bench unavailable; keeping native respawn");return;}
            __result=arrival?Standing(__instance,__result,pd,bench,resting):SeatedRespawn(__result,pd,bench);
        }
        static IEnumerator SeatedRespawn(IEnumerator native,PlayerData pd,PlayMakerFSM bench)
        {
            // Cover before native Respawn moves the hero and starts revealing.
            LilyRestMenu.Instance?.BeginRespawnArrival(pd,bench);
            try{while(native.MoveNext())yield return native.Current;}
            finally{(native as IDisposable)?.Dispose();}
        }
        static IEnumerator Standing(HeroController hero,IEnumerator native,PlayerData pd,PlayMakerFSM bench,HutongGames.PlayMaker.FsmBool resting)
        {
            pd.atBench=false;
            try
            {
                while(native.MoveNext())
                {
                    // Native Respawn sets this immediately before its first
                    // WaitForEndOfFrame. Clear it before the bench can act on it.
                    resting.Value=false;
                    yield return native.Current;
                }
                if(hero!=null&&ReferenceEquals(pd,PlayerData.instance)&&bench!=null)
                {
                    resting.Value=false;pd.atBench=false;
                    hero.RegainControl();hero.StartAnimationControl();
                    ModLog.Info("Load arrival: standing at saved bench "+bench.gameObject.name+" scene="+bench.gameObject.scene.name);
                }
            }
            finally{(native as IDisposable)?.Dispose();}
        }
    }
}
