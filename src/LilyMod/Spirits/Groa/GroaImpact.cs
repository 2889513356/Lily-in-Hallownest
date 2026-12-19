using UnityEngine;
namespace LilyMod {
 // Original Groa hit feedback, adapted to Hollow Knight's spell receiver.
 // Shared target holds preserve other spirit leases on the same enemy.
 internal static class GroaImpact {
  internal static int ActiveHolds=>SpiritTargetHitStop.Count(SpiritTargetHitStop.Groa);
  internal static int SoulGranted {get;private set;}
  internal static float StopSeconds(GroaData.Profile profile)=>profile.Windows.Length==3?.02f:profile.Windows.Length==2?.04f:.06f;
  internal static int SoulPerHit(GroaData.Profile profile)=>profile.Windows.Length==3?6:profile.Windows.Length==2?7:12;
  internal static void Warm(){GerrodAudio.Warm();SpiritTargetHitStop.Warm();}
  internal static void Success(HealthManager target,GroaData.Profile profile,string sound,float unit){
   int soul=SoulPerHit(profile);
   if(PlayerData.instance!=null){PlayerData.instance.AddMPCharge(soul);SoulGranted+=soul;}
   if(sound!=null)GerrodAudio.Play(sound);
   GerrodCameraShake.Play(false,unit);
   if(target!=null&&!target.isDead&&target.hp>0)SpiritTargetHitStop.Hold(SpiritTargetHitStop.Groa,target,StopSeconds(profile));
  }
  internal static void ClearAll()=>SpiritTargetHitStop.Clear(SpiritTargetHitStop.Groa);
 }
}
