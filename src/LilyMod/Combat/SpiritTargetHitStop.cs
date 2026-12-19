using System;using System.Collections.Generic;using System.Reflection;using HarmonyLib;using UnityEngine;
namespace LilyMod {
 // One snapshot per target, with independent expiry for each attacking spirit.
 // Overlapping holds must never snapshot another hold's frozen constraints or
 // paused animation and later restore that temporary state permanently.
 internal static class SpiritTargetHitStop {
  internal const int Gerrod=0,Groa=1;
  const BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
  sealed class Lease {
   internal HealthManager Target;internal Recoil Recoil;internal Rigidbody2D Body;
   internal RigidbodyConstraints2D Before,Owned;internal Vector2 Velocity;
   internal Component Animator;internal PropertyInfo Paused;internal bool WasPaused;
   internal int Owners;internal readonly float[] Until=new float[2];
  }
  static readonly Dictionary<int,Lease> held=new Dictionary<int,Lease>();
  static readonly List<int> expired=new List<int>();
  static Driver driver;static bool installed;
  internal static int Count(int owner){int count=0;foreach(var l in held.Values)if((l.Owners&(1<<owner))!=0)count++;return count;}
  internal static void Warm(){
   if(!installed){
    var h=new Harmony("com.lilymod.spirit-target-hitstop");
    h.Patch(AccessTools.Method(typeof(Recoil),"UpdatePhysics"),prefix:new HarmonyMethod(typeof(SpiritTargetHitStop),nameof(BeforePhysics)));
    h.Patch(AccessTools.Method(typeof(Recoil),"CancelRecoil"),prefix:new HarmonyMethod(typeof(SpiritTargetHitStop),nameof(BeforeCancel)));
    installed=true;
   }
   if(driver==null){var go=new GameObject("SpiritTargetHitStop");UnityEngine.Object.DontDestroyOnLoad(go);driver=go.AddComponent<Driver>();}
  }
  internal static void Hold(int owner,HealthManager target,float seconds){
   if(owner<0||owner>1)throw new ArgumentOutOfRangeException(nameof(owner));
   if(target==null||target.isDead||target.hp<=0||seconds<=0)return;
   Warm();int id=target.GetInstanceID();
   if(!held.TryGetValue(id,out var l)){
    l=new Lease{Target=target,Recoil=target.GetComponent<Recoil>(),Body=target.GetComponent<Rigidbody2D>()};
    if(l.Body!=null){l.Before=l.Body.constraints;l.Owned=l.Before|RigidbodyConstraints2D.FreezePosition;l.Velocity=l.Body.velocity;l.Body.constraints=l.Owned;l.Body.velocity=Vector2.zero;}
    foreach(var c in target.GetComponentsInChildren<Component>())if(c!=null&&c.GetType().Name=="tk2dSpriteAnimator"){
     l.Animator=c;l.Paused=c.GetType().GetProperty("Paused",Flags);
     if(l.Paused!=null){l.WasPaused=(bool)l.Paused.GetValue(c,null);l.Paused.SetValue(c,true,null);}break;
    }
    held.Add(id,l);
   }
   l.Owners|=1<<owner;l.Until[owner]=Mathf.Max(l.Until[owner],Time.time+seconds);
  }
  static bool Expired(Lease l){
   if(l.Target==null||l.Target.isDead||!l.Target.gameObject.activeInHierarchy||(l.Recoil!=null&&!l.Recoil.isActiveAndEnabled))return true;
   for(int i=0;i<2;i++)if((l.Owners&(1<<i))!=0&&Time.time>=l.Until[i])l.Owners&=~(1<<i);
   return l.Owners==0;
  }
  static bool BeforePhysics(Recoil __instance){
   var target=__instance.GetComponent<HealthManager>();if(target==null)return true;
   int id=target.GetInstanceID();if(!held.TryGetValue(id,out var l))return true;
   if(Expired(l)){Release(id);return true;}
   if(l.Body!=null)l.Body.velocity=Vector2.zero;return false;
  }
  static void BeforeCancel(Recoil __instance){var target=__instance.GetComponent<HealthManager>();if(target!=null)Release(target.GetInstanceID());}
  static void Release(int id){
   if(!held.TryGetValue(id,out var l))return;held.Remove(id);
   if(l.Body!=null&&l.Body.constraints==l.Owned){l.Body.constraints=l.Before;if(l.Target!=null&&!l.Target.isDead)l.Body.velocity=l.Velocity;}
   if(l.Animator!=null&&l.Paused!=null&&!l.WasPaused&&(bool)l.Paused.GetValue(l.Animator,null))l.Paused.SetValue(l.Animator,false,null);
  }
  internal static void Clear(int owner){
   expired.Clear();foreach(var p in held){p.Value.Owners&=~(1<<owner);if(p.Value.Owners==0)expired.Add(p.Key);}
   foreach(int id in expired)Release(id);expired.Clear();
  }
  static void ClearAll(){expired.Clear();expired.AddRange(held.Keys);foreach(int id in expired)Release(id);expired.Clear();}
  sealed class Driver:MonoBehaviour {
   void OnEnable(){UnityEngine.SceneManagement.SceneManager.activeSceneChanged+=SceneChanged;}
   void SceneChanged(UnityEngine.SceneManagement.Scene a,UnityEngine.SceneManagement.Scene b){ClearAll();}
   void Update(){expired.Clear();foreach(var p in held)if(Expired(p.Value))expired.Add(p.Key);foreach(int id in expired)Release(id);}
   void OnDisable(){UnityEngine.SceneManagement.SceneManager.activeSceneChanged-=SceneChanged;ClearAll();}
   void OnDestroy(){ClearAll();if(driver==this)driver=null;}
  }
 }
}
