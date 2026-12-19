// Source-derived EL s5020 (Guardian Silva / Older Sister) combat data.
// Values remain in native source units unless a field explicitly says seconds.
// Extracted from the installed PAK: CACS_s5020_Combo_LV3, CACSummonEntry_s5020_LV3_*,
// CA_s5020_*, AbilityHitbox_s5020_* and s5020_Old_Sister-notify.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace LilyMod
{
    internal enum SilvaPlane { Ground, Air }
    internal enum SilvaChainStep { A, B }
    internal enum SilvaChargeTier { Normal, Max }
    internal enum SilvaEventKind { Particle, Audio }
    internal enum SilvaGuardPolicy { InheritedDefault, Disallowed }

    internal struct SilvaVec3
    {
        public readonly float X, Y, Z;
        public SilvaVec3(float x, float y, float z) { X=x; Y=y; Z=z; }
        public static readonly SilvaVec3 Zero = new SilvaVec3(0f,0f,0f);
        public static readonly SilvaVec3 One = new SilvaVec3(1f,1f,1f);
        public SilvaVec3 Multiply(SilvaVec3 b) => new SilvaVec3(X*b.X,Y*b.Y,Z*b.Z);
    }

    internal sealed class SilvaEvent
    {
        public readonly SilvaEventKind Kind;
        public readonly string Animation, SourceKey, SortLayer;
        public readonly float Time;
        public readonly SilvaVec3 Offset, RotationEuler, Scale;
        public readonly bool HasTransform, AttachToBone;
        internal SilvaEvent(SilvaEventKind kind,string animation,string sourceKey,float time,
            SilvaVec3 offset,SilvaVec3 rotation,SilvaVec3 scale,string sortLayer,bool hasTransform,bool attach)
        { Kind=kind; Animation=animation; SourceKey=sourceKey; Time=time; Offset=offset; RotationEuler=rotation; Scale=scale; SortLayer=sortLayer; HasTransform=hasTransform; AttachToBone=attach; }
        internal static SilvaEvent Particle(string animation,string key,float time,SilvaVec3 offset,
            SilvaVec3 rotation,SilvaVec3 scale,string layer,bool attach=true)
            => new SilvaEvent(SilvaEventKind.Particle,animation,key,time,offset,rotation,scale,layer,true,attach);
        internal static SilvaEvent Audio(string animation,string cue,float time)
            => new SilvaEvent(SilvaEventKind.Audio,animation,cue,time,SilvaVec3.Zero,SilvaVec3.Zero,SilvaVec3.One,null,false,false);
    }

    internal sealed class SilvaImpactData
    {
        public readonly SilvaVec3 LaunchGround, LaunchAir, LaunchSwim;
        public readonly float StunTime, MoveTime, StaminaDamage, StunDamage, MpToRestore;
        public readonly float HitStopSeconds, GroundShakeSeconds, GroundShakeAmplitude, GroundShakeFrequency;
        internal SilvaImpactData(SilvaVec3 ground,SilvaVec3 air,SilvaVec3 swim,float stunTime,float moveTime,
            float stamina,float stun,float mp,float hitStop,float shake,float shakeAmplitude,float shakeFrequency)
        { LaunchGround=ground; LaunchAir=air; LaunchSwim=swim; StunTime=stunTime; MoveTime=moveTime; StaminaDamage=stamina; StunDamage=stun; MpToRestore=mp; HitStopSeconds=hitStop; GroundShakeSeconds=shake; GroundShakeAmplitude=shakeAmplitude; GroundShakeFrequency=shakeFrequency; }
    }

    internal sealed class SilvaReleaseSpec
    {
        public readonly SilvaPlane Plane;
        public readonly SilvaChainStep Step;
        public readonly SilvaChargeTier Tier;
        public readonly string SummonEntryClass, SpiritActionClass, HitboxClass;
        public readonly string SourceLilyAnimation, HostLilyAnimation, SourceSpiritAnimation;
        public readonly float SpiritSequenceDuration, SpiritActionStart, SpiritActionEnd;
        public readonly bool SpiritRootMotion, LilyRootMotion, LilyResetVelocity;
        public readonly float HitFrom, HitTo, DamageRate, HitRetriggerSeconds;
        public readonly SilvaVec3 HitOffset, HitScale, HitBaseHalfExtent;
        public readonly SilvaVec3 LilyMoveVelocity;
        public readonly string LilyMoveCurve;
        public readonly float LilyMoveFrom, LilyMoveTo;
        public readonly float LockMoveSeconds, LockAttackSeconds, LockAllInputSeconds, IgnoreGravitySeconds;
        public readonly SilvaGuardPolicy GuardPolicy;
        public readonly bool HitboxIgnoresReentry;
        public readonly SilvaImpactData Impact;
        readonly ReadOnlyCollection<SilvaEvent> events;
        public IReadOnlyList<SilvaEvent> Events => events;
        internal SilvaReleaseSpec(SilvaPlane plane,SilvaChainStep step,SilvaChargeTier tier,
            string entry,string action,string hitbox,string sourceLily,string hostLily,string spirit,
            float sequenceDuration,float actionStart,float actionEnd,bool spiritRoot,bool lilyRoot,bool resetVelocity,
            float hitFrom,float hitTo,float damage,float retrigger,SilvaVec3 offset,SilvaVec3 scale,
            SilvaVec3 baseHalfExtent,SilvaVec3 moveVelocity,string moveCurve,float moveFrom,float moveTo,
            float lockMove,float lockAttack,float lockAll,float gravityLock,SilvaGuardPolicy guard,bool ignoreReentry,
            SilvaImpactData impact,SilvaEvent[] cues)
        {
            Plane=plane; Step=step; Tier=tier; SummonEntryClass=entry; SpiritActionClass=action; HitboxClass=hitbox;
            SourceLilyAnimation=sourceLily; HostLilyAnimation=hostLily; SourceSpiritAnimation=spirit;
            SpiritSequenceDuration=sequenceDuration; SpiritActionStart=actionStart; SpiritActionEnd=actionEnd;
            SpiritRootMotion=spiritRoot; LilyRootMotion=lilyRoot; LilyResetVelocity=resetVelocity;
            HitFrom=hitFrom; HitTo=hitTo; DamageRate=damage; HitRetriggerSeconds=retrigger;
            HitOffset=offset; HitScale=scale; HitBaseHalfExtent=baseHalfExtent;
            LilyMoveVelocity=moveVelocity; LilyMoveCurve=moveCurve; LilyMoveFrom=moveFrom; LilyMoveTo=moveTo;
            LockMoveSeconds=lockMove; LockAttackSeconds=lockAttack; LockAllInputSeconds=lockAll; IgnoreGravitySeconds=gravityLock;
            GuardPolicy=guard; HitboxIgnoresReentry=ignoreReentry; Impact=impact;
            events=Array.AsReadOnly(cues ?? new SilvaEvent[0]);
        }
    }

    internal sealed class SilvaChargeSpec
    {
        public readonly SilvaPlane Plane;
        public readonly SilvaChainStep Step;
        public readonly string ChargeEntryClass, SpiritChargeActionClass;
        public readonly string SourceLilyStart, SourceLilyLoop, HostLilyBaseAnimation;
        public readonly string SourceSpiritStart, SourceSpiritLoop, SpiritMoveAnimation;
        public readonly string DefaultReleaseEntryClass, FullReleaseEntryClass, ChargeEffectKey;
        public readonly float MinChargeSeconds, MaxChargeSeconds, ChargeEffectTimeSeconds, StartSequenceSeconds, LoopSequenceSeconds;
        public readonly bool AutoRelease, ResetVelocity, CanWalkOffLedges, MoveBeforeAction, EnableCollision;
        public readonly int MaxAirborneExecutionCount;
        public readonly float DirectionDashSpeed, DirectionDashDistance, AirDashDistance;
        public readonly string DirectionStyle, EnemyPawnCollisionResponse;
        public readonly float LockMoveSeconds, LockAttackSeconds;
        public readonly bool ChargeEffectHasTransform;
        internal SilvaChargeSpec(SilvaPlane plane,SilvaChainStep step,string entry,string action,
            string lilyStart,string lilyLoop,string hostLily,string spiritStart,string spiritLoop,string spiritMove,
            string defaultRelease,string fullRelease,string chargeEffect,float minCharge,float maxCharge,float chargeEffectTime,
            float startDuration,float loopDuration,bool autoRelease,bool resetVelocity,bool walkOff,
            bool moveBefore,bool enableCollision,int airCount,float dashSpeed,float dashDistance,float airDashDistance,
            string directionStyle,string enemyResponse,float lockMove,float lockAttack,bool fxHasTransform)
        {
            Plane=plane; Step=step; ChargeEntryClass=entry; SpiritChargeActionClass=action;
            SourceLilyStart=lilyStart; SourceLilyLoop=lilyLoop; HostLilyBaseAnimation=hostLily;
            SourceSpiritStart=spiritStart; SourceSpiritLoop=spiritLoop; SpiritMoveAnimation=spiritMove;
            DefaultReleaseEntryClass=defaultRelease; FullReleaseEntryClass=fullRelease; ChargeEffectKey=chargeEffect;
            MinChargeSeconds=minCharge; MaxChargeSeconds=maxCharge; ChargeEffectTimeSeconds=chargeEffectTime; StartSequenceSeconds=startDuration; LoopSequenceSeconds=loopDuration;
            AutoRelease=autoRelease; ResetVelocity=resetVelocity; CanWalkOffLedges=walkOff; MoveBeforeAction=moveBefore; EnableCollision=enableCollision;
            MaxAirborneExecutionCount=airCount; DirectionDashSpeed=dashSpeed; DirectionDashDistance=dashDistance; AirDashDistance=airDashDistance;
            DirectionStyle=directionStyle; EnemyPawnCollisionResponse=enemyResponse; LockMoveSeconds=lockMove; LockAttackSeconds=lockAttack;
            ChargeEffectHasTransform=fxHasTransform;
        }
    }

    internal static class SilvaData
    {
        public const string SpiritId = "s5020";
        public const string DisplayName = "守护者西利亚";
        public const float SourceHitboxBaseHalfExtent = 50f; // inherited BoxComponent.BoxExtent = (50,50,50)
        public const float InputBufferSeconds = 0.25f;      // CD_s5020_Lv1..3
        public const int ResetComboOnInputs = 134;          // CACS_s5020_Combo_LV3

        static readonly SilvaVec3 box50 = new SilvaVec3(50f,50f,50f);
        static readonly SilvaVec3 zero = SilvaVec3.Zero;
        static readonly SilvaVec3 one = SilvaVec3.One;
        static readonly SilvaImpactData groundImpact = new SilvaImpactData(
            new SilvaVec3(400f,0f,400f),new SilvaVec3(300f,0f,400f),new SilvaVec3(400f,0f,400f),0f,0f,50f,50f,4f,0f,0f,0f,0f);
        static readonly SilvaImpactData groundChargedImpact = new SilvaImpactData(
            new SilvaVec3(500f,0f,700f),new SilvaVec3(400f,0f,700f),new SilvaVec3(500f,0f,600f),0f,0f,20f,20f,3f,.025f,.2f,10f,100f);
        static readonly SilvaImpactData airImpact = new SilvaImpactData(
            new SilvaVec3(500f,0f,200f),new SilvaVec3(400f,0f,0f),new SilvaVec3(500f,0f,-200f),0f,0f,35f,35f,4f,0f,0f,0f,0f);
        static readonly SilvaImpactData airChargedImpact = new SilvaImpactData(
            new SilvaVec3(800f,0f,200f),new SilvaVec3(700f,0f,-200f),new SilvaVec3(800f,0f,-200f),0f,0f,15f,15f,3f,.025f,.2f,10f,100f);

        static readonly SilvaEvent[] allEvents = new SilvaEvent[] {
            // s5020_Old_Sister-notify: resolve each notify by package object index (short names repeat).
            SilvaEvent.Particle("attack_A","PS_S5020_A",0.032747038f, new SilvaVec3(15f,0f,120f), new SilvaVec3(0f,0f,0f), new SilvaVec3(1.15f,1f,0.7f), "ETranslucencyLayer::AbovePlayer", true),
            SilvaEvent.Audio("attack_A","hammer-swing-heavy",0.034183756f),
            SilvaEvent.Audio("attack_A","hammer-swing-01",0.06673995f),
            SilvaEvent.Audio("attack_A","archemist-attack-02",0.07406506f),
            SilvaEvent.Audio("attack_A","hammer-slam-02",0.07976211f),
            SilvaEvent.Audio("attack_A","iron-stab-stone",0.17580226f),
            SilvaEvent.Audio("attack_B","archemist-attack-02",0.07053791f),
            SilvaEvent.Particle("attack_B","PS_S5020_B",0.07780712f, new SilvaVec3(35f,0f,100f), new SilvaVec3(10f,180f,0f), new SilvaVec3(1.45f,1f,0.9f), "ETranslucencyLayer::EnemyBack", true),
            SilvaEvent.Audio("attack_B","hammer-swing-heavy",0.082000256f),
            SilvaEvent.Audio("attack_B","magic-shot-heavy",0.08905397f),
            SilvaEvent.Audio("attack_air_A","magic-wind-01",0.20550947f),
            SilvaEvent.Audio("attack_air_A","e5010-attackB-smash",0.21636148f),
            SilvaEvent.Particle("attack_air_A","PS_S5020_B",0.21661022f, new SilvaVec3(0f,0f,40f), new SilvaVec3(180f,0f,0f), new SilvaVec3(1.25f,1f,0.85f), "ETranslucencyLayer::AboveEnemyBelowPlayer", true),
            SilvaEvent.Audio("attack_air_A","magic-burning-01",0.21703947f),
            SilvaEvent.Audio("attack_air_B","magic-wind-01",0.19058798f),
            SilvaEvent.Particle("attack_air_B","PS_S5020_B",0.1963286f, new SilvaVec3(0f,0f,40f), new SilvaVec3(180f,0f,0f), new SilvaVec3(1.25f,1f,0.85f), "ETranslucencyLayer::AboveEnemyBelowPlayer", true),
            SilvaEvent.Audio("attack_air_B","e5010-attackB-smash",0.20143998f),
            SilvaEvent.Audio("attack_air_B","magic-burning-01",0.20211822f),
            SilvaEvent.Audio("charge_A_release","magic-shot-heavy",0.017905775f),
            SilvaEvent.Audio("charge_A_release","hammer-swing-01",0.05046173f),
            SilvaEvent.Audio("charge_A_release","archemist-attack-02",0.057786774f),
            SilvaEvent.Audio("charge_A_release","hammer-slam-02",0.063483775f),
            SilvaEvent.Particle("charge_A_release","PS_S5020_A",0.065506384f, new SilvaVec3(40f,0f,150f), new SilvaVec3(0f,0f,0f), new SilvaVec3(1.5f,1f,1.25f), "ETranslucencyLayer::AbovePlayerBelowSpiritFront", true),
            SilvaEvent.Audio("charge_A_release","iron-stab-stone",0.15952379f),
            SilvaEvent.Audio("charge_B_release","archemist-attack-02",0.07494652f),
            SilvaEvent.Audio("charge_B_release","hammer-swing-heavy",0.086408526f),
            SilvaEvent.Audio("charge_B_release","magic-shot-heavy",0.09346252f),
            SilvaEvent.Particle("charge_B_release","PS_S5020_B",0.097630605f, new SilvaVec3(35f,0f,150f), new SilvaVec3(350f,180f,0f), new SilvaVec3(2f,1f,1.1f), "ETranslucencyLayer::EnemyBack", true),
            SilvaEvent.Audio("charge_A_air_release","archemist-attack-02",0.05697292f),
            SilvaEvent.Particle("charge_A_air_release","PS_S5020_B",0.061471827f, new SilvaVec3(70f,0f,58f), new SilvaVec3(180f,0f,0f), new SilvaVec3(2.25f,1f,0.85f), "ETranslucencyLayer::AboveEnemyBelowPlayer", true),
            SilvaEvent.Audio("charge_A_air_release","hammer-swing-heavy",0.06358561f),
            SilvaEvent.Audio("charge_A_air_release","magic-shot-heavy",0.06765523f),
            SilvaEvent.Audio("charge_B_air_release","archemist-attack-02",0.05968592f),
            SilvaEvent.Particle("charge_B_air_release","PS_S5020_B",0.0665f, new SilvaVec3(70f,0f,85f), new SilvaVec3(190f,0f,0f), new SilvaVec3(2.25f,1f,0.6f), "ETranslucencyLayer::AboveEnemyBelowPlayer", true),
            SilvaEvent.Audio("charge_B_air_release","hammer-swing-heavy",0.066739455f),
            SilvaEvent.Audio("charge_B_air_release","magic-shot-heavy",0.07108038f)
        };
        static readonly ReadOnlyCollection<SilvaEvent> allEventsView = Array.AsReadOnly(allEvents);
        public static IReadOnlyList<SilvaEvent> AllEvents => allEventsView;
        static SilvaEvent[] EventsFor(string animation)
        { var list=new List<SilvaEvent>(); foreach(var e in allEvents) if(e.Animation==animation) list.Add(e); return list.ToArray(); }

        static readonly SilvaReleaseSpec[] releases = new SilvaReleaseSpec[] {
            // Normal ground A/B attacks. CA window is 0..0.50; actual Spine sequence duration is longer.
            new SilvaReleaseSpec(SilvaPlane.Ground,SilvaChainStep.A,SilvaChargeTier.Normal,
                "CACSummonEntry_s5020_LV3_Ground_01","CA_s5020_Attack_Ground_01","AbilityHitbox_s5020_Ground_AttackA_C",
                "summon_DEFAULT_A_release","ATTACKS/summon_DEFAULT_A","attack_A",.8f,0f,.5f,true,true,false,
                .10f,.25f,1.20f,0f,new SilvaVec3(80,0,130),new SilvaVec3(3,1,2.5f),box50,zero,"",0,0,
                0,.5f,.4f,0,SilvaGuardPolicy.InheritedDefault,true,groundImpact,EventsFor("attack_A")),
            new SilvaReleaseSpec(SilvaPlane.Ground,SilvaChainStep.B,SilvaChargeTier.Normal,
                "CACSummonEntry_s5020_LV3_Ground_02","CA_s5020_Attack_Ground_02","AbilityHitbox_s5020_Ground_AttackA_C",
                "summon_DEFAULT_B_release","ATTACKS/summon_DEFAULT_B","attack_B",.8666667f,0f,.5f,true,true,false,
                .15f,.30f,1.40f,0f,new SilvaVec3(100,0,130),new SilvaVec3(3.2f,1,2.3f),box50,zero,"",0,0,
                0,.5f,.45f,0,SilvaGuardPolicy.InheritedDefault,true,groundImpact,EventsFor("attack_B")),
            // Charged ground release A/B. Max charge changes the spirit release clip and hitbox, while combo step stays A/B.
            new SilvaReleaseSpec(SilvaPlane.Ground,SilvaChainStep.A,SilvaChargeTier.Max,
                "CACSummonEntry_s5020_LV3_Ground_01_chargeMax","CA_s5020_Attack_Ground_01_LV2","AbilityHitbox_s5020_Ground_ChargeMax_C",
                "summon_DEFAULT_A_release","ATTACKS/summon_DEFAULT_A","charge_A_release",.8f,0f,.5f,true,true,false,
                .15f,.45f,.40f,.10f,new SilvaVec3(100,0,200),new SilvaVec3(5,1,4),box50,zero,"",0,0,
                0,.5f,.4f,0,SilvaGuardPolicy.Disallowed,true,groundChargedImpact,EventsFor("charge_A_release")),
            new SilvaReleaseSpec(SilvaPlane.Ground,SilvaChainStep.B,SilvaChargeTier.Max,
                "CACSummonEntry_s5020_LV3_Ground_02_chargeMax","CA_s5020_Attack_Ground_02_LV2","AbilityHitbox_s5020_Ground_ChargeMax_C",
                "summon_DEFAULT_B_release","ATTACKS/summon_DEFAULT_B","charge_B_release",.8666667f,0f,.5f,true,true,false,
                .20f,.50f,.45f,.10f,new SilvaVec3(80,0,170),new SilvaVec3(5.6f,1,3.5f),box50,zero,"",0,0,
                0,.5f,.45f,0,SilvaGuardPolicy.Disallowed,true,groundChargedImpact,EventsFor("charge_B_release")),
            // Air releases include the source Lily hold/fall window and explicit CA move curve.
            new SilvaReleaseSpec(SilvaPlane.Air,SilvaChainStep.A,SilvaChargeTier.Normal,
                "CACSummonEntry_s5020_LV3_Air_01","CA_s5020_Attack_Air_01","AbilityHitbox_s5020_Airborne_C",
                "summon_air_DEFAULT_A_release","ATTACKS/summon_air_DEFAULT_A","attack_air_A",.6666667f,0f,0f,true,true,true,
                .15f,.30f,.80f,0f,new SilvaVec3(30,0,40),new SilvaVec3(3.5f,1,2.5f),box50,new SilvaVec3(-150,0,500),"Curve_CA_EaseOut_A",.10f,.30f,
                .51f,.36f,.46f,.41f,SilvaGuardPolicy.InheritedDefault,true,airImpact,EventsFor("attack_air_A")),
            new SilvaReleaseSpec(SilvaPlane.Air,SilvaChainStep.B,SilvaChargeTier.Normal,
                "CACSummonEntry_s5020_LV3_Air_02","CA_s5020_Attack_Air_02","AbilityHitbox_s5020_Airborne_C",
                "summon_air_DEFAULT_B_release","ATTACKS/summon_air_DEFAULT_B","attack_air_B",.6666667f,0f,0f,true,false,true,
                .20f,.30f,1.10f,0f,new SilvaVec3(30,0,40),new SilvaVec3(3.5f,1,2.5f),box50,new SilvaVec3(-150,0,500),"Curve_Summon_EaseOut",.10f,.40f,
                .51f,.36f,.46f,.41f,SilvaGuardPolicy.InheritedDefault,true,airImpact,EventsFor("attack_air_B")),
            new SilvaReleaseSpec(SilvaPlane.Air,SilvaChainStep.A,SilvaChargeTier.Max,
                "CACSummonEntry_s5020_LV3_Air_01_chargeMax","CA_s5020_Attack_Air_01_LV2","AbilityHitbox_s5020_Air_ChargeMax_C",
                "summon_air_DEFAULT_A_release","ATTACKS/summon_air_DEFAULT_A","charge_A_air_release",.5f,0f,0f,true,false,true,
                .10f,.40f,.30f,.075f,new SilvaVec3(140,0,70),new SilvaVec3(5.8f,1,2.5f),box50,new SilvaVec3(-600,0,600),"Curve_Summon_EaseOut",.10f,.40f,
                .51f,.36f,.46f,.41f,SilvaGuardPolicy.Disallowed,true,airChargedImpact,EventsFor("charge_A_air_release")),
            new SilvaReleaseSpec(SilvaPlane.Air,SilvaChainStep.B,SilvaChargeTier.Max,
                "CACSummonEntry_s5020_LV3_Air_02_chargeMax","CA_s5020_Attack_Air_02_LV2","AbilityHitbox_s5020_Air_ChargeMax_C",
                "summon_air_DEFAULT_B_release","ATTACKS/summon_air_DEFAULT_B","charge_B_air_release",.53333336f,0f,0f,true,false,true,
                .15f,.45f,.35f,.075f,new SilvaVec3(120,0,120),new SilvaVec3(5.8f,1,2.5f),box50,new SilvaVec3(-700,0,600),"Curve_Summon_EaseOut",.10f,.40f,
                .51f,.36f,.46f,.41f,SilvaGuardPolicy.Disallowed,true,airChargedImpact,EventsFor("charge_B_air_release"))
        };
        static readonly ReadOnlyCollection<SilvaReleaseSpec> releasesView=Array.AsReadOnly(releases);
        public static IReadOnlyList<SilvaReleaseSpec> Releases => releasesView;

        static readonly SilvaChargeSpec[] charges = new SilvaChargeSpec[] {
            new SilvaChargeSpec(SilvaPlane.Ground,SilvaChainStep.A,"CACSummonEntry_s5020_LV3_Ground_Charge_01","CA_s5020_Ground_Charge_Loop_01",
                "summon_DEFAULT_A_start","summon_DEFAULT_A_loop","ATTACKS/summon_DEFAULT_A","charge_A_start","charge_A_loop","attack_A_move",
                "CACSummonEntry_s5020_LV3_Ground_01","CACSummonEntry_s5020_LV3_Ground_01_chargeMax","PS_Charge01",
                .13f,.48f,.48f,.33333334f,.46666667f,false,true,false,true,false,-1,20000f,30f,0f,"ESpiritDirectionStyle::DashBeforeAction","ECR_Overlap",0f,0f,false),
            new SilvaChargeSpec(SilvaPlane.Ground,SilvaChainStep.B,"CACSummonEntry_s5020_LV3_Ground_Charge_02","CA_s5020_Ground_Charge_Loop_02",
                "summon_DEFAULT_B_start","summon_DEFAULT_B_loop","ATTACKS/summon_DEFAULT_B","charge_B_start","charge_B_loop","attack_B_move",
                "CACSummonEntry_s5020_LV3_Ground_02","CACSummonEntry_s5020_LV3_Ground_02_chargeMax","PS_Charge02",
                .13f,.48f,.48f,.33333334f,.46666667f,false,true,false,true,false,-1,20000f,30f,0f,"ESpiritDirectionStyle::DashBeforeAction","ECR_Overlap",0f,0f,false),
            new SilvaChargeSpec(SilvaPlane.Air,SilvaChainStep.A,"CACSummonEntry_s5020_LV3_Air_Charge_01","CA_s5020_Air_Charge_Loop_01",
                "summon_air_DEFAULT_A_start","summon_air_DEFAULT_A_loop","ATTACKS/summon_air_DEFAULT_A","charge_A_air_start","charge_A_air_loop","attack_A_move",
                "CACSummonEntry_s5020_LV3_Air_01","CACSummonEntry_s5020_LV3_Air_01_chargeMax","PS_Charge01",
                .10f,.45f,.45f,.33333334f,.46666667f,true,true,false,true,true,1,0f,0f,20f,"","ECR_Overlap",0f,0f,false),
            new SilvaChargeSpec(SilvaPlane.Air,SilvaChainStep.B,"CACSummonEntry_s5020_LV3_Air_Charge_02","CA_s5020_Air_Charge_Loop_02",
                "summon_air_DEFAULT_B_start","summon_air_DEFAULT_B_loop","ATTACKS/summon_air_DEFAULT_B","charge_B_air_start","charge_B_air_ioop","attack_B_move",
                "CACSummonEntry_s5020_LV3_Air_02","CACSummonEntry_s5020_LV3_Air_02_chargeMax","PS_Charge02",
                .10f,.45f,.45f,.33333334f,.46666667f,true,true,false,true,true,-1,0f,0f,20f,"","ECR_Overlap",0f,0f,false)
        };
        static readonly ReadOnlyCollection<SilvaChargeSpec> chargesView=Array.AsReadOnly(charges);
        public static IReadOnlyList<SilvaChargeSpec> Charges => chargesView;

        public static SilvaReleaseSpec Get(SilvaPlane plane,SilvaChainStep step,SilvaChargeTier tier)
        { foreach(var r in releases) if(r.Plane==plane && r.Step==step && r.Tier==tier) return r; return null; }
        public static SilvaChargeSpec GetCharge(SilvaPlane plane,SilvaChainStep step)
        { foreach(var c in charges) if(c.Plane==plane && c.Step==step) return c; return null; }
    }
}