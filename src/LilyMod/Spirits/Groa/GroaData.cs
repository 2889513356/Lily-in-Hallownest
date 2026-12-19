// Generated from EL command assets. Do not hand-edit timing.
namespace LilyMod {
internal static class GroaData {
 public const float SourceRendererScale=0.2f;
 // Shipping SpineSkeletonDataAsset plus the live renderer, measured separately.
 public const float SourceSkeletonScale=1.2f;
 public const float SourceLilySkeletonScale=1.196f;
 public static float SkeletonScaleForLily(float lilySkeletonUnit) {return lilySkeletonUnit*SourceSkeletonScale/SourceLilySkeletonScale;}
 public const float SourceRendererOffsetZ=-60f;
 public static float WorldUnitsPerSourceUnit(float skeletonScale) {
  if(skeletonScale<=0 || float.IsNaN(skeletonScale) || float.IsInfinity(skeletonScale))throw new System.ArgumentOutOfRangeException("skeletonScale");
  return skeletonScale/(SourceRendererScale*SourceSkeletonScale);
 }
 public const string Id="s2092";
 public const int MaxUses=15;
 public const float Cooldown=4f;
 internal sealed class Window {
  public float From,To,DamageRate,ScaleX,ScaleZ;
  public string Bone,Ability;
 }
 internal sealed class Profile {
  public string Animation;
  public bool Air;
  public Window[] Windows;
 }
 public static readonly Profile[] Profiles=new Profile[]{
 new Profile{Animation="s2092_Priest/attack_C",Air=false,Windows=new Window[]{
 new Window{From=0.06f,To=0.6f,DamageRate=1.4f,ScaleX=1.5f,ScaleZ=1.5f,Bone="Weapon_02",Ability="/Game/_Zenith/Gameplay/Abilities/s2092_Priest/AbilityHitbox_s2092_attack_C.0"},
 }},
 new Profile{Animation="s2092_Priest/attack_D",Air=true,Windows=new Window[]{
 new Window{From=0.06f,To=0.6f,DamageRate=1.4f,ScaleX=1.5f,ScaleZ=1.5f,Bone="Weapon_02",Ability="/Game/_Zenith/Gameplay/Abilities/s2092_Priest/AbilityHitbox_s2092_attack_C.0"},
 }},
 new Profile{Animation="s2092_Priest/attack_C_Lv2",Air=false,Windows=new Window[]{
 new Window{From=0.06f,To=0.35f,DamageRate=0.75f,ScaleX=1.5f,ScaleZ=1.5f,Bone="Weapon_02",Ability="/Game/_Zenith/Gameplay/Abilities/s2092_Priest/AbilityHitbox_s2092_attack_C_LV2.0"},
 new Window{From=0.38f,To=0.85f,DamageRate=0.75f,ScaleX=1.5f,ScaleZ=1.5f,Bone="Weapon_02",Ability="/Game/_Zenith/Gameplay/Abilities/s2092_Priest/AbilityHitbox_s2092_attack_C_LV2.0"},
 }},
 new Profile{Animation="s2092_Priest/attack_D_Lv2",Air=true,Windows=new Window[]{
 new Window{From=0.06f,To=0.37f,DamageRate=0.75f,ScaleX=1.5f,ScaleZ=1.5f,Bone="Weapon_02",Ability="/Game/_Zenith/Gameplay/Abilities/s2092_Priest/AbilityHitbox_s2092_attack_D_LV2.0"},
 new Window{From=0.4f,To=0.75f,DamageRate=0.75f,ScaleX=1.5f,ScaleZ=1.5f,Bone="Weapon_02",Ability="/Game/_Zenith/Gameplay/Abilities/s2092_Priest/AbilityHitbox_s2092_attack_D_LV2.0"},
 }},
 new Profile{Animation="s2092_Priest/attack_C_Lv3",Air=false,Windows=new Window[]{
 new Window{From=0.06f,To=0.35f,DamageRate=0.6f,ScaleX=1.5f,ScaleZ=1.5f,Bone="Weapon_02",Ability="/Game/_Zenith/Gameplay/Abilities/s2092_Priest/AbilityHitbox_s2092_attack_C_LV3.0"},
 new Window{From=0.37f,To=0.68f,DamageRate=0.6f,ScaleX=1.5f,ScaleZ=1.5f,Bone="Weapon_02",Ability="/Game/_Zenith/Gameplay/Abilities/s2092_Priest/AbilityHitbox_s2092_attack_C_LV3.0"},
 new Window{From=0.7f,To=1.1f,DamageRate=0.6f,ScaleX=1.5f,ScaleZ=1.5f,Bone="Weapon_02",Ability="/Game/_Zenith/Gameplay/Abilities/s2092_Priest/AbilityHitbox_s2092_attack_C_LV3.0"},
 }},
 new Profile{Animation="s2092_Priest/attack_D_Lv3",Air=true,Windows=new Window[]{
 new Window{From=0.06f,To=0.32f,DamageRate=0.6f,ScaleX=1.5f,ScaleZ=1.5f,Bone="Weapon_02",Ability="/Game/_Zenith/Gameplay/Abilities/s2092_Priest/AbilityHitbox_s2092_attack_D_LV3.0"},
 new Window{From=0.34f,To=0.6f,DamageRate=0.6f,ScaleX=1.5f,ScaleZ=1.5f,Bone="Weapon_02",Ability="/Game/_Zenith/Gameplay/Abilities/s2092_Priest/AbilityHitbox_s2092_attack_D_LV3.0"},
 new Window{From=0.62f,To=1f,DamageRate=0.6f,ScaleX=1.5f,ScaleZ=1.5f,Bone="Weapon_02",Ability="/Game/_Zenith/Gameplay/Abilities/s2092_Priest/AbilityHitbox_s2092_attack_D_LV3.0"},
 }},
 };
 public static Profile ForLevel(int level,bool air) {
  if(level<1 || level>6)throw new System.ArgumentOutOfRangeException("level");
  int tier=level>=6?2:level>=4?1:0;
  return Profiles[tier*2+(air?1:0)];
 }
}
}
