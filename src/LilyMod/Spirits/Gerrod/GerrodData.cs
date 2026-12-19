using System;
namespace LilyMod
{
    internal enum GerrodBranch { GroundA, ForwardA, GroundB, AirA, AirB }
    internal sealed class GerrodAttack
    {
        internal readonly GerrodBranch Branch;
        internal readonly string SpiritClip,LilyClip,SourceAction,SourceEntry;
        internal readonly float Start,End,LilyStart,SpawnX,HitFrom,HitTo,DamageRate,HitX,HitY,HitScaleX,HitScaleY;
        internal bool Air => Branch==GerrodBranch.AirA || Branch==GerrodBranch.AirB;
        internal bool Second => Branch==GerrodBranch.GroundB || Branch==GerrodBranch.AirB;
        internal float Duration => End-Start;
        internal float AllInputUntil => .8f;
        internal float AttackUntil => .8f;
        internal float GravityUntil => Air ? .8f : 0f;
        internal bool FollowHitRoot => !Air;
        internal GerrodAttack(GerrodBranch b,string spirit,string lily,string action,string entry,float start,float end,float lilyStart,float spawn,float from,float to,float rate,float x,float y,float sx,float sy)
        { Branch=b;SpiritClip=spirit;LilyClip=lily;SourceAction=action;SourceEntry=entry;Start=start;End=end;LilyStart=lilyStart;SpawnX=spawn;HitFrom=from;HitTo=to;DamageRate=rate;HitX=x;HitY=y;HitScaleX=sx;HitScaleY=sy; }
        internal float SampleTime(float age) => Math.Min(End,Start+Math.Max(0,age));
    }
    // Directly transcribed LV3 ordinary command and summon-entry assets.
    internal static class GerrodData
    {
        internal const string Id="s5050",DisplayName="老战士格洛特";
        internal const float SkeletonRatio=1f/1.196f, SourceRendererScale=.2f, BufferSeconds=.25f;
        internal const float LilyBlendSeconds=.1f;
        internal static readonly GerrodAttack GroundA=new GerrodAttack(GerrodBranch.GroundA,"attack_A","summon_DEFAULT_A_5050","CA_s5050_LV3_Combo_01","CACSummonEntry_s5050_LV3_Combo_01",.25f,1.2f,.2f,-120f,.48f,.68f,1.8f,160,160,3.8f,3.8f);
        internal static readonly GerrodAttack ForwardA=new GerrodAttack(GerrodBranch.ForwardA,"attack_A","attack_DEFAULT_A_5050","CA_s5050_LV3_Combo_01_Fowerd","CACSummonEntry_s5050_LV3_Combo_01_Fowerd",.25f,1.2f,.3f,0,.48f,.68f,1.8f,160,160,3.8f,3.8f);
        internal static readonly GerrodAttack GroundB=new GerrodAttack(GerrodBranch.GroundB,"attack_B","summon_DEFAULT_B_5050","CA_s5050_LV3_Combo_02","CACSummonEntry_s5050_LV3_Combo_02",.7f,1.4f,0,0,.34f,.44f,1.4f,80,140,4.2f,3.4f);
        internal static readonly GerrodAttack AirA=new GerrodAttack(GerrodBranch.AirA,"attack_air_A","summon_air_DEFAULT_A_5050","CA_s5050_LV3_AirAttack01","CACSummonEntry_s5050_LV3_Air_01",.3f,1.2f,.2f,-40,.53f,.63f,1.8f,100,100,2.8f,4.5f);
        internal static readonly GerrodAttack AirB=new GerrodAttack(GerrodBranch.AirB,"attack_air_B","summon_air_DEFAULT_B_5050","CA_s5050_LV3_AirAttack02","CACSummonEntry_s5050_LV3_Air_02",.4f,1.2f,0,120,.23f,.33f,1.4f,50,150,4.2f,4.2f);
        internal static readonly GerrodAttack[] Attacks={GroundA,ForwardA,GroundB,AirA,AirB};
    }
}
