using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace LilyMod {
 // Host balance, deliberately separate from original EL action/animation data.
 internal readonly struct MainWeaponProfile {
  internal readonly float Damage;internal readonly int FirstSoul,RepeatSoul,SoulCap;
  internal MainWeaponProfile(float damage,int first,int repeat=0,int cap=0){Damage=damage;FirstSoul=first;RepeatSoul=repeat;SoulCap=cap>0?cap:first;}
 }
 internal static class MainWeaponBalance {
  static Harmony hooks;
  static readonly FieldInfo SilvaRelease=AccessTools.Field(typeof(SilvaCombat),"release"),SilvaToken=AccessTools.Field(typeof(SilvaCombat),"releaseToken"),
   SilvaActorField=AccessTools.Field(typeof(SilvaCombat),"actor"),GerrodActorField=AccessTools.Field(typeof(GerrodCombat),"actor"),
   KnightClip=AccessTools.Field(typeof(KnightActor),"_audioAnimation"),EnemyTypeField=AccessTools.Field(typeof(HealthManager),"enemyType");
  sealed class Budget {internal object Token;internal int BaseSoul;}
  static ConditionalWeakTable<object,Budget> budgets=new ConditionalWeakTable<object,Budget>();
  sealed class HitFrame {
   internal HitFrame Prior;internal bool Managed,Knight,SoulRequested,Rewarded;internal int Before,EnemyType;
   internal HealthManager Target;
   internal object Owner,Token;internal MainWeaponProfile Profile;
  }
  static HitFrame current;
  // EnemyDeathEffects runs inside Hit after Die has marked this target dead.
  internal static bool InEnemyDeath => current?.Target != null && current.Target.isDead;
  internal static int SuccessfulHits {get;private set;}
  internal static int AwardedSoul {get;private set;}
  internal static MainWeaponProfile KnightProfile(string clip){
   if(clip=="attack_E")return new MainWeaponProfile(2f,16);
   if(clip=="attack_air_E")return new MainWeaponProfile(1.5f,12);
   return new MainWeaponProfile(1f,8);
  }
  internal static MainWeaponProfile SilvaProfile(SilvaReleaseSpec p){
   bool second=p.Step==SilvaChainStep.B,air=p.Plane==SilvaPlane.Air;
   if(p.Tier==SilvaChargeTier.Max)return air?new MainWeaponProfile(second?.8f:.7f,10,3,22):new MainWeaponProfile(second?1f:.9f,12,4,24);
   return air?new MainWeaponProfile(second?1.35f:1.1f,second?12:10):new MainWeaponProfile(second?1.85f:1.65f,second?16:14);
  }
  internal static MainWeaponProfile GerrodProfile(GerrodAttack p)=>new MainWeaponProfile(p.Second?2.5f:2.3f,p.Second?22:20);
  internal static int SoulWithCharms(int amount,PlayerData pd){
   int scale=11+(pd.GetBool("equippedCharm_20")?3:0)+(pd.GetBool("equippedCharm_21")?8:0);
   return Mathf.RoundToInt(amount*scale/11f);
  }
  internal static void Install(){
   if(hooks!=null)return;hooks=new Harmony("com.lilymod.main-weapon-balance");
   try{
    var pre=new HarmonyMethod(typeof(MainWeaponBalance),nameof(BeforeHit)){priority=Priority.Last};
    hooks.Patch(AccessTools.Method(typeof(HealthManager),"Hit",new[]{typeof(HitInstance)}),prefix:pre,
     postfix:new HarmonyMethod(typeof(MainWeaponBalance),nameof(AfterHit)),finalizer:new HarmonyMethod(typeof(MainWeaponBalance),nameof(FinishHit)));
    hooks.Patch(AccessTools.Method(typeof(HeroController),"SoulGain"),prefix:new HarmonyMethod(typeof(MainWeaponBalance),nameof(NativeSoul)));
   }catch(Exception e){hooks.UnpatchSelf();hooks=null;ModLog.Error("Main weapon balance install failed: "+e);}
  }
  static void BeforeHit(HealthManager __instance,ref HitInstance __0,out HitFrame __state){
   __state=new HitFrame{Prior=current};current=__state;
   if(!LilyVitals.Active||__instance==null||__instance.isDead||__instance.hp<=0||__0.DamageDealt<=0||__0.Source==null||PlayerData.instance==null)return;
   var f=__state;f.Target=__instance;var knight=AttackPatch.ResolveKnightSource(__0.Source);
   if(knight!=null){
    f.Knight=true;f.Profile=KnightProfile((string)KnightClip.GetValue(knight));f.Owner=knight;f.Token=knight.StrikeGeneration;
    // Keep the game's native hit (including charms) untouched on the first four swings.
    if(f.Profile.Damage!=1f)__0.DamageDealt=SpiritDamage.Scale(__0.DamageDealt,f.Profile.Damage);
   }else{
    var menu=SpiritMenu.Instance;if(menu==null)return;
    var silva=menu.BalanceSilva;var gerrod=menu.BalanceGerrod;
    var sa=silva==null?null:(SilvaActor)SilvaActorField.GetValue(silva);
    var ga=gerrod==null?null:(GerrodActor)GerrodActorField.GetValue(gerrod);
    if(sa!=null&&sa.BodyRenderer!=null&&sa.BodyRenderer.gameObject==__0.Source&&SilvaRelease.GetValue(silva) is SilvaReleaseSpec release){
     f.Profile=SilvaProfile(release);f.Owner=silva;f.Token=SilvaToken.GetValue(silva);
    }else if(ga!=null&&ga.BodyRenderer!=null&&ga.BodyRenderer.gameObject==__0.Source&&gerrod.Current!=null){
     f.Profile=GerrodProfile(gerrod.Current);f.Owner=gerrod;f.Token=gerrod.BalanceGeneration;
    }else return;
    if(f.Token==null)return;
    __0.DamageDealt=SpiritDamage.Hammer(f.Profile.Damage);
   }
   f.Managed=true;f.Before=__instance.hp;f.EnemyType=(int)EnemyTypeField.GetValue(__instance);
  }
  static bool NativeSoul(){if(current!=null&&current.Managed){current.SoulRequested=true;return false;}return true;}
  static void AfterHit(HealthManager __instance,HitFrame __state){
   var f=__state;if(f==null||!f.Managed||f.Rewarded||(__instance!=null&&__instance.hp>=f.Before))return;
   f.Rewarded=true;SuccessfulHits++;
   // Respect the host's no-soul enemy categories, including environmental props.
   if(f.EnemyType==3||f.EnemyType==6||(f.Knight&&!f.SoulRequested))return;
   var pd=PlayerData.instance;if(pd==null)return;
   var b=budgets.GetOrCreateValue(f.Owner);
   if(!Equals(b.Token,f.Token)){b.Token=f.Token;b.BaseSoul=0;}
   int old=b.BaseSoul,next=Math.Min(f.Profile.SoulCap,old+(old==0?f.Profile.FirstSoul:f.Profile.RepeatSoul));
   b.BaseSoul=next;int award=SoulWithCharms(next,pd)-SoulWithCharms(old,pd);
   if(award>0){pd.AddMPCharge(award);AwardedSoul+=award;}
  }
  static void FinishHit(HitFrame __state){if(__state!=null)current=__state.Prior;}
  internal static bool Installed=>hooks!=null;
  internal static void Release(){hooks?.UnpatchSelf();hooks=null;current=null;budgets=new ConditionalWeakTable<object,Budget>();}
 }
 public partial class SpiritMenu {
  internal SilvaCombat BalanceSilva=>silva;
  internal GerrodCombat BalanceGerrod=>gerrod;
 }
}
