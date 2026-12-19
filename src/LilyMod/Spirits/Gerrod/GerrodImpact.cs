using System;using System.Reflection;using HarmonyLib;using UnityEngine;
namespace LilyMod {
 // Gerrod-only adapter around a successful native HealthManager.Hit. Original
 // immunity, terrain and duplicate admission are decided before this path.
 internal static class GerrodImpact {
  const BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
  static readonly FieldInfo Speed=typeof(Recoil).GetField("recoilSpeed",Flags),SweepField=typeof(Recoil).GetField("recoilSweep",Flags),Remaining=typeof(Recoil).GetField("recoilTimeRemaining",Flags),State=typeof(Recoil).GetField("state",Flags),PreventUp=typeof(Recoil).GetField("preventRecoilUp",Flags);
  static readonly RaycastHit2D[] supports=new RaycastHit2D[8];
  internal static int ActiveHolds=>SpiritTargetHitStop.Count(SpiritTargetHitStop.Gerrod);
  internal static float StopSeconds(GerrodAttack a)=>a.Air?.25f:.3f;
  internal static void Warm(){
   SpiritTargetHitStop.Warm();
  }
  internal static void Success(HealthManager target,GerrodAttack attack,float unit,int face,bool alreadyRecoiling){
   GerrodCameraShake.Play(false,unit);
   if(!MainWeaponBalance.Installed&&PlayerData.instance!=null)PlayerData.instance.AddMPCharge(4);
   if(target==null||target.isDead)return;
   var recoil=target.GetComponent<Recoil>();
   // Preserve an existing reaction owned by another hit. Never force bosses or
   // actors that opt out of native recoil into a new movement state.
   if(recoil==null||!recoil.isActiveAndEnabled||!recoil.IsRecoiling||alreadyRecoiling)return;
   if(attack!=GerrodData.GroundB&&!recoil.freezeInPlace&&State!=null&&Convert.ToInt32(State.GetValue(recoil))==2)Launch(target,recoil,attack,unit,face);
   SpiritTargetHitStop.Hold(SpiritTargetHitStop.Gerrod,target,StopSeconds(attack));
  }
  static bool Grounded(HealthManager target){
   var c=target.GetComponent<Collider2D>();if(c==null)return false;
   var b=c.bounds;float d=Mathf.Max(.02f,Physics2D.defaultContactOffset*3);var f=new ContactFilter2D();f.SetLayerMask(1<<8);f.useTriggers=false;
   int n=Physics2D.Raycast(new Vector2(b.center.x,b.min.y+d),Vector2.down,f,supports,d*2);
   for(int i=0;i<n;i++)if(supports[i].collider!=null&&supports[i].normal.y>.5f)return true;return false;
  }
  static void Launch(HealthManager target,Recoil recoil,GerrodAttack a,float unit,int face){
   if(Speed==null||SweepField==null)return;bool grounded=Grounded(target);Vector2 v;
   if(a==GerrodData.AirA)v=grounded?new Vector2(1200,500):new Vector2(800,-1200);
   else if(a==GerrodData.AirB)v=new Vector2(600,1000);
   else v=new Vector2(800,800);
   v.x*=face;v*=unit;
   if(v.y>0&&PreventUp!=null&&(bool)PreventUp.GetValue(recoil))v.y=0;
   if(v.sqrMagnitude<1e-10)return;
   var sweep=(Sweep)SweepField.GetValue(recoil);sweep.Direction=v.normalized;SweepField.SetValue(recoil,sweep);Speed.SetValue(recoil,v.magnitude);
   ModLog.Info($"Gerrod source launch {a.Branch} target={target.name} grounded={grounded} velocity={v}");
  }
  internal static void ClearAll(){SpiritTargetHitStop.Clear(SpiritTargetHitStop.Gerrod);GerrodCameraShake.Clear();}
 }
}
