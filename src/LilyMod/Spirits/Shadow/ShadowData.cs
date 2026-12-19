// Generated from original EL s2182 level-six assets. Do not hand-edit.
namespace LilyMod { internal static class ShadowData {
 public const string Id="s2182", Animation="attack_B";
 public const int Level=6, MaxUses=40;
 public const float Cooldown=1.2f;
 public const float AttackFactor=2f;
 public const float AnimationStart=0.1f;
 public const float AnimationDuration=1.1666666f;
 public const float HitFrom=0.2f;
 public const float HitTo=0.35f;
 public const float HitDamageRate=0.95f;
 public const float HitOffsetX=140f;
 public const float HitOffsetZ=100f;
 public const float HitScaleX=2.8f;
 public const float HitScaleZ=4f;
 public const float WarpX=-140f;
 public const float WarpZ=90f;
 public const float WarpDuration=0.03f;
 internal sealed class Effect { public float Time,X,Z,ScaleX,ScaleZ,Pitch; public string System; }
 public static readonly Effect[] Effects=new Effect[]{
 new Effect{Time=0.10935687f,X=0f,Z=80f,ScaleX=3f,ScaleZ=3f,Pitch=0f,System="/Game/_Zenith/Art/Effects/Battle/PS_E2130_A_01.14"},
 new Effect{Time=0.29916018f,X=-40f,Z=50f,ScaleX=1.7f,ScaleZ=1.5f,Pitch=7f,System="/Game/_Zenith/Art/Effects/Battle/PS_S2182_B.85"},
 };
 internal sealed class Move { public float From,To,X,Z; public float[] Curve; }
 public static readonly Move[] Moves=new Move[]{
 new Move{From=0.01f,To=0.11f,X=-400f,Z=400f,Curve=new float[]{0f,1f,-3.2951722f,-3.2951722f,1f,0f,0f,0f}},
 new Move{From=0.13f,To=0.26f,X=500f,Z=-500f,Curve=new float[]{0f,1f,-0.005083097f,-0.005083097f,1f,0f,-3.2597826f,-3.2597826f}},
 new Move{From=0.27f,To=0f,X=30f,Z=-30f,Curve=new float[]{0f,1f,-0.005083097f,-0.005083097f,1f,0f,-3.2597826f,-3.2597826f}},
 };
} }
