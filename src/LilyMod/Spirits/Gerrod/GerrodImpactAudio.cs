using System.Reflection;
namespace LilyMod {
 // HK has no EL SoundDataComponent. This explicit adapter maps only native
 // receiver families that identify armour or flesh; unknown types stay unknown.
 internal static class GerrodImpactAudio {
  static readonly FieldInfo Receiver=typeof(HealthManager).GetField("hitEffectReceiver",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public);
  internal static int Plays {get;private set;}
  internal static string LastKey {get;private set;}
  internal static string ForReceiver(string type){
   switch(type){
    case "EnemyHitEffectsArmoured":return "iron-cut-iron";
    case "InfectedEnemyEffects":case "EnemyHitEffectsUninfected":case "EnemyHitEffectsBlackKnight":return "iron-cut-meat";
    default:return null;
   }
  }
  internal static string TargetKey(HealthManager target)=>target==null?null:ForReceiver(Receiver?.GetValue(target)?.GetType().Name);
  internal static void Success(string materialKey,bool special){
   if(materialKey!=null&&GerrodAudio.Play(materialKey)){Plays++;LastKey=materialKey;}
   if(special&&GerrodAudio.Play("magic-middle-01")){Plays++;LastKey="magic-middle-01";}
  }
 }
}
